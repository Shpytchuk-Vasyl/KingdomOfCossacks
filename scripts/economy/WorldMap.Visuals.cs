using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Вигляд місцевості: земля, вода, скелі, ліс, лука, пеньки — шари MultiMesh, поділені на квадрати.
/// </summary>
public partial class WorldMap
{
	/// <summary>Дерева кожної клітинки лісу: шар MultiMesh (свій у кожного квадрата карти), номер екземпляра, місце в клітинці.</summary>
	private readonly Dictionary<Vector2I, List<(MultiMesh Layer, int Index, int Slot)>> _trees = new();
	/// <summary>Пеньки вирубаних клітинок — шар на квадрат карти (<see cref="ChunkOf"/>).</summary>
	private readonly Dictionary<Vector2I, StumpLayer> _stumps = new();

	/// <summary>Скільки клітинок декоративної природи (ліс, луки, вода далі) видно за краєм карти.</summary>
	private const int Margin = 6;
	/// <summary>Пікселів карти місцевості на клітинку: межі лісу, скель і берега згладжені.</summary>
	private const int MaskDetail = 4;
	/// <summary>Квадратів сітки землі на клітинку — щоб берег плавно опускався під воду.</summary>
	private const int GroundDetail = 3;
	private const int TreesPerTile = 3;
	/// <summary>
	/// Сторона квадрата (клітинок), на які поділено ліс, луки й каміння: у кожного квадрата свої MultiMesh
	/// з власною рамкою, тож камера й каскади тіней відкидають усе поза кадром. Менші квадрати точніше
	/// відсікають, але дають більше викликів малювання: 8 клітинок (16 м) — ще −0,1 млн трикутників,
	/// зате +180 викликів проти 16 клітинок (32 м) на тест-карті crowded (__docs/architecture/rendering.md).
	/// </summary>
	private const int ChunkTiles = 16;
	/// <summary>
	/// Трава й квіти далі за стільки метрів від камери не малюються: камера ПК — 30 м, телефона — 18 м,
	/// а далі кущик трави — менше пікселя. На Mobile без плавного згасання, запас — проти мерехтіння на межі.
	/// </summary>
	private const float MeadowVisibleTo = 50f;
	/// <summary>
	/// Дуже низька графіка: квадрати лісу й каміння далі за стільки метрів від камери не малюються (на Huawei природа —
	/// чверть кадру). Камера телефона — 18 м, тож ближня природа лишається, зникає лише смуга під обрієм.
	/// </summary>
	private const float NatureVisibleTo = 65f;
	private const float MeadowVisibleMargin = 5f;
	private const int RocksPerTile = 3;
	/// <summary>Вода трохи над землею: межу берега малює шейдер води по пікселях, а не сітка.</summary>
	private const float WaterLevel = 0.02f;
	/// <summary>Брили й пеньки KayKit удвічі менші за нашу клітинку — збільшуємо.</summary>
	private const float NatureScale = 1.9f;
	// Дерева, кущі, трава, квіти й пеньки — менші за «справжні»: будівля вміщається в клітинку 2 м (хата ~1,25 м
	// заввишки), людина ~0,7 м, тож дерево ~1,6–1,8 м — трохи вище за хату, а не вдвічі.
	private const float PlantScale = 0.6f;

