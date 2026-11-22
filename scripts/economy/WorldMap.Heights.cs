using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Рельєф: уся карта злегка хвиляста — пологі горби й долини з шуму, поверх них горби з рис карти
/// (<see cref="MapFeature.Hill"/>) з гребенями й сідловинами, а під суцільними скелями — лише невеликий виступ
/// (гора не вкрита каменем цілком: каміння лежить на крутих схилах окремими брилами — <see cref="SlopeAt"/>).
/// Біля води — рівно, тож береги й річки не ламаються; довкола місця старту й табору Корони — теж рівно.
/// Логіка гри лишається на клітинках: висота лише піднімає чи опускає землю, будівлі, дерева, людей і воїнів.
/// Вбудовані засоби Godot замість окремої бібліотеки рельєфу (Terrain3D, HTerrain): ті мають свій рендер і редактор
/// і нічого не знають про нашу сітку, пошук шляху й будівництво.
/// Висоти — у пікселях маски місцевості (альфа-канал, як бачить шейдер землі), тож земля й предмети на ній збігаються:
/// альфа 0 — <see cref="HillBase"/> нижче рівнини, 1 — <see cref="HillScale"/> вище за найглибшу долину.
/// </summary>
public partial class WorldMap
{
	/// <summary>Розмах висот, м: альфа-канал маски від 0 до 1 — стільки (від найглибшої долини до найвищого горба).</summary>
	public const float HillScale = 5f;
	/// <summary>Найглибша долина, м нижче рівня води (альфа 0): земля може й опускатися, вода лишається на 0.</summary>
	public const float HillBase = 1f;
	/// <summary>Висота виступу під суцільними скелями, м: мала, щоб скелі не ставали горою з каменю.</summary>
	private const float RockHill = 0.6f;
	/// <summary>Хвилястість усієї карти: горби й долини з шуму, ± стільки метрів (долини трохи м'якші).</summary>
	private const float ReliefAmplitude = 0.9f;
	private const float ReliefFrequency = 0.05f;
	/// <summary>За скільки клітинок від місця старту й від табору Корони земля від рівної переходить у хвилясту.</summary>
	private const float FlatRise = 3f;
	/// <summary>З якої відстані від води (клітинок) земля починає підніматися і де вже може бути повна висота.</summary>
	private const float ShoreFlat = 1.5f, ShoreRise = 4f;

	/// <summary>Висоти по пікселях маски (сторона — клітинки з полями × MaskDetail), уже квантовані, як у текстурі.</summary>
	private float[,] _heightPixels = new float[0, 0];

	/// <summary>Чи є на карті рельєф (без нього шейдер не зсуває землю, а предмети стоять на нулі).</summary>
	public bool HasHills { get; private set; }

	/// <summary>Природні висоти — до терас під будівлями (<see cref="SetTerrace"/>).</summary>
	private float[,] _naturalPixels = new float[0, 0];
	/// <summary>Тераси: клітинка з будівлею → висота її землі.</summary>
	private readonly Dictionary<Vector2I, float> _terraces = new();
	/// <summary>Маска місцевості й матеріал землі — щоб перемалювати висоти в місці тераси.</summary>
	private Image? _mask;
	private ShaderMaterial? _groundMaterial;

	/// <summary>Висота землі в точці (як її малює шейдер землі): 0 — рівень води, у долині від'ємна.</summary>
	public float HeightAt(Vector3 position) => Sample(_heightPixels, position);

