using Godot;
using static KingdomOfCossacks.Visual.LowPoly;

namespace KingdomOfCossacks.Visual;

/// <summary>З якими сусідніми клітинками змикається частокіл чи брама (північ — -Z).</summary>
[System.Flags]
public enum WallLinks
{
	None = 0,
	North = 1,
	East = 2,
	South = 4,
	West = 8,
}

/// <summary>
/// Моделі з коду (low-poly деталі <see cref="LowPoly"/>) для того, що не бере файл з models.json: частокіл і брама
/// змикаються з сусідніми клітинками, а вал фортеці йде по обрису, тож одного файлу на них не буває. Будівля без
/// запису в models.json — коробка її кольору з балансу, поки моделі немає.
/// </summary>
public static class BuildingModels
{
	/// <summary>
	/// Будує модель. accent — колір будівлі з балансу (для будівлі без моделі). links — сусіди-стіни для частоколу й
	/// брами; trace — частокіл на валу фортеці по обрису (<see cref="Economy.FortPlan.TraceAt"/>) замість links.
	/// </summary>
	public static Node3D Build(string id, Color accent, WallLinks links = WallLinks.None, Vector2[]? trace = null)
	{
		var root = new Node3D();
		switch (id)
		{
			case BuildingIds.Palisade when trace is not null: Rampart(root, trace); break;
			case BuildingIds.Palisade: Palisade(root, links); break;
			case BuildingIds.Gate: Gate(root, links); break;
			default: Box(root, new Vector3(1.4f, 1.2f, 1.4f), new Vector3(0, 0.6f, 0), accent); break;
		}
		return root;
	}

	/// <summary>З якими з чотирьох сусідів клітинки змикається стіна (isWall — чи стоїть там стіна).</summary>
	public static WallLinks LinksAt(Vector2I tile, System.Func<Vector2I, bool> isWall)
	{
		var links = WallLinks.None;
		if (isWall(tile + Vector2I.Up))
			links |= WallLinks.North;
		if (isWall(tile + Vector2I.Right))
			links |= WallLinks.East;
		if (isWall(tile + Vector2I.Down))
			links |= WallLinks.South;
		if (isWall(tile + Vector2I.Left))
			links |= WallLinks.West;
		return links;
	}

	private static readonly (WallLinks Link, Vector3 Direction)[] WallDirections =
	{
		(WallLinks.North, Vector3.Forward),
		(WallLinks.East, Vector3.Right),
		(WallLinks.South, Vector3.Back),
		(WallLinks.West, Vector3.Left),
	};

	/// <summary>
	/// Частокіл: загострені колоди від центру клітинки до кожного сусіда-стіни, з поперечиною,
	/// тож сусідні клітинки змикаються в суцільну стіну (пряму, з кутом чи розгалуженням).
	/// Без сусідів — коротка стінка вздовж X.
	/// </summary>
	private static void Palisade(Node3D root, WallLinks links)
	{
		if (links == WallLinks.None)
			links = WallLinks.East | WallLinks.West;
		Stake(root, Vector3.Zero);
		foreach (var (link, direction) in WallDirections)
		{
			if (!links.HasFlag(link))
				continue;
			for (int i = 1; i <= 2; i++)
				Stake(root, direction * i * 0.4f);
			var size = direction.X != 0 ? new Vector3(1f, 0.1f, 0.08f) : new Vector3(0.08f, 0.1f, 1f);
			Box(root, size, direction * 0.5f + Vector3.Up * 1.05f, DarkWood);
		}
	}

	private static void Stake(Node3D root, Vector3 at)
	{
		Cylinder(root, 0.13f, 0.14f, 1.5f, at + Vector3.Up * 0.75f, Wood, 6);
		Cone(root, 0.13f, 0.3f, at + Vector3.Up * 1.5f, Wood, 6);
	}

	// Вал фортеці: земля з дерном; переріз — трикутник, як у горбика на кінцях, тож стики вздовж прямої не видно.
	private static readonly Color Earth = new(0.5f, 0.44f, 0.28f);
	private const float RampartWidth = 1.4f;
	private const float RampartHeight = 0.55f;
	// Колоди частоколу на гребені: низ трохи в землі, крок між ними.
	private const float LogBase = 0.4f;
	private const float LogHeight = 1.2f;
	private const float LogSpacing = 0.36f;
	private static readonly PrismMesh RampartMesh = new() { Size = new Vector3(RampartWidth, RampartHeight, 1f) };
	private static readonly CylinderMesh MoundMesh = new()
	{
		TopRadius = 0f,
		BottomRadius = RampartWidth / 2f,
		Height = RampartHeight,
		RadialSegments = 8,
		Rings = 1,
	};
	private static readonly CylinderMesh LogMesh = new() { TopRadius = 0.11f, BottomRadius = 0.12f, Height = LogHeight, RadialSegments = 6, Rings = 1 };
	private static readonly CylinderMesh LogTipMesh = new() { TopRadius = 0f, BottomRadius = 0.11f, Height = 0.25f, RadialSegments = 6, Rings = 1 };
	private static readonly BoxMesh RailMesh = new() { Size = new Vector3(0.07f, 0.09f, 1f) };