	/// <summary>Земля, вода, скелі, ліс і трава — кроками (між ними екран завантаження малює кадр).</summary>
	private IEnumerable<object?> BuildVisuals(int seed)
	{
		var decor = new FastNoiseLite { Seed = seed + 1, Frequency = 0.12f };
		int width = Width + 2 * Margin, height = Height + 2 * Margin;
		var area = new Terrain[width, height];
		var mask = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
		for (int i = 0; i < width; i++)
			for (int j = 0; j < height; j++)
			{
				var terrain = AreaTerrain(new Vector2I(i - Margin, j - Margin), decor);
				area[i, j] = terrain;
				mask.SetPixel(i, j, new Color(terrain == Terrain.Forest ? 1 : 0, terrain == Terrain.Rock ? 1 : 0, terrain == Terrain.Water ? 1 : 0));
			}
		// Кубічне збільшення округлює межі: озеро, ліс і скелі без «сходинок» клітинок.
		mask.Resize(width * MaskDetail, height * MaskDetail, Image.Interpolation.Cubic);
		WriteHeights(mask);
		yield return "висоти";

		var size = new Vector2(width, height) * TileSize;
		var origin = -size / 2f;
		// Маска й матеріал лишаються в руках: тераси під будівлями (SetTerrace) перемальовують висоти в них.
		_mask = mask;
		var plane = new PlaneMesh { Size = size, SubdivideWidth = width * GroundDetail - 1, SubdivideDepth = height * GroundDetail - 1 };
		_groundMaterial = Visual.Nature.Ground(mask, origin, size, Visual.Nature.VertexStep(plane), HasHills ? HillScale : 0f, HasHills ? HillBase : 0f);
		_groundMaterial.SetShaderParameter("wear_mask", CreateWear(mask.GetWidth(), mask.GetHeight()));
		AddChild(new MeshInstance3D
		{
			Mesh = plane,
			MaterialOverride = _groundMaterial,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			// Під водою шейдер опускає дно нижче рамки сітки.
			ExtraCullMargin = 2f,
		});
		AddWater(area, Visual.Nature.Water(mask, origin, size));
		yield return "земля й вода";

		int natureFirst = GetChildCount();
		AddRocks(seed);
		yield return "скелі";
		AddForest(area, seed);
		_nature.Clear();
		for (int i = natureFirst; i < GetChildCount(); i++)
		{
			if (GetChild(i) is MultiMeshInstance3D layer)
				_nature.Add(layer);
		}
		yield return "ліс";
		AddMeadow(area, seed);
		yield return "луки";
	}

	/// <summary>
	/// Місцевість карти, а за краєм — декоративна: вода — дзеркально від краю (річка тече далі, а ставок біля краю
	/// лишається ставком, а не смугою до обрію), решта — здебільшого ліс.
	/// </summary>
	private Terrain AreaTerrain(Vector2I tile, FastNoiseLite decor)
	{
		if (InBounds(tile))
			return TerrainAt(tile);
		var edge = new Vector2I(Mathf.Clamp(tile.X, 0, Width - 1), Mathf.Clamp(tile.Y, 0, Height - 1));
		if (IsMirroredWater(tile, edge))
			return Terrain.Water;
		float outside = (tile - edge).Length();
		return decor.GetNoise2D(tile.X, tile.Y) > 0.15f - outside * 0.12f ? Terrain.Forest : Terrain.Grass;
	}

	/// <summary>
	/// Клітинка за краєм — вода, якщо вода суцільна від краю всередину на ту саму глибину (дзеркало):
	/// −1 від краю дивиться на клітинку краю, −2 — ще й на наступну, і так далі.
	/// </summary>
	private bool IsMirroredWater(Vector2I tile, Vector2I edge)
	{
		var outside = tile - edge;
		var inward = new Vector2I(-System.Math.Sign(outside.X), -System.Math.Sign(outside.Y));
		int depth = Mathf.Max(Mathf.Abs(outside.X), Mathf.Abs(outside.Y));
		for (int n = 0; n < depth; n++)
		{
			var inside = edge + new Vector2I(inward.X * Mathf.Min(n, Mathf.Abs(outside.X) - 1), inward.Y * Mathf.Min(n, Mathf.Abs(outside.Y) - 1));
			if (!InBounds(inside) || TerrainAt(inside) != Terrain.Water)
				return false;
		}
		return true;
	}

	private static Vector2I AreaTile(int i, int j) => new(i - Margin, j - Margin);

