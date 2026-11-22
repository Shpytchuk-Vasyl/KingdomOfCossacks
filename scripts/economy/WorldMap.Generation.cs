using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Генерація місцевості: озеро, річка, ліс, скелі, пагорби, місця таборів і стартів.
/// </summary>
public partial class WorldMap
{
	/// <summary>Клітинки всіх стартів як точки (для відстаней при генерації).</summary>
	private List<Vector2> StartCenters() => StartPoints.Select(p => (Vector2)ToTile(p)).ToList();

	private static bool NearStart(Vector2 p, List<Vector2> starts) => starts.Exists(s => p.DistanceTo(s) < StartClearRadius);

	/// <summary>Зерно, з якого насправді згенеровано місцевість (власне зерно карти або зерно гри).</summary>
	public static int MapSeed(int seed, MapOptions? options) => options?.Seed ?? seed;

	public void Generate(int seed, MapOptions? options = null)
	{
		GenerateTerrain(seed, options);
		Steps.RunAll(BuildSteps(seed, options));
	}

	/// <summary>
	/// Клітинки випадкової карти вільної гри (<see cref="RandomMap"/>), повертає риси, з яких її збудовано. Негодящий розклад рис (табір відрізано водою, замало трави, лісу, скель чи берега) —
	/// наступна спроба з іншими кидками; остання береться як є. Пошук шляху й графіка — <see cref="BuildSteps"/>.
	/// </summary>
	public MapOptions GenerateRandomTerrain(int seed, int size, Campaign.Difficulty difficulty)
	{
		bool crown = CampBuildings > 0;
		MapOptions options = RandomMap.Options(seed, size, difficulty, 0, StartPoints, crown);
		for (int attempt = 0; attempt < RandomMap.Attempts; attempt++)
		{
			options = RandomMap.Options(seed, size, difficulty, attempt, StartPoints, crown);
			GenerateTerrain(seed, options);
			if (IsPlayable(out string problem))
				break;
			GD.Print($"[карта] спроба {attempt + 1}: {problem}");
		}
		return options;
	}

	/// <summary>Після клітинок (<see cref="GenerateTerrain"/>): пошук шляху й графіка — кроками для екрана завантаження.</summary>
	public IEnumerable<object?> BuildSteps(int seed, MapOptions? options)
	{
		BuildPathfinding();
		yield return "пошук шляху";
		foreach (var step in BuildVisuals(MapSeed(seed, options)))
			yield return step;
	}

	/// <summary>
	/// Чи придатна карта до гри (як у тесті карт місій): є де будуватися, ліс, скелі й берег дістаються від місця Ратуші
	/// суходолом, а коронний табір (якщо є) має місце й дорогу від центру; у протистоянні — ще й від кожного старту
	/// до кожного суходолом (військо мусить дійти до суперника).
	/// </summary>
	public bool IsPlayable(out string problem)
	{
		if (Parts > 0)
			return IsSplitPlayable(out problem);
		var center = StartTile(0);
		var land = LandFrom(center);
		int grass = 0, forest = 0, rock = 0, shore = 0;
		foreach (var tile in land)
		{
			switch (TerrainAt(tile))
			{
				case Terrain.Grass:
					grass++;
					if (IsShore(tile))
						shore++;
					break;
				case Terrain.Forest:
					forest++;
					break;
				case Terrain.Rock:
					rock++;
					break;
			}
		}
		int area = Width * Height;
		problem = grass < area * 0.3f ? $"трави {grass}"
			: forest < area * 0.05f ? $"лісу {forest}"
			: rock < 8 ? $"скель {rock}"
			: shore < 8 ? $"берега {shore}"
			: CampBuildings > 0 && CampSlots.Count < CampBuildings ? "табору Корони немає де стати"
			: CampBuildings > 0 && !land.Contains(CampSlots[0]) ? $"табір Корони {CampSlots[0]} відрізано водою"
			: Enumerable.Range(1, StartPoints.Count - 1).FirstOrDefault(i => !land.Contains(StartTile(i))) is > 0 and var cut ? $"старт {cut} відрізано водою"
			: "";
		return problem == "";
	}