	/// <summary>
	/// Вал бастіонної фортеці (Кодак): земляний вал трикутного перерізу, по гребеню — загострені колоди з поперечиною,
	/// точно вздовж відрізків обрису в клітинці (trace — пари точок у метрах від середини), тож грані бастіонів рівні
	/// під будь-яким кутом. На кінцях відрізків — земляні горбики: на зламі (вістря, плече бастіону) вал зімкнений.
	/// Усе — одна сітка на матеріал: клітинок валу багато, а викликів малювання — по два на клітинку.
	/// </summary>
	private static void Rampart(Node3D root, Vector2[] trace)
	{
		using var earth = new SurfaceTool();
		using var wood = new SurfaceTool();
		var lift = Vector3.Up * RampartHeight / 2f;
		for (int i = 0; i + 1 < trace.Length; i += 2)
		{
			var a = new Vector3(trace[i].X, 0, trace[i].Y);
			var b = new Vector3(trace[i + 1].X, 0, trace[i + 1].Y);
			earth.AppendFrom(MoundMesh, 0, new Transform3D(Basis.Identity, a + lift));
			float length = a.DistanceTo(b);
			if (length < 0.05f)
			{
				Log(wood, a);
				continue;
			}
			earth.AppendFrom(MoundMesh, 0, new Transform3D(Basis.Identity, b + lift));
			// Вісь Z сітки — уздовж відрізка, розтягнута на його довжину.
			var along = new Basis(Vector3.Up, Mathf.Atan2(b.X - a.X, b.Z - a.Z)) * Basis.FromScale(new Vector3(1f, 1f, length));
			var middle = (a + b) / 2f;
			earth.AppendFrom(RampartMesh, 0, new Transform3D(along, middle + lift));
			wood.AppendFrom(RailMesh, 0, new Transform3D(along, middle + Vector3.Up * (LogBase + LogHeight * 0.8f)));
			int logs = Mathf.Max(1, Mathf.RoundToInt(length / LogSpacing));
			for (int k = 0; k < logs; k++)
				Log(wood, a.Lerp(b, (k + 0.5f) / logs));
		}
		var mesh = earth.Commit();
		mesh.SurfaceSetMaterial(0, Material(Earth));
		wood.Commit(mesh);
		mesh.SurfaceSetMaterial(1, Material(Wood));
		root.AddChild(new MeshInstance3D { Mesh = mesh });
	}

	private static void Log(SurfaceTool wood, Vector3 at)
	{
		wood.AppendFrom(LogMesh, 0, new Transform3D(Basis.Identity, at + Vector3.Up * (LogBase + LogHeight / 2f)));
		wood.AppendFrom(LogTipMesh, 0, new Transform3D(Basis.Identity, at + Vector3.Up * (LogBase + LogHeight + 0.125f)));
	}

	/// <summary>Брама стоїть уздовж стіни: стовпи до сусідів, прохід упоперек. Стіна з півночі й півдня — повернута.</summary>
	private static void Gate(Node3D root, WallLinks links)
	{
		bool alongZ = (links & (WallLinks.North | WallLinks.South)) != 0 && (links & (WallLinks.East | WallLinks.West)) == 0;
		var gate = new Node3D { RotationDegrees = new Vector3(0, alongZ ? 90 : 0, 0) };
		root.AddChild(gate);
		foreach (var x in new[] { -0.8f, 0.8f })
		{
			Box(gate, new Vector3(0.35f, 2.1f, 0.35f), new Vector3(x, 1.05f, 0), Wood);
			Pyramid(gate, 0.22f, 0.3f, new Vector3(x, 2.1f, 0), DarkWood);
		}
		Box(gate, new Vector3(1.9f, 0.18f, 0.25f), new Vector3(0, 1.85f, 0), DarkWood);
		Box(gate, new Vector3(1.25f, 1.6f, 0.08f), new Vector3(0, 0.8f, 0), DarkWood);
		Box(gate, new Vector3(1.25f, 0.08f, 0.1f), new Vector3(0, 0.9f, 0), Iron);
	}
}