	/// <summary>Плесо: квадрати над водою й на клітинку довкола (далі берег відрізає шейдер).</summary>
	private void AddWater(Terrain[,] area, Material material)
	{
		var tool = new SurfaceTool();
		tool.Begin(Mesh.PrimitiveType.Triangles);
		tool.SetNormal(Vector3.Up);
		float half = TileSize / 2f;
		for (int i = 0; i < area.GetLength(0); i++)
			for (int j = 0; j < area.GetLength(1); j++)
			{
				if (!NearArea(area, i, j, 1, Terrain.Water))
					continue;
				var c = TileCenter(AreaTile(i, j)) + Vector3.Up * WaterLevel;
				var a = c + new Vector3(-half, 0, -half);
				var b = c + new Vector3(half, 0, -half);
				var d = c + new Vector3(half, 0, half);
				var e = c + new Vector3(-half, 0, half);
				foreach (var corner in new[] { a, b, d, a, d, e })
					tool.AddVertex(corner);
			}
		AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
	}

	private static bool NearArea(Terrain[,] area, int i, int j, int radius, Terrain terrain)
	{
		for (int x = i - radius; x <= i + radius; x++)
			for (int y = j - radius; y <= j + radius; y++)
			{
				if (x >= 0 && y >= 0 && x < area.GetLength(0) && y < area.GetLength(1) && area[x, y] == terrain)
					return true;
			}
		return false;
	}

	/// <summary>Схил (перепад до сусідньої клітинки, м), від якого на траві й у лісі лежать брили.</summary>
	private const float BoulderSlope = 0.4f;
	/// <summary>Брили на схилах по клітинках — ховаються під будівлею (<see cref="SetOccupied"/>).</summary>
	private readonly Dictionary<Vector2I, List<(MultiMesh Layer, int Index, Transform3D At)>> _boulders = new();

	/// <summary>
	/// Скеля — кілька брил KayKit різного розміру на клітинці (або сірі брили з коду). На крутих схилах горбів —
	/// окремі менші брили: гора трав'яна, а каміння лежить там, де круто, а не вкриває її цілком.
	/// </summary>
	private void AddRocks(int seed)
	{
		var tiles = AllTiles().Where(t => TerrainAt(t) == Terrain.Rock).ToList();
		var rockMeshes = Visual.ModelLibrary.Def.Rocks.Select(Visual.ModelLibrary.Mesh).OfType<ArrayMesh>().ToList();
		if (rockMeshes.Count > 0)
		{
			for (int k = 0; k < RocksPerTile; k++)
			{
				int slot = k;
				AddChunked(rockMeshes[k % rockMeshes.Count], tiles.Select(t => (t, RockTransform(t, slot))).ToList(), null, false);
			}
			AddBoulders(rockMeshes);
			return;
		}

		var rng = new RandomNumberGenerator { Seed = (ulong)seed };
		var rockColor = new Color(0.47f, 0.45f, 0.43f);
		var rockMesh = Combine(new (PrimitiveMesh, Transform3D, Color)[]
		{
			(new BoxMesh { Size = new Vector3(1.1f, 0.7f, 0.9f) }, new Transform3D(new Basis(Vector3.Up, 0.3f), new Vector3(-0.15f, 0.3f, 0)), rockColor),
			(new BoxMesh { Size = new Vector3(0.6f, 0.5f, 0.6f) }, new Transform3D(new Basis(Vector3.Up, 0.9f), new Vector3(0.4f, 0.25f, 0.35f)), rockColor.Darkened(0.1f)),
			(new BoxMesh { Size = new Vector3(0.4f, 0.3f, 0.4f) }, new Transform3D(new Basis(Vector3.Up, 0.5f), new Vector3(0.3f, 0.15f, -0.45f)), rockColor),
		});
		AddChunked(rockMesh, tiles.Select(t => (t, new Transform3D(new Basis(Vector3.Up, rng.Randf() * Mathf.Tau), TileGround(t)))).ToList(), null, false);
	}