	/// <summary>
	/// Розділена річкою карта протистояння (<see cref="Parts"/>): старти справді на Parts берегах, між якими лише вода;
	/// на кожному березі досить трави й лісу на його міста, є скелі й берег; табір Корони — на своєму березі, без міст.
	/// </summary>
	private bool IsSplitPlayable(out string problem)
	{
		var lands = Enumerable.Range(0, StartPoints.Count).Select(i => LandOf(StartTile(i))).ToList();
		var shores = lands.Distinct().ToList();
		problem = lands.Contains(-1) ? "старт у воді"
			: shores.Count != Parts ? $"берегів з містами {shores.Count}, а треба {Parts}"
			: CampBuildings > 0 && CampSlots.Count < CampBuildings ? "табору Корони немає де стати"
			: CampBuildings > 0 && lands.Contains(LandOf(CampSlots[0])) ? $"табір Корони {CampSlots[0]} на березі міста"
			: "";
		if (problem != "")
			return false;

		int area = Width * Height;
		foreach (int land in shores)
		{
			float share = lands.Count(l => l == land) / (float)lands.Count;
			int grass = 0, forest = 0, rock = 0, shore = 0;
			foreach (var tile in AllTiles().Where(t => _lands[t.X, t.Y] == land))
			{
				switch (TerrainAt(tile))
				{
					case Terrain.Grass:
						grass++;
						if (IsShore(tile))
							shore++;
						break;
					case Terrain.Forest:
						forest++;
						break;
					case Terrain.Rock:
						rock++;
						break;
				}
			}
			problem = grass < area * 0.2f * share ? $"трави {grass}"
				: forest < area * 0.04f * share ? $"лісу {forest}"
				: rock < 8 ? $"скель {rock}"
				: shore < 8 ? $"берега {shore}"
				: "";
			if (problem != "")
			{
				problem = $"берег {land}: {problem}";
				return false;
			}
		}
		return true;
	}