	private float Sample(float[,] pixels, Vector3 position)
	{
		int width = pixels.GetLength(0), height = pixels.GetLength(1);
		if (!HasHills || width == 0)
			return 0f;
		var size = new Vector2(Width + 2 * Margin, Height + 2 * Margin) * TileSize;
		var origin = -size / 2f;
		// Як фільтр текстури: центри текселів — у (i + 0,5) / N.
		float u = (position.X - origin.X) / size.X * width - 0.5f;
		float v = (position.Z - origin.Y) / size.Y * height - 0.5f;
		int x0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, width - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(v), 0, height - 1);
		int x1 = Mathf.Min(x0 + 1, width - 1), y1 = Mathf.Min(y0 + 1, height - 1);
		float fx = Mathf.Clamp(u - x0, 0f, 1f), fy = Mathf.Clamp(v - y0, 0f, 1f);
		float top = Mathf.Lerp(pixels[x0, y0], pixels[x1, y0], fx);
		float bottom = Mathf.Lerp(pixels[x0, y1], pixels[x1, y1], fx);
		return Mathf.Lerp(top, bottom, fy);
	}

	/// <summary>
	/// Тераса під будівлею: земля клітинки стає рівною на висоті своєї середини, а за пів клітинки
	/// довкола плавно сходить до природної — як майданчик, викопаний під хату на схилі. Знесена будівля (on = false)
	/// повертає природну землю. Перемальовується лише шматок маски довкола клітинки.
	/// </summary>
	public void SetTerrace(Vector2I tile, bool on)
	{
		if (!HasHills || !InBounds(tile))
			return;
		if (on)
		{
			if (_terraces.ContainsKey(tile))
				return;
			_terraces[tile] = Sample(_naturalPixels, TileCenter(tile));
		}
		else if (!_terraces.Remove(tile))
			return;
		RebuildHeightsAround(tile);
	}

	/// <summary>Чи є тераса (будівля) на клітинці — для вітрини й тестів.</summary>
	public bool HasTerrace(Vector2I tile) => _terraces.ContainsKey(tile);

	/// <summary>Висоти пікселів у клітинках довкола tile — природні з накладеними терасами; маска й текстура — теж.</summary>
	private void RebuildHeightsAround(Vector2I tile)
	{
		const int Reach = 2;
		int pixelsX = _heightPixels.GetLength(0), pixelsY = _heightPixels.GetLength(1);
		int fromX = Mathf.Max(0, (tile.X - Reach + Margin) * MaskDetail), toX = Mathf.Min(pixelsX, (tile.X + Reach + 1 + Margin) * MaskDetail);
		int fromY = Mathf.Max(0, (tile.Y - Reach + Margin) * MaskDetail), toY = Mathf.Min(pixelsY, (tile.Y + Reach + 1 + Margin) * MaskDetail);
		for (int px = fromX; px < toX; px++)
			for (int py = fromY; py < toY; py++)
			{
				float tx = (px + 0.5f) / MaskDetail - Margin - 0.5f, ty = (py + 0.5f) / MaskDetail - Margin - 0.5f;
				float h = _naturalPixels[px, py];
				for (int dx = -1; dx <= 1; dx++)
					for (int dy = -1; dy <= 1; dy++)
					{
						var near = new Vector2I(Mathf.RoundToInt(tx) + dx, Mathf.RoundToInt(ty) + dy);
						if (!_terraces.TryGetValue(near, out float level))
							continue;
						// У межах клітинки (до 0,5 від середини) — рівно; далі до 1 — схил до того, що було.
						float d = Mathf.Max(Mathf.Abs(tx - near.X), Mathf.Abs(ty - near.Y));
						h = Mathf.Lerp(h, level, 1f - Mathf.SmoothStep(0.5f, 1f, d));
					}
				_heightPixels[px, py] = Mathf.Round((h + HillBase) / HillScale * 255f) / 255f * HillScale - HillBase;
				_mask?.SetPixel(px, py, _mask.GetPixel(px, py) with { A = (_heightPixels[px, py] + HillBase) / HillScale });
			}
		if (_mask is not null && _groundMaterial?.GetShaderParameter("terrain_mask").As<ImageTexture>() is { } texture)
			texture.Update(_mask);
	}

	/// <summary>Та сама точка, поставлена на землю.</summary>
	public Vector3 Ground(Vector3 position) => position with { Y = HeightAt(position) };

	/// <summary>Середина клітинки на землі — туди стають будівлі.</summary>
	public Vector3 TileGround(Vector2I tile) => Ground(TileCenter(tile));

	/// <summary>Крутизна клітинки: найбільший перепад висоти до сусідніх клітинок, м (0 — рівно).</summary>
	public float SlopeAt(Vector2I tile)
	{
		if (!HasHills)
			return 0f;
		float here = HeightAt(TileCenter(tile));
		float slope = 0f;
		foreach (var step in new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right })
		{
			if (InBounds(tile + step))
				slope = Mathf.Max(slope, Mathf.Abs(HeightAt(TileCenter(tile + step)) - here));
		}
		return slope;
	}

	/// <summary>Де промінь з камери торкається землі (з рельєфом — кілька уточнень від площини на нулі).</summary>
	public bool RayToGround(Vector3 origin, Vector3 direction, out Vector3 point)
	{
		point = default;
		if (direction.Y > -0.001f)
			return false;
		point = origin + direction * (-origin.Y / direction.Y);
		for (int i = 0; i < 4 && HasHills; i++)
		{
			float ground = HeightAt(point);
			point = origin + direction * ((ground - origin.Y) / direction.Y);
		}
		return true;
	}

	/// <summary>
	/// Висоти клітинок з полями: хвилястість з шуму, виступи під скелями й горби з рис карти, згладжені й притиснуті
	/// біля води, старту й табору; далі — по пікселях маски (білінійно, квантовано до байта альфа-каналу).
	/// </summary>
	private void BuildHeights(List<(MapFeature Feature, float[,] Shape)> hills, int seed)
	{
		var raw = new float[Width, Height];
		// Пологі горби й долини на всій карті: кілька октав шуму — великі хвилі з дрібнішими нерівностями.
		var relief = new FastNoiseLite
		{
			Seed = seed + 20,
			Frequency = ReliefFrequency,
			FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
			FractalOctaves = 3,
		};
		// Гребені й сідловини на горбах з рис: горб — не рівний купол.
		var ridges = new FastNoiseLite { Seed = seed + 21, Frequency = 0.16f };
		foreach (var tile in AllTiles())
		{
			int rocks = 0, count = 0;
			for (int dx = -2; dx <= 2; dx++)
				for (int dy = -2; dy <= 2; dy++)
				{
					var near = tile + new Vector2I(dx, dy);
					if (!InBounds(near))
						continue;
					count++;
					if (_terrain[near.X, near.Y] == Terrain.Rock)
						rocks++;
				}
			float rock = RockHill * Mathf.SmoothStep(0.1f, 0.6f, rocks / (float)count);
			float wave = relief.GetNoise2D(tile.X, tile.Y);
			float ground = wave >= 0f ? wave * ReliefAmplitude : wave * ReliefAmplitude * 0.7f;
			raw[tile.X, tile.Y] = ground + rock;
		}
		foreach (var (feature, shape) in hills)
			foreach (var tile in AllTiles())
			{
				float hill = feature.Hill * shape[tile.X, tile.Y] * (0.85f + 0.15f * ridges.GetNoise2D(tile.X, tile.Y));
				raw[tile.X, tile.Y] = Mathf.Max(raw[tile.X, tile.Y], hill);
			}

		var water = WaterDistance();
		var flat = FlatMask();
		for (int pass = 0; pass < 2; pass++)
			raw = Blur(raw);
		HasHills = false;
		foreach (var tile in AllTiles())
		{
			float shore = Mathf.SmoothStep(ShoreFlat, ShoreRise, water[tile.X, tile.Y]);
			float h = Mathf.Clamp(raw[tile.X, tile.Y] * shore * flat[tile.X, tile.Y], -HillBase, HillScale - HillBase);
			raw[tile.X, tile.Y] = h;
			HasHills |= Mathf.Abs(h) > 0.05f;
		}

		// Пікселі маски: клітинки з полями (поля — продовження краю, що сходить нанівець), білінійно.
		int areaWidth = Width + 2 * Margin, areaHeight = Height + 2 * Margin;
		int pixelsX = areaWidth * MaskDetail, pixelsY = areaHeight * MaskDetail;
		_heightPixels = new float[pixelsX, pixelsY];
		_naturalPixels = _heightPixels;
		_terraces.Clear();
		if (!HasHills)
			return;
		for (int px = 0; px < pixelsX; px++)
			for (int py = 0; py < pixelsY; py++)
			{
				// Центр пікселя в клітинках карти.
				float tx = (px + 0.5f) / MaskDetail - Margin - 0.5f, ty = (py + 0.5f) / MaskDetail - Margin - 0.5f;
				int x0 = Mathf.FloorToInt(tx), y0 = Mathf.FloorToInt(ty);
				float fx = tx - x0, fy = ty - y0;
				float h = Mathf.Lerp(
					Mathf.Lerp(AreaHeight(raw, x0, y0), AreaHeight(raw, x0 + 1, y0), fx),
					Mathf.Lerp(AreaHeight(raw, x0, y0 + 1), AreaHeight(raw, x0 + 1, y0 + 1), fx), fy);
				_heightPixels[px, py] = Mathf.Round((h + HillBase) / HillScale * 255f) / 255f * HillScale - HillBase;
			}
		// Природні висоти — окремо: тераси під будівлями (SetTerrace) накладаються на них і знімаються без сліду.
		_naturalPixels = (float[,])_heightPixels.Clone();
	}

	/// <summary>
	/// Де земля рівна (0) чи хвиляста (1): довкола місця старту (там стає Ратуша) і коронного табору з частоколом —
	/// рівно, з плавним переходом за <see cref="FlatRise"/> клітинок.
	/// </summary>
	private float[,] FlatMask()
	{
		var starts = StartCenters();
		var camp = CampBox.Size.X > 0 ? CampBox.Grow(1) : (Rect2I?)null;
		var flat = new float[Width, Height];
		foreach (var tile in AllTiles())
		{
			var p = new Vector2(tile.X, tile.Y);
			float f = 1f;
			foreach (var start in starts)
				f = Mathf.Min(f, Mathf.SmoothStep(StartClearRadius, StartClearRadius + FlatRise, p.DistanceTo(start)));
			if (camp is { } box)
				f = Mathf.Min(f, Mathf.SmoothStep(0f, FlatRise, p.DistanceTo(ClosestInBox(box, p))));
			flat[tile.X, tile.Y] = f;
		}
		return flat;
	}

	/// <summary>Альфа-канал маски місцевості — висоти для шейдера землі (маска вже збільшена до пікселів висот).</summary>
	private void WriteHeights(Image mask)
	{
		if (!HasHills || mask.GetWidth() != _heightPixels.GetLength(0) || mask.GetHeight() != _heightPixels.GetLength(1))
			return;
		for (int x = 0; x < mask.GetWidth(); x++)
			for (int y = 0; y < mask.GetHeight(); y++)
				mask.SetPixel(x, y, mask.GetPixel(x, y) with { A = (_heightPixels[x, y] + HillBase) / HillScale });
	}

	/// <summary>Висота клітинки, а за краєм карти — висота краю, що сходить нанівець на полях.</summary>
	private float AreaHeight(float[,] raw, int x, int y)
	{
		int cx = Mathf.Clamp(x, 0, Width - 1), cy = Mathf.Clamp(y, 0, Height - 1);
		float outside = Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(y - cy));
		return raw[cx, cy] * Mathf.Clamp(1f - outside / Margin, 0f, 1f);
	}

	/// <summary>Скільки клітинок до найближчої води (пошук ушир від усієї води разом).</summary>
	private float[,] WaterDistance()
	{
		var distance = new float[Width, Height];
		var queue = new Queue<Vector2I>();
		foreach (var tile in AllTiles())
		{
			bool wet = _terrain[tile.X, tile.Y] == Terrain.Water;
			distance[tile.X, tile.Y] = wet ? 0f : float.MaxValue;
			if (wet)
				queue.Enqueue(tile);
		}
		var steps = new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };
		while (queue.Count > 0)
		{
			var tile = queue.Dequeue();
			foreach (var step in steps)
			{
				var next = tile + step;
				if (!InBounds(next) || distance[next.X, next.Y] <= distance[tile.X, tile.Y] + 1f)
					continue;
				distance[next.X, next.Y] = distance[tile.X, tile.Y] + 1f;
				queue.Enqueue(next);
			}
		}
		return distance;
	}

	private float[,] Blur(float[,] source)
	{
		var result = new float[Width, Height];
		foreach (var tile in AllTiles())
		{
			float sum = 0f;
			int count = 0;
			for (int dx = -1; dx <= 1; dx++)
				for (int dy = -1; dy <= 1; dy++)
				{
					var near = tile + new Vector2I(dx, dy);
					if (!InBounds(near))
						continue;
					sum += source[near.X, near.Y];
					count++;
				}
			result[tile.X, tile.Y] = sum / count;
		}
		return result;
	}
}