	/// <summary>
	/// Ліс: по три дерева на клітинку, породи плямами (бір, діброва, мішаний ліс), квадратами карти.
	/// Вирубана клітинка — три пеньки (<see cref="StumpLayer"/>). За краєм карти — декоративний ліс без тіней
	/// і кущі на узліссі.
	/// </summary>
	private void AddForest(Terrain[,] area, int seed)
	{
		// Дуже низька графіка — у середньому півтора дерева на клітинку замість трьох і без кущів за краєм.
		bool minimal = Settings.Graphics.Minimal;
		var kinds = new FastNoiseLite { Seed = seed + 2, Frequency = 0.07f };
		var trees = new List<(Vector2I Tile, int Slot, Visual.TreeKind Kind)>();
		var decorTrees = new List<(Vector2I Tile, int Slot, Visual.TreeKind Kind)>();
		var bushes = new List<Vector2I>();
		for (int i = 0; i < area.GetLength(0); i++)
			for (int j = 0; j < area.GetLength(1); j++)
			{
				var tile = AreaTile(i, j);
				if (area[i, j] == Terrain.Forest)
				{
					if (!InBounds(tile))
					{
						decorTrees.Add((tile, 0, KindAt(tile, 0, kinds)));
						continue;
					}
					int slots = minimal ? 1 + (int)(Hash(tile, 9) % 2) : TreesPerTile;
					for (int slot = 0; slot < slots; slot++)
						trees.Add((tile, slot, KindAt(tile, slot, kinds)));
				}
				else if (!minimal && area[i, j] == Terrain.Grass && !InBounds(tile) && NearArea(area, i, j, 1, Terrain.Forest) && Hash(tile, 5) % 2 == 0)
				{
					bushes.Add(tile);
				}
			}

		foreach (var group in trees.GroupBy(t => t.Kind))
		{
			var items = group.ToList();
			var placed = AddChunked(Visual.Nature.Tree(group.Key), items.Select(t => (t.Tile, TreeTransform(t.Tile, 1f, t.Slot))).ToList(),
				items.Select(t => Visual.Nature.Tint(Hash(t.Tile, t.Slot))).ToList(), true);
			for (int n = 0; n < items.Count; n++)
				SlotsOf(_trees, items[n].Tile).Add((placed[n].Layer, placed[n].Index, items[n].Slot));
		}
		// За краєм — по одному більшому дереву на клітинку: здалеку ліс так само густий, а трикутників утричі менше.
		foreach (var group in decorTrees.GroupBy(t => t.Kind))
		{
			AddChunked(Visual.Nature.Tree(group.Key), group.Select(t => (t.Tile, ScatterTransform(t.Tile, 4, 0.4f, 1.2f))).ToList(),
				group.Select(t => Visual.Nature.Tint(Hash(t.Tile, t.Slot))).ToList(), false);
		}
		AddChunked(Visual.Nature.Bush, bushes.Select(t => (t, ScatterTransform(t, 6, 0.8f, 0.5f))).ToList(),
			bushes.Select(t => Visual.Nature.Tint(Hash(t, 6))).ToList(), false);

		if (Visual.ModelLibrary.Mesh(Visual.ModelLibrary.Def.Stump) is not { } stump)
			return;
		foreach (var chunk in _trees.Keys.GroupBy(ChunkOf))
		{
			// Поки нічого не вирубано, жоден пеньок не малюється; місця — справжні, щоб рамка шару була в межах квадрата.
			var layer = AddInstances(stump, chunk.SelectMany(t => Enumerable.Range(0, TreesPerTile).Select(slot => StumpTransform(t, slot))).ToList(), null, false);
			_stumps[chunk.Key] = new StumpLayer(layer, StumpTransform);
		}
	}