	/// <summary>Клітинки суходолу, куди дійти від from, не перетинаючи води (стіни не враховуються — їх ще немає).</summary>
	public HashSet<Vector2I> LandFrom(Vector2I from)
	{
		var seen = new HashSet<Vector2I>();
		if (!IsWalkable(from))
			return seen;
		var queue = new Queue<Vector2I>();
		seen.Add(from);
		queue.Enqueue(from);
		var steps = new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };
		while (queue.Count > 0)
		{
			var tile = queue.Dequeue();
			foreach (var step in steps)
			{
				var next = tile + step;
				if (IsWalkable(next) && seen.Add(next))
					queue.Enqueue(next);
			}
		}
		return seen;
	}

	/// <summary>Лише клітинки місцевості — без пошуку шляху й графіки (для тестів і схеми карти).</summary>
	public void GenerateTerrain(int seed, MapOptions? options = null)
	{
		options ??= new MapOptions();
		seed = MapSeed(seed, options);
		if (options.Size is { } size)
		{
			Width = size;
			Height = options.Height ?? size;
		}
		if (options.Start is [var startX, var startY])
			StartPoints = new[] { new Vector2(startX, startY) };
		Parts = options.Parts;
		_terrain = new Terrain[Width, Height];
		_wood = new int[Width, Height];
		var camp = options.Camp is [var campX, var campY] ? new Vector2(campX, campY) : new Vector2(0.82f, 0.82f);
		CampAnchor = new Vector2I(Mathf.Clamp(Mathf.RoundToInt(Width * camp.X), 0, Width - 1), Mathf.Clamp(Mathf.RoundToInt(Height * camp.Y), 0, Height - 1));
		var noise = new FastNoiseLite { Seed = seed, Frequency = 0.15f };
		var starts = StartCenters();
		bool simple = options.Features.Count == 0;
		var lake = new Vector2(Width * 0.78f, Height * 0.25f);
		var rocks = new Vector2(Width * 0.22f, Height * 0.72f);

		for (int x = 0; x < Width; x++)
			for (int y = 0; y < Height; y++)
			{
				var p = new Vector2(x, y);
				float wobble = noise.GetNoise2D(x + 100, y + 100);
				Terrain terrain;
				if (NearStart(p, starts))
					terrain = Terrain.Grass; // місце для старту завжди вільне
				else if (simple && options.Lake && p.DistanceTo(lake) + wobble * 2.5f < 6.5f)
					terrain = Terrain.Water;
				else if (simple && options.Rocks && p.DistanceTo(rocks) + wobble * 1.5f < 4.5f)
					terrain = Terrain.Rock;
				else if (noise.GetNoise2D(x, y) > options.Forest)
					terrain = Terrain.Forest;
				else
					terrain = Terrain.Grass;
				_terrain[x, y] = terrain;
			}

		if (simple && options.River)
			CarveRiver(options.Lake ? lake : new Vector2(Width * 0.92f, 0));
		var hills = new List<(MapFeature, float[,])>();
		for (int i = 0; i < options.Features.Count; i++)
		{
			if (options.Features[i].Hill > 0f)
				hills.Add((options.Features[i], HillShape(options.Features[i], seed + 10 + i)));
			else
				ApplyFeature(options.Features[i], seed + 10 + i);
		}
		ReserveCamp(starts);
		// Риси не заходять на місце старту.
		foreach (var tile in AllTiles())
		{
			if (NearStart(new Vector2(tile.X, tile.Y), starts))
				_terrain[tile.X, tile.Y] = Terrain.Grass;
			_wood[tile.X, tile.Y] = _terrain[tile.X, tile.Y] == Terrain.Forest ? MaxWood : 0;
		}
		MarkLands();
		BuildHeights(hills, seed);
	}

	/// <summary>
	/// Номер суходолу кожної клітинки (вода — -1): клітинки з одним номером сполучені суходолом, з різними — лише
	/// водою. Вода після генерації не міняється, тож рахується раз.
	/// </summary>
	private void MarkLands()
	{
		_lands = new int[Width, Height];
		foreach (var tile in AllTiles())
			_lands[tile.X, tile.Y] = -1;
		int next = 0;
		foreach (var tile in AllTiles())
		{
			if (_lands[tile.X, tile.Y] >= 0 || !IsWalkable(tile))
				continue;
			foreach (var land in LandFrom(tile))
				_lands[land.X, land.Y] = next;
			next++;
		}
	}

	/// <summary>Горб з риси: 1 посередині фігури, до краю (з нерівністю від шуму) — плавно до 0.</summary>
	private float[,] HillShape(MapFeature feature, int seed)
	{
		var edge = new FastNoiseLite { Seed = seed, Frequency = 0.18f };
		var size = new Vector2(Width, Height);
		var line = feature.Path is { Count: >= 2 } path ? SmoothPath(path.Select(p => new Vector2(p[0], p[1]) * size).ToList()) : null;
		var at = feature.At is [var atX, var atY] ? new Vector2(atX, atY) * size : size / 2f;
		var radius = new Vector2(feature.Radius, feature.RadiusY > 0 ? feature.RadiusY : feature.Radius);
		var shape = new float[Width, Height];
		foreach (var tile in AllTiles())
		{
			var p = new Vector2(tile.X, tile.Y);
			float depth = line is not null
				? 1f - line.DistanceTo(p, out _) / Mathf.Max(feature.Width / 2f, 0.5f)
				: 1f - ((p - at) / radius).Length();
			depth += edge.GetNoise2D(tile.X, tile.Y) * feature.Wobble * 0.15f;
			shape[tile.X, tile.Y] = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(depth, 0f, 1f));
		}
		return shape;
	}

	/// <summary>
	/// Місце коронного табору: найближчий до <see cref="CampAnchor"/> прямокутник під сітку будівель (через клітинку)
	/// і смугу під частокіл, що не торкається води, краю карти й місця старту. Ліс і каміння в ньому — під траву:
	/// так частокіл стоїть рівною рамкою, а не лізе в річку чи в ліс.
	/// </summary>
	private void ReserveCamp(List<Vector2> starts)
	{
		CampSlots.Clear();
		CampBox = default;
		Fort = null;
		if (CampBuildings <= 0 || CampBastions && ReserveFort(starts))
			return;

		// Розклад сіткою: майже квадрат, а якщо такий не влазить між річкою й краєм — видовжений (3 × 3, 4 × 2, 2 × 4…).
		int margin = CampWalled ? 2 : 1;
		int square = Mathf.CeilToInt(Mathf.Sqrt(CampBuildings));
		Rect2I? best = null;
		int bestCols = square;
		float bestDistance = float.MaxValue;
		for (int cols = Mathf.Max(1, square - 1); cols <= Mathf.Min(CampBuildings, square + 1); cols++)
		{
			int rows = Mathf.CeilToInt(CampBuildings / (float)cols);
			var size = new Vector2I(2 * (cols - 1) + 1 + 2 * margin, 2 * (rows - 1) + 1 + 2 * margin);
			// Квадратніший розклад трохи вигідніший: видовжений — лише коли квадратний стає надто далеко.
			float penalty = Mathf.Abs(cols - rows) * 4f;
			for (int x = 1; x + size.X <= Width - 1; x++)
				for (int y = 1; y + size.Y <= Height - 1; y++)
				{
					var box = new Rect2I(new Vector2I(x, y), size);
					var middle = new Vector2(x + size.X / 2f, y + size.Y / 2f);
					float distance = middle.DistanceSquaredTo(CampAnchor) + penalty;
					if (distance >= bestDistance || starts.Exists(s => ClosestInBox(box, s).DistanceTo(s) < StartClearRadius + 2f) || HasWater(box))
						continue;
					best = box;
					bestCols = cols;
					bestDistance = distance;
				}
		}
		if (best is not { } found)
			return;
		int columns = bestCols;

		CampBox = found;
		for (int x = found.Position.X; x < found.End.X; x++)
			for (int y = found.Position.Y; y < found.End.Y; y++)
				_terrain[x, y] = Terrain.Grass;
		for (int i = 0; i < CampBuildings; i++)
			CampSlots.Add(found.Position + new Vector2I(margin + 2 * (i % columns), margin + 2 * (i / columns)));
	}

	/// <summary>
	/// Бастіонна фортеця (<see cref="FortPlan"/>) найближче до <see cref="CampAnchor"/>: вал, нутро й смуга довкола —
	/// у межах карти, без води й далеко від стартів. Над рікою (вода за кілька клітинок) — бік «кліщів» до неї.
	/// Нутро й вал — під траву, у смузі довкола ліс вирубано (каміння — круча — лишається). Брама — з боку середини карти.
	/// false — не вмістилась навіть найменша: табір стає прямокутником.
	/// </summary>
	private bool ReserveFort(List<Vector2> starts)
	{
		var river = RiverSide(CampAnchor, 10);
		foreach (var half in FortPlan.Sizes(river != Vector2I.Zero))
		{
			if (FortPlan.Local(river, half, CampBuildings) is not { } local)
				continue;
			var footprint = local.Footprint.ToList();
			Vector2I? best = null;
			int bestDistance = int.MaxValue;
			foreach (var center in AllTiles())
			{
				int distance = (center - CampAnchor).LengthSquared();
				if (distance >= bestDistance || !footprint.TrueForAll(t => FortFits(center + t, starts)))
					continue;
				best = center;
				bestDistance = distance;
			}
			if (best is not { } found)
				continue;

			var fort = local.Placed(found, new Vector2I(Width / 2, Height / 2));
			foreach (var tile in fort.Walls.Concat(fort.Inside))
				_terrain[tile.X, tile.Y] = Terrain.Grass;
			foreach (var tile in fort.Ring.Where(t => _terrain[t.X, t.Y] == Terrain.Forest))
				_terrain[tile.X, tile.Y] = Terrain.Grass;
			var all = fort.Footprint.ToList();
			var min = new Vector2I(all.Min(t => t.X), all.Min(t => t.Y));
			CampBox = new Rect2I(min, new Vector2I(all.Max(t => t.X), all.Max(t => t.Y)) - min + Vector2I.One);
			CampSlots.AddRange(fort.Slots.Take(CampBuildings));
			Fort = fort;
			return true;
		}
		return false;
	}

	private bool FortFits(Vector2I tile, List<Vector2> starts) =>
		InBounds(tile) && _terrain[tile.X, tile.Y] != Terrain.Water
		&& !starts.Exists(s => s.DistanceTo(tile) < StartClearRadius + 2f);

	/// <summary>Бік (уздовж осі) до найближчої води в радіусі radius клітинок; води немає — нуль.</summary>
	private Vector2I RiverSide(Vector2I from, int radius)
	{
		Vector2I? nearest = null;
		foreach (var tile in AllTiles())
		{
			if (_terrain[tile.X, tile.Y] == Terrain.Water && (tile - from).LengthSquared() <= radius * radius
				&& (nearest is not { } n || (tile - from).LengthSquared() < (n - from).LengthSquared()))
				nearest = tile;
		}
		if (nearest is not { } water)
			return Vector2I.Zero;
		var away = water - from;
		return Mathf.Abs(away.X) >= Mathf.Abs(away.Y) ? new Vector2I(Mathf.Sign(away.X), 0) : new Vector2I(0, Mathf.Sign(away.Y));
	}

	private bool HasWater(Rect2I box)
	{
		for (int x = box.Position.X; x < box.End.X; x++)
			for (int y = box.Position.Y; y < box.End.Y; y++)
				if (_terrain[x, y] == Terrain.Water)
					return true;
		return false;
	}

	private static Vector2 ClosestInBox(Rect2I box, Vector2 point) =>
		new(Mathf.Clamp(point.X, box.Position.X, box.End.X - 1), Mathf.Clamp(point.Y, box.Position.Y, box.End.Y - 1));

	/// <summary>Заливає фігуру риси її місцевістю: овал навколо At або смугу вздовж Path (з бродами).</summary>
	private void ApplyFeature(MapFeature feature, int seed)
	{
		var edge = new FastNoiseLite { Seed = seed, Frequency = 0.18f };
		var patches = new FastNoiseLite { Seed = seed + 500, Frequency = 0.2f };
		var size = new Vector2(Width, Height);
		var line = feature.Path is { Count: >= 2 } path ? SmoothPath(path.Select(p => new Vector2(p[0], p[1]) * size).ToList()) : null;
		var at = feature.At is [var atX, var atY] ? new Vector2(atX, atY) * size : size / 2f;
		var radius = new Vector2(feature.Radius, feature.RadiusY > 0 ? feature.RadiusY : feature.Radius);
		float length = line is null ? 0f : line.Lengths[^1];

		var covered = new List<(Vector2I Tile, bool Ford)>();
		foreach (var tile in AllTiles())
		{
			var p = new Vector2(tile.X, tile.Y);
			float inside; // від'ємне — усередині, у клітинках від краю
			float along = 0f;
			if (line is not null)
				inside = line.DistanceTo(p, out along) - feature.Width / 2f;
			else
				inside = (((p - at) / radius).Length() - 1f) * (radius.X + radius.Y) / 2f;
			if (inside + edge.GetNoise2D(tile.X, tile.Y) * feature.Wobble >= 0f
				|| feature.Over is { } over && !over.Contains(_terrain[tile.X, tile.Y]))
				continue;
			covered.Add((tile, feature.Fords.Any(f => Mathf.Abs(along - f * length) < 1f)));
		}

		// Густота: плями там, де шум найнижчий, — рівно така частка клітинок фігури.
		float fill = float.MaxValue;
		if (feature.Density < 1f && covered.Count > 0)
		{
			var values = covered.Select(c => patches.GetNoise2D(c.Tile.X, c.Tile.Y)).OrderBy(v => v).ToList();
			int count = Mathf.Clamp(Mathf.RoundToInt(values.Count * feature.Density), 0, values.Count);
			fill = count == 0 ? float.MinValue : values[count - 1];
		}
		foreach (var (tile, ford) in covered)
		{
			if (ford)
				_terrain[tile.X, tile.Y] = Terrain.Grass;
			else if (patches.GetNoise2D(tile.X, tile.Y) <= fill)
				_terrain[tile.X, tile.Y] = feature.Terrain;
		}
	}

	/// <summary>Ламана через точки, згладжена кубічною інтерполяцією (Catmull-Rom), з довжинами від початку.</summary>
	private static Polyline SmoothPath(List<Vector2> points)
	{
		const int Steps = 12;
		var result = new List<Vector2> { points[0] };
		for (int i = 0; i < points.Count - 1; i++)
		{
			var before = points[Mathf.Max(i - 1, 0)];
			var after = points[Mathf.Min(i + 2, points.Count - 1)];
			for (int s = 1; s <= Steps; s++)
				result.Add(points[i].CubicInterpolate(points[i + 1], before, after, s / (float)Steps));
		}
		return new Polyline(result);
	}

	private sealed class Polyline
	{
		private readonly List<Vector2> _points;
		public float[] Lengths { get; }

		public Polyline(List<Vector2> points)
		{
			_points = points;
			Lengths = new float[points.Count];
			for (int i = 1; i < points.Count; i++)
				Lengths[i] = Lengths[i - 1] + points[i].DistanceTo(points[i - 1]);
		}

		/// <summary>Відстань від точки до лінії; along — де на лінії (від початку) найближча точка.</summary>
		public float DistanceTo(Vector2 p, out float along)
		{
			float best = float.MaxValue;
			along = 0f;
			for (int i = 0; i < _points.Count - 1; i++)
			{
				var closest = Geometry2D.GetClosestPointToSegment(p, _points[i], _points[i + 1]);
				float distance = p.DistanceTo(closest);
				if (distance < best)
				{
					best = distance;
					along = Lengths[i] + closest.DistanceTo(_points[i]);
				}
			}
			return best;
		}
	}

	/// <summary>
	/// Річка «Дніпро»: з озера на південь уздовж східного краю карти, з плавними вигинами.
	/// Дає чайкам дорогу до королівського табору.
	/// </summary>
	private void CarveRiver(Vector2 lake)
	{
		// Річка не торкається східного краю: за краєм вода «віддзеркалюється» (AreaTerrain) — там видно широке плесо,
		// куди чайці не можна. Вигин ±1 і ширина 2 → щонайменше клітинка берега.
		int riverX = Mathf.Min(Mathf.RoundToInt(Width * 0.92f), Width - 4);
		for (int y = Mathf.RoundToInt(lake.Y); y < Height; y++)
		{
			int x = riverX + Mathf.RoundToInt(DetMath.Sin(y * 0.35f) * 1.2f);
			for (int dx = 0; dx < 2; dx++)
				SetWater(new Vector2I(x + dx, y));
		}

		// Протока від озера до річки, щоб вони були одним плесом.
		for (int x = Mathf.RoundToInt(lake.X); x <= riverX + 1; x++)
		{
			SetWater(new Vector2I(x, Mathf.RoundToInt(lake.Y)));
			SetWater(new Vector2I(x, Mathf.RoundToInt(lake.Y) + 1));
		}
	}

	private void SetWater(Vector2I tile)
	{
		if (!InBounds(tile))
			return;
		_terrain[tile.X, tile.Y] = Terrain.Water;
		_wood[tile.X, tile.Y] = 0;
	}
}
