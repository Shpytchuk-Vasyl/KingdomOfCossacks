using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Карта з клітинок: трава, ліс, скелі, вода. Центр карти — у початку координат.
/// Тримає запас дерева в лісі, малює місцевість і шукає шляхи. Вода непрохідна для всіх,
/// частокіл — теж, а брама пропускає лише своїх, тож у кожної сторони своя сітка проходу.
/// </summary>
public partial class WorldMap : Node3D, ISettingsListener
{
	[Export] public int Width { get; set; } = 40;
	[Export] public int Height { get; set; } = 40;
	[Export] public float TileSize { get; set; } = 2f;
	[Export] public int MaxWood { get; set; } = 30;

	private Terrain[,] _terrain = new Terrain[0, 0];
	private int[,] _wood = new int[0, 0];

	/// <summary>Біля якої клітинки стає коронний табір (<see cref="MapOptions.Camp"/>).</summary>
	public Vector2I CampAnchor { get; private set; }

	/// <summary>
	/// На скільки берегів з містами річка без бродів ділить карту протистояння (<see cref="MapOptions.Parts"/>); 0 — не ділить.
	/// </summary>
	public int Parts { get; private set; }

	/// <summary>Скільки будівель у коронному таборі (0 — табору немає) — задається до <see cref="Generate"/>.</summary>
	public int CampBuildings { get; set; }

	/// <summary>Чи обнесено табір частоколом — тоді довкола будівель лишається смуга під нього.</summary>
	public bool CampWalled { get; set; }

	/// <summary>Табір — бастіонна фортеця (<see cref="FortPlan"/>), а не прямокутник частоколу; задається до генерації.</summary>
	public bool CampBastions { get; set; }

	/// <summary>
	/// Бастіонна фортеця, розчищена при генерації (<see cref="CampBastions"/>): вал, брама й нутро; будівлі — у <see cref="CampSlots"/>,
	/// <see cref="CampBox"/> — її межі (там рівна земля). null — фортеці немає або не вмістилась (тоді табір прямокутний).
	/// </summary>
	public FortPlan? Fort { get; private set; }

	/// <summary>
	/// Місце табору, розчищене при генерації: прямокутник без води біля <see cref="CampAnchor"/>,
	/// ліс і каміння в ньому стали травою. Будівлі — сіткою через клітинку (<see cref="CampSlots"/>), частокіл — по краю.
	/// Порожній — місця не знайшлося, і будівлі табору стають на найближчу траву біля <see cref="CampAnchor"/>.
	/// </summary>
	public Rect2I CampBox { get; private set; }

	/// <summary>Клітинки під будівлі табору в <see cref="CampBox"/>, по порядку.</summary>
	public List<Vector2I> CampSlots { get; } = new();

	/// <summary>Радіус вільної трави довкола центру карти — там стає Ратуша.</summary>
	public const float StartClearRadius = 4.5f;

	/// <summary>
	/// Місця старту сторін-гравців у частках карти (0–1): там рівна розчищена трава під Ратушу. Звичайна гра — одне
	/// посередині; протистояння — по одному на гравця, розставлені по краях (<see cref="StartLayout"/>).
	/// Задається до генерації.
	/// </summary>
	public IReadOnlyList<Vector2> StartPoints { get; set; } = new[] { new Vector2(0.5f, 0.5f) };

	/// <summary>Клітинка старту сторони з номером index (0 — гравець цього пристрою).</summary>
	public Vector2I StartTile(int index) => ToTile(StartPoints[index]);

	private Vector2I ToTile(Vector2 fraction) =>
		new(Mathf.Clamp(Mathf.RoundToInt(Width * fraction.X), 0, Width - 1), Mathf.Clamp(Mathf.RoundToInt(Height * fraction.Y), 0, Height - 1));