	/// <summary>Порода: де шум низький — бір (сосни, ялини), де високий — діброва (дуби, берези), між ними — мішаний ліс.</summary>
	private static Visual.TreeKind KindAt(Vector2I tile, int slot, FastNoiseLite kinds)
	{
		float noise = kinds.GetNoise2D(tile.X, tile.Y);
		uint hash = Hash(tile, slot + 3);
		bool conifer = noise < -0.12f || noise <= 0.12f && hash % 2 == 0;
		bool second = hash / 2 % 3 == 0;
		return conifer
			? second ? Visual.TreeKind.Spruce : Visual.TreeKind.Pine
			: second ? Visual.TreeKind.Birch : Visual.TreeKind.Oak;
	}

	/// <summary>Трава кущиками на луках і плями польових квітів (маки, ромашки, волошки). Біля води — пісок, без трави.</summary>
	private void AddMeadow(Terrain[,] area, int seed)
	{
		var patches = new FastNoiseLite { Seed = seed + 3, Frequency = 0.09f };
		var tufts = new List<(Vector2I, Transform3D)>();
		var flowers = new List<(Vector2I, Transform3D)>[3] { new(), new(), new() };
		for (int i = 0; i < area.GetLength(0); i++)
			for (int j = 0; j < area.GetLength(1); j++)
			{
				var tile = AreaTile(i, j);
				if (area[i, j] != Terrain.Grass || NearArea(area, i, j, 1, Terrain.Water))
					continue;
				for (int k = 0; k < 3; k++)
					tufts.Add((tile, ScatterTransform(tile, 10 + k, 0.8f, 0.6f)));
				float bloom = patches.GetNoise2D(tile.X, tile.Y);
				if (bloom < 0.2f)
					continue;
				int kind = Mathf.PosMod(Mathf.FloorToInt(patches.GetNoise2D(tile.X + 500, tile.Y) * 6), 3);
				for (int k = 0; k < 2; k++)
					flowers[kind].Add((tile, ScatterTransform(tile, 20 + k, 0.9f, 0.5f)));
			}

		var tint = new Color(1, 1, 1);
		int first = GetChildCount();
		AddChunked(Visual.Nature.Tuft, tufts, tufts.Select((_, n) => Visual.Nature.Tint((uint)n * 2654435761u)).ToList(), false, MeadowVisibleTo);
		for (int kind = 0; kind < flowers.Length; kind++)
			AddChunked(Visual.Nature.Flowers(kind), flowers[kind], flowers[kind].Select(_ => tint).ToList(), false, MeadowVisibleTo);
		// Трава й квіти — за налаштуванням графіки (Settings): низька й середня їх ховають, одразу, без нової карти.
		_meadow.Clear();
		for (int i = first; i < GetChildCount(); i++)
			_meadow.Add((MultiMeshInstance3D)GetChild(i));
		AddToGroup(ISettingsListener.Group);
		ApplySettings();
	}

	/// <summary>Шари трави й квітів (<see cref="AddMeadow"/>).</summary>
	private readonly List<MultiMeshInstance3D> _meadow = new();
	/// <summary>Шари каміння й лісу (з пеньками): дуже низька графіка їх далеко не малює (<see cref="NatureVisibleTo"/>).</summary>
	private readonly List<MultiMeshInstance3D> _nature = new();

	public void ApplySettings()
	{
		bool meadow = Settings.Graphics.Meadow;
		foreach (var layer in _meadow)
			layer.Visible = meadow;
		float far = Settings.Graphics.Minimal ? NatureVisibleTo : 0f;
		foreach (var layer in _nature)
		{
			layer.VisibilityRangeEnd = far;
			layer.VisibilityRangeEndMargin = far > 0f ? MeadowVisibleMargin : 0f;
		}
	}

	private static List<(MultiMesh Layer, int Index, int Slot)> SlotsOf(Dictionary<Vector2I, List<(MultiMesh Layer, int Index, int Slot)>> slots, Vector2I tile)
	{
		if (!slots.TryGetValue(tile, out var list))
		{
			list = new List<(MultiMesh Layer, int Index, int Slot)>();
			slots[tile] = list;
		}
		return list;
	}

	private IEnumerable<Vector2I> AllTiles()
	{
		for (int x = 0; x < Width; x++)
			for (int y = 0; y < Height; y++)
				yield return new Vector2I(x, y);
	}

	private static uint Hash(Vector2I tile, int slot) => (uint)(tile.X * 73856093 ^ tile.Y * 19349663 ^ slot * 83492791);

	/// <summary>Стовбур дерева в лісовій клітинці, найближчого до точки near (до нього підходить лісоруб).</summary>
	public Vector3 NearestTree(Vector2I tile, Vector3 near)
	{
		var best = TileCenter(tile);
		float bestDistance = float.MaxValue;
		for (int slot = 0; slot < TreesPerTile; slot++)
		{
			var trunk = TileCenter(tile) + SlotOffset(tile, slot);
			float distance = trunk.DistanceSquaredTo(near);
			if (distance < bestDistance)
			{
				bestDistance = distance;
				best = trunk;
			}
		}
		return Ground(best);
	}

	/// <summary>Зсув предмета в клітинці: три місця по колу, трохи випадково.</summary>
	private Vector3 SlotOffset(Vector2I tile, int slot)
	{
		uint hash = Hash(tile, slot);
		float angle = slot * Mathf.Tau / 3f + hash % 100 / 100f;
		float radius = TileSize * (0.18f + hash % 17 / 100f);
		return new Vector3(DetMath.Cos(angle), 0, DetMath.Sin(angle)) * radius;
	}

	private Transform3D TreeTransform(Vector2I tile, float growth, int slot)
	{
		uint hash = Hash(tile, slot);
		float size = PlantScale * growth * (0.8f + hash % 40 / 100f);
		return new Transform3D(new Basis(Vector3.Up, hash % 360 * Mathf.Pi / 180f).Scaled(new Vector3(size, size, size)), Ground(TileCenter(tile) + SlotOffset(tile, slot)));
	}

	private Transform3D StumpTransform(Vector2I tile, int slot)
	{
		uint hash = Hash(tile, slot);
		float size = PlantScale * NatureScale * (0.8f + hash % 40 / 100f);
		return new Transform3D(new Basis(Vector3.Up, hash % 360 * Mathf.Pi / 180f).Scaled(new Vector3(size, size, size)), Ground(TileCenter(tile) + SlotOffset(tile, slot)));
	}

	/// <summary>Брили на крутих схилах (не на скелях і не у воді): 0–2 на клітинку за хешем, менші за брили скель.</summary>
	private void AddBoulders(List<ArrayMesh> rockMeshes)
	{
		var items = new List<(Vector2I Tile, int Slot)>();
		foreach (var tile in AllTiles())
		{
			var terrain = TerrainAt(tile);
			if (terrain is Terrain.Rock or Terrain.Water || SlopeAt(tile) < BoulderSlope)
				continue;
			int count = (int)(Hash(tile, 9) % 3);
			for (int slot = 0; slot < count; slot++)
				items.Add((tile, slot));
		}
		GD.Print($"[карта] брил на схилах: {items.Count}");
		foreach (var group in items.GroupBy(i => Hash(i.Tile, i.Slot + 11) % (uint)rockMeshes.Count))
		{
			var members = group.ToList();
			var transforms = members.Select(i => (i.Tile, BoulderTransform(i.Tile, i.Slot))).ToList();
			var placed = AddChunked(rockMeshes[(int)group.Key], transforms, null, false);
			for (int n = 0; n < members.Count; n++)
				SlotsOf(_boulders, members[n].Tile).Add((placed[n].Layer, placed[n].Index, transforms[n].Item2));
		}
	}