	/// <summary>Розстановка стартів для players гравців: двоє — захід і схід, троє — трикутником, четверо — по кутах.</summary>
	public static Vector2[] StartLayout(int players) => players switch
	{
		<= 1 => new[] { new Vector2(0.5f, 0.5f) },
		2 => new[] { new Vector2(0.2f, 0.5f), new Vector2(0.8f, 0.5f) },
		3 => new[] { new Vector2(0.2f, 0.28f), new Vector2(0.8f, 0.28f), new Vector2(0.5f, 0.82f) },
		_ => new[] { new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.2f), new Vector2(0.8f, 0.8f), new Vector2(0.2f, 0.8f) },
	};

	public bool InBounds(Vector2I tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < Width && tile.Y < Height;

	public Terrain TerrainAt(Vector2I tile) => _terrain[tile.X, tile.Y];

	public bool IsWalkable(Vector2I tile) => InBounds(tile) && TerrainAt(tile) != Terrain.Water;

	public Vector3 TileCenter(Vector2I tile) =>
		new((tile.X - Width / 2f + 0.5f) * TileSize, 0, (tile.Y - Height / 2f + 0.5f) * TileSize);

	public Vector2I WorldToTile(Vector3 position) =>
		new(Mathf.FloorToInt(position.X / TileSize + Width / 2f), Mathf.FloorToInt(position.Z / TileSize + Height / 2f));

	public bool IsShore(Vector2I tile)
	{
		if (!InBounds(tile) || TerrainAt(tile) != Terrain.Grass)
			return false;

		foreach (var offset in new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right })
		{
			var neighbour = tile + offset;
			if (InBounds(neighbour) && TerrainAt(neighbour) == Terrain.Water)
				return true;
		}
		return false;
	}

	/// <summary>
	/// Куди дивиться берегова будівля: поворот навколо Y (радіани, перед моделі — +Z) до води
	/// з чотирьох сусідніх клітинок; з кількох — та, біля якої ще й по діагоналі вода. Води поруч немає — 0.
	/// </summary>
	public float WaterYaw(Vector2I tile)
	{
		Vector2I? best = null;
		int bestScore = 0;
		foreach (var side in new[] { Vector2I.Down, Vector2I.Up, Vector2I.Right, Vector2I.Left })
		{
			if (!IsSwimmable(tile + side))
				continue;
			// Сусід вздовж сторони + дві діагоналі з того ж боку: більше води — ширший вихід до річки.
			var across = new Vector2I(side.Y, side.X);
			int score = 2 + (IsSwimmable(tile + side + across) ? 1 : 0) + (IsSwimmable(tile + side - across) ? 1 : 0);
			if (score > bestScore)
			{
				bestScore = score;
				best = side;
			}
		}
		return best is { } b ? DetMath.Atan2(b.X, b.Y) : 0f;
	}

	public bool HasForestNear(Vector2I tile, int radius)
	{
		for (int x = tile.X - radius; x <= tile.X + radius; x++)
			for (int y = tile.Y - radius; y <= tile.Y + radius; y++)
			{
				var t = new Vector2I(x, y);
				if (InBounds(t) && TerrainAt(t) == Terrain.Forest)
					return true;
			}
		return false;
	}

	/// <summary>Найближча клітинка лісу, де ще є дерево.</summary>
	public Vector2I? FindNearestForest(Vector2I from, int radius)
	{
		Vector2I? best = null;
		int bestDistance = int.MaxValue;
		for (int x = from.X - radius; x <= from.X + radius; x++)
			for (int y = from.Y - radius; y <= from.Y + radius; y++)
			{
				var t = new Vector2I(x, y);
				if (!InBounds(t) || TerrainAt(t) != Terrain.Forest || _wood[x, y] <= 0)
					continue;

				int distance = (t - from).LengthSquared();
				if (distance < bestDistance)
				{
					best = t;
					bestDistance = distance;
				}
			}
		return best;
	}

	/// <summary>Скільки дерева лишилося в клітинці лісу (для підказки при тапі).</summary>
	public int WoodAt(Vector2I tile) => InBounds(tile) ? _wood[tile.X, tile.Y] : 0;

	public int TakeWood(Vector2I tile, int amount)
	{
		int taken = Mathf.Min(amount, _wood[tile.X, tile.Y]);
		_wood[tile.X, tile.Y] -= taken;
		UpdateTree(tile);
		return taken;
	}

	/// <summary>Запас дерева в кожній клітинці (x + y × ширина) — для збереження.</summary>
	public int[] WoodSnapshot()
	{
		var wood = new int[Width * Height];
		for (int x = 0; x < Width; x++)
			for (int y = 0; y < Height; y++)
				wood[x + y * Width] = _wood[x, y];
		return wood;
	}

	/// <summary>
	/// Відбиток рельєфу — FNV-1a над типом кожної клітинки. Збереження карти не пише, а відтворює її з того самого зерна;
	/// відбиток у збереженні показує, чи після оновлення гри вийшла та сама карта. Рельєф змінюється лише при
	/// генерації, тож відбиток однаковий усю гру.
	/// </summary>
	public uint TerrainHash()
	{
		uint hash = 2166136261;
		for (int y = 0; y < Height; y++)
			for (int x = 0; x < Width; x++)
			{
				hash ^= (uint)_terrain[x, y];
				hash *= 16777619;
			}
		return hash;
	}

	/// <summary>Ліс зі збереження: карту вже згенеровано з того самого зерна, змінюється лише запас дерева.</summary>
	public void RestoreWood(int[] wood)
	{
		for (int x = 0; x < Width; x++)
			for (int y = 0; y < Height; y++)
				_wood[x, y] = wood[x + y * Width];
		foreach (var tile in _trees.Keys)
			UpdateTree(tile);
	}

	/// <summary>Щоденне оновлення: ліс відростає на +1 дерево, нехожені стежки заростають.</summary>
	public void DailyTick()
	{
		FadeWear();
		foreach (var tile in _trees.Keys)
		{
			if (_wood[tile.X, tile.Y] < MaxWood)
			{
				_wood[tile.X, tile.Y]++;
				UpdateTree(tile);
			}
		}
	}
}