	private Transform3D BoulderTransform(Vector2I tile, int slot)
	{
		uint hash = Hash(tile, slot + 13);
		float size = NatureScale * (0.45f + hash % 40 / 100f);
		return new Transform3D(new Basis(Vector3.Up, hash % 360 * Mathf.Pi / 180f).Scaled(new Vector3(size, size, size)), Ground(TileCenter(tile) + SlotOffset(tile, slot)));
	}

	private static List<(MultiMesh Layer, int Index, Transform3D At)> SlotsOf(Dictionary<Vector2I, List<(MultiMesh Layer, int Index, Transform3D At)>> slots, Vector2I tile)
	{
		if (!slots.TryGetValue(tile, out var list))
		{
			list = new List<(MultiMesh Layer, int Index, Transform3D At)>();
			slots[tile] = list;
		}
		return list;
	}

	private Transform3D RockTransform(Vector2I tile, int slot)
	{
		uint hash = Hash(tile, slot + 7);
		float size = NatureScale * (0.9f + hash % 60 / 100f);
		return new Transform3D(new Basis(Vector3.Up, hash % 360 * Mathf.Pi / 180f).Scaled(new Vector3(size, size, size)), Ground(TileCenter(tile) + SlotOffset(tile, slot)));
	}

	/// <summary>Випадкове місце в клітинці (spread — частка клітинки), поворот і розмір від minSize до minSize + 0,6 (× PlantScale).</summary>
	private Transform3D ScatterTransform(Vector2I tile, int salt, float spread, float minSize)
	{
		uint hash = Hash(tile, salt);
		var offset = new Vector3(hash % 101 / 100f - 0.5f, 0, hash / 101 % 101 / 100f - 0.5f) * TileSize * spread;
		float size = PlantScale * (minSize + hash / 10201 % 61 / 100f);
		return new Transform3D(new Basis(Vector3.Up, hash % 360 * Mathf.Pi / 180f).Scaled(new Vector3(size, size, size)), Ground(TileCenter(tile) + offset));
	}

	/// <summary>Збирає кілька примітивів в одну сітку: по поверхні на колір (для MultiMesh).</summary>
	private static ArrayMesh Combine((PrimitiveMesh Mesh, Transform3D At, Color Color)[] parts)
	{
		var result = new ArrayMesh();
		foreach (var group in parts.GroupBy(p => p.Color))
		{
			var tool = new SurfaceTool();
			tool.Begin(Mesh.PrimitiveType.Triangles);
			foreach (var part in group)
				tool.AppendFrom(part.Mesh, 0, part.At);
			tool.Commit(result);
			result.SurfaceSetMaterial(result.GetSurfaceCount() - 1, Visual.LowPoly.Material(group.Key));
		}
		return result;
	}

	/// <summary>Квадрат карти, до якого належить клітинка (і клітинки за краєм карти теж).</summary>
	private static Vector2I ChunkOf(Vector2I tile) => new((tile.X + Margin) / ChunkTiles, (tile.Y + Margin) / ChunkTiles);

	/// <summary>
	/// Шар однакових об'єктів, поділений на квадрати карти: у кожного квадрата свій MultiMesh (<see cref="AddInstances"/>).
	/// Повертає для кожного предмета (у тому ж порядку) його шар і номер екземпляра в ньому.
	/// </summary>
	private (MultiMesh Layer, int Index)[] AddChunked(Mesh mesh, List<(Vector2I Tile, Transform3D At)> items, List<Color>? tints, bool shadows, float visibleTo = 0f)
	{
		var placed = new (MultiMesh Layer, int Index)[items.Count];
		foreach (var chunk in Enumerable.Range(0, items.Count).GroupBy(n => ChunkOf(items[n].Tile)))
		{
			var members = chunk.ToList();
			var layer = AddInstances(mesh, members.Select(n => items[n].At).ToList(), tints is null ? null : members.Select(n => tints[n]).ToList(), shadows, visibleTo);
			for (int k = 0; k < members.Count; k++)
				placed[members[k]] = (layer, k);
		}
		return placed;
	}

	/// <summary>
	/// Шар однакових об'єктів. tints — відтінок листя кожного екземпляра (Visual.Nature, custom data);
	/// null — кольори з матеріалів сітки (каміння, пеньки). visibleTo — далі скількох метрів від камери не малювати (0 — завжди).
	/// Рамку (AABB) MultiMesh рахує сам за екземплярами, тож шар на квадрат карти відсікається камерою й тінями.
	/// </summary>
	private MultiMesh AddInstances(Mesh mesh, List<Transform3D> transforms, List<Color>? tints, bool shadows, float visibleTo = 0f)
	{
		var multiMesh = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseCustomData = tints is not null,
			Mesh = mesh,
		};
		multiMesh.InstanceCount = transforms.Count;
		for (int i = 0; i < transforms.Count; i++)
		{
			multiMesh.SetInstanceTransform(i, transforms[i]);
			if (tints is not null)
				multiMesh.SetInstanceCustomData(i, tints[i]);
		}

		AddChild(new MultiMeshInstance3D
		{
			Multimesh = multiMesh,
			CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
			VisibilityRangeEnd = visibleTo,
			VisibilityRangeEndMargin = visibleTo > 0f ? MeadowVisibleMargin : 0f,
		});
		return multiMesh;
	}

	private void UpdateTree(Vector2I tile)
	{
		int wood = _wood[tile.X, tile.Y];
		// Дерева ростуть разом із запасом; вирубаний ліс — пеньки.
		float growth = wood <= 0 ? 0.001f : 0.5f + 0.5f * wood / MaxWood;
		if (_trees.TryGetValue(tile, out var trees))
		{
			foreach (var (layer, index, slot) in trees)
				layer.SetInstanceTransform(index, TreeTransform(tile, growth, slot));
		}
		if (_stumps.TryGetValue(ChunkOf(tile), out var stumps))
			stumps.Show(tile, wood <= 0);
	}

	/// <summary>
	/// Пеньки одного квадрата карти: MultiMesh на всі дерева квадрата, але малюються лише перші
	/// VisibleInstanceCount — по TreesPerTile пеньків на кожну вирубану клітинку, поспіль. Решта екземплярів
	/// стоїть на своїх місцях у квадраті (щоб рамка шару не виходила за квадрат), але не малюється.
	/// </summary>
	private sealed class StumpLayer
	{
		private readonly MultiMesh _layer;
		private readonly System.Func<Vector2I, int, Transform3D> _place;
		private readonly List<Vector2I> _cut = new();

		public StumpLayer(MultiMesh layer, System.Func<Vector2I, int, Transform3D> place)
		{
			_layer = layer;
			_place = place;
			_layer.VisibleInstanceCount = 0;
		}

		/// <summary>Показує пеньки клітинки (cut) або прибирає їх: на звільнене місце стає остання вирубана клітинка.</summary>
		public void Show(Vector2I tile, bool cut)
		{
			int at = _cut.IndexOf(tile);
			bool shown = at >= 0;
			if (cut == shown || cut && (_cut.Count + 1) * TreesPerTile > _layer.InstanceCount)
				return;
			if (cut)
			{
				_cut.Add(tile);
				Place(_cut.Count - 1);
			}
			else
			{
				_cut[at] = _cut[^1];
				_cut.RemoveAt(_cut.Count - 1);
				if (at < _cut.Count)
					Place(at);
			}
			_layer.VisibleInstanceCount = _cut.Count * TreesPerTile;
		}

		private void Place(int at)
		{
			for (int slot = 0; slot < TreesPerTile; slot++)
				_layer.SetInstanceTransform(at * TreesPerTile + slot, _place(_cut[at], slot));
		}
	}
}
