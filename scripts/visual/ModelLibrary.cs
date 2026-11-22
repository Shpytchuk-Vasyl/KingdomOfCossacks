using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>Опис моделей з data/models/models.json.</summary>
public sealed class ModelsDef : DataFile
{
	public const string DefaultPath = "res://data/models/models.json";

	public string KaykitRoot { get; init; } = "";
	public float Scale { get; init; } = 2f;
	public float Footprint { get; init; } = 1.9f;
	public Dictionary<string, List<string>> Buildings { get; init; } = new();
	/// <summary>Множник розміру окремої будівлі за рівнями (бракує рівня — як останній), поверх Scale і Footprint.</summary>
	public Dictionary<string, List<float>> BuildingScale { get; init; } = new();
	/// <summary>
	/// Поворот моделі (градуси навколо Y, + — проти годинникової згори), щоб її перед дивився в +Z: для берегових будівель — бік до води.
	/// Ключ — назва файлу моделі (лише цей рівень) або id будівлі (усі рівні); файл важить більше.
	/// </summary>
	public Dictionary<string, float> FrontYaw { get; init; } = new();
	/// <summary>Сцени, що додаються до моделі за назвою її файлу без розширення (вода в криниці).</summary>
	public Dictionary<string, List<AttachmentDef>> Attachments { get; init; } = new();
	/// <summary>Місця біля будівлі (двері, робочі місця) за назвою файлу моделі (один рівень) або id будівлі (усі рівні).</summary>
	public Dictionary<string, SpotsDef> Spots { get; init; } = new();
	/// <summary>У які будівлі заходять крізь двері (id будівлі або назва файлу моделі): склади, хати, корчма…</summary>
	public List<string> Enter { get; init; } = new();
	public string Stump { get; init; } = "";
	public List<string> Rocks { get; init; } = new();
	/// <summary>
	/// Дерева за породою (oak, birch, pine, spruce — <see cref="TreeKind"/>): форма з файлу, кольори — палітра породи
	/// (<see cref="Nature.Tree"/>). Немає запису — дерево збирається кодом.
	/// </summary>
	public Dictionary<string, TreeDef> Trees { get; init; } = new();
	public float CharacterHeight { get; init; } = 1.75f;
	public Dictionary<string, string> Characters { get; init; } = new();
	/// <summary>Вантаж у руках жителя за id ресурсу (wood, water…): файл моделі; файлу ще немає — значок над головою.</summary>
	public Dictionary<string, string> Carry { get; init; } = new();
	/// <summary>Розмір вантажу в руках по найбільшому боку, м.</summary>
	public float CarrySize { get; init; } = 0.3f;
}

/// <summary>
/// Дерево з файлу: height — висота в метрах до масштабу рослин карти (дерево коду — 2,7–3,3),
/// width — множник ширини крони (вужча ялина з набору стає пухкішою, як у лісі).
/// </summary>
public sealed class TreeDef
{
	public string Model { get; init; } = "";
	public float Height { get; init; } = 3f;
	public float Width { get; init; } = 1f;
}

/// <summary>
/// Сцена, вкладена в модель будівлі: позиція й масштаб — в одиницях самої моделі
/// (Tripo: найбільший бік = 1, низ на 0), тож вона йде за моделлю за будь-якого масштабу й повороту.
/// </summary>
public sealed class AttachmentDef
{
	public string Scene { get; init; } = "";
	public List<float> Position { get; init; } = new() { 0, 0, 0 };
	public List<float> Scale { get; init; } = new() { 1, 1, 1 };
}

/// <summary>Двері й робочі місця будівлі (spots у models.json).</summary>
public sealed class SpotsDef
{
	/// <summary>Двері: сюди несуть товари й матеріали, сюди заходять мешканці. Немає — посередині переду (+Z).</summary>
	public SpotDef? Door { get; init; }
	/// <summary>Робочі місця: n-й працівник стає на n-те (по колу). Немає — працюють біля дверей.</summary>
	public List<SpotDef> Work { get; init; } = new();
}

/// <summary>
/// Місце біля будівлі: позиція [x, z] або [x, y, z] — в одиницях моделі (Tripo: найбільший бік = 1) від середини
/// її основи на землі (y — над землею: поміст), у рамці файлу моделі (до front_yaw); facing — куди обличчям
/// (градуси навколо Y; 0 — у +Z моделі, 90 — у +X), clip — кліп жителя на місці. Без позиції — біля дверей.
/// </summary>
public sealed class SpotDef
{
	public List<float>? Position { get; init; }
	public float Facing { get; init; }
	public string Clip { get; init; } = "idle";
}

/// <summary>Що крутиться в моделі (крила вітряка, колесо млина, пилка) і навколо якої осі.</summary>
public sealed record Spinner(Node3D Node, Vector3 Axis);

/// <summary>
/// Моделі з файлів (KayKit, згенеровані) замість зібраних кодом. Будівлю розміщено як у BuildingModels:
/// центр клітинки, низ на землі, вміщається в клітинку. Сітки для MultiMesh (ліс, камені) — злиті в одну.
/// </summary>
public static class ModelLibrary
{
	private static ModelsDef? _def;
	private static readonly Dictionary<string, PackedScene?> Scenes = new();
	private static readonly Dictionary<string, ArrayMesh> Meshes = new();
	private static readonly Dictionary<string, bool> CarryFiles = new();

	public static ModelsDef Def => _def ??= DataJson.Parse<ModelsDef>(DataJson.ReadText(ModelsDef.DefaultPath), "моделі");

	/// <summary>
	/// Усі файли моделей з models.json, що є в збірці: будівлі, вкладені сцени, скелі, пеньки, дерева, жителі й
	/// вантажі. Екран завантаження вантажить їх наперед у фонових потоках, тож перша поява будівлі чи жителя не читає
	/// модель з диска посеред кроку побудови.
	/// </summary>
	public static IEnumerable<string> ScenePaths() =>
		Def.Buildings.Values.SelectMany(levels => levels).Select(ResolvePath)
			.Concat(Def.Attachments.Values.SelectMany(list => list).Select(attachment => attachment.Scene))
			.Concat(Def.Rocks.Append(Def.Stump).Concat(Def.Trees.Values.Select(tree => tree.Model))
				.Where(name => name.Length > 0)
				.Select(ResolvePath))
			.Concat(Def.Characters.Values)
			.Concat(Def.Carry.Values)
			.Distinct()
			.Where(path => ResourceLoader.Exists(path));

	/// <summary>Шлях до файлу за назвою з models.json: повний шлях "res://…" або шлях від kaykit_root без розширення.</summary>
	public static string ResolvePath(string name) =>
		name.StartsWith("res://", System.StringComparison.Ordinal) ? name : $"{Def.KaykitRoot}/{name}.gltf";

	/// <summary>
	/// Модель будівлі цього рівня з файлу; null — моделі немає, збирати кодом. Модель однакова для всіх сторін: чия
	/// будівля — показує прапор.
	/// </summary>
	public static Node3D? Building(string id, int level, out Spinner? spinner)
	{
		spinner = null;
		if (!Def.Buildings.TryGetValue(id, out var levels) || levels.Count == 0)
			return null;
		string name = levels[Mathf.Clamp(level, 1, levels.Count) - 1];
		var model = Instantiate(ResolvePath(name));
		if (model is null)
			return null;
		spinner = FindSpinner(model);
		string file = System.IO.Path.GetFileNameWithoutExtension(name);
		var fitted = Fit(model, BuildingScale(id, level), FrontYaw(id, file));
		Attach(model, file);
		AddSpots(fitted, Def.Spots.GetValueOrDefault(file) ?? Def.Spots.GetValueOrDefault(id));
		if (Def.Enter.Contains(id) || Def.Enter.Contains(file))
			fitted.SetMeta(EnterMeta, true);
		return fitted;
	}

	/// <summary>Мітка (meta) моделі будівлі, в яку заходять крізь двері.</summary>
	public const string EnterMeta = "enter";

	/// <summary>Назва вузла дверей і префікс робочих місць (Marker3D у моделі будівлі; meta "clip" — кліп).</summary>
	public const string DoorMarker = "Door";
	public const string WorkMarker = "Work";

	// Двері за замовчуванням — на стільки метрів перед моделлю.
	private const float DoorGap = 0.15f;

	/// <summary>Вузол у моделі будівлі, в рамці якого стоять місця: середина основи на землі, одиниці й поворот файлу моделі.</summary>
	public const string SpotsFrame = "Spots";

	/// <summary>
	/// Двері й робочі місця — вузли Marker3D у моделі (тож ідуть за масштабом, front_yaw і поворотом будівлі).
	/// Задані в spots — у рамці SpotsFrame; дверей немає — посередині переду (+Z) на DoorGap від моделі.
	/// </summary>
	private static void AddSpots(Node3D holder, SpotsDef? spots)
	{
		var size = (Vector3)holder.GetMeta("size");
		var front = holder.GetNode<Node3D>("Front");
		var model = new Node3D { Name = SpotsFrame, Scale = front.GetChild<Node3D>(0).Scale };
		front.AddChild(model);
		var door = spots?.Door is { Position: not null } doorDef
			? Marker(model, DoorMarker, doorDef)
			: AddDefaultDoor(holder, size);
		if (spots is null)
			return;
		int atDoor = 0;
		for (int i = 0; i < spots.Work.Count; i++)
		{
			var spot = spots.Work[i];
			var marker = spot.Position is null
				? Marker(door.GetParent<Node3D>(), WorkMarker + (i + 1), spot, AlongDoor(door, atDoor++))
				: Marker(model, WorkMarker + (i + 1), spot);
			marker.SetMeta("clip", spot.Clip);
		}
	}

	// Робочі місця без позиції — уздовж дверей через стільки метрів: посередині, праворуч, ліворуч, далі праворуч…
	private const float DoorSpacing = 0.4f;

	private static Transform3D AlongDoor(Node3D door, int nth)
	{
		int step = (nth + 1) / 2 * (nth % 2 == 1 ? 1 : -1);
		var transform = door.Transform;
		// Маркер дверей може бути в масштабованій рамці моделі — зсув у метрах ділимо на її масштаб.
		float scale = door.GetParent<Node3D>().Scale.X;
		transform.Origin += transform.Basis.X.Normalized() * step * DoorSpacing / Mathf.Max(scale, 0.01f);
		return transform;
	}

	/// <summary>Двері посередині переду (+Z) моделі, обличчям до неї.</summary>
	public static Marker3D AddDefaultDoor(Node3D holder, Vector3 size)
	{
		var door = new Marker3D
		{
			Name = DoorMarker,
			Position = new Vector3(0, 0, size.Z / 2f + DoorGap),
			Rotation = new Vector3(0, Mathf.Pi, 0),
		};
		holder.AddChild(door);
		return door;
	}

	private static Marker3D Marker(Node3D parent, string name, SpotDef spot, Transform3D? at = null)
	{
		var marker = new Marker3D { Name = name };
		if (at is { } transform)
			marker.Transform = transform;
		else
		{
			var p = spot.Position!;
			marker.Position = new Vector3(p[0], p.Count > 2 ? p[1] : 0, p.Count > 2 ? p[2] : p[1]);
			marker.Rotation = new Vector3(0, Mathf.DegToRad(spot.Facing), 0);
		}
		parent.AddChild(marker);
		return marker;
	}

	/// <summary>Додати до моделі сцени з attachments (після Fit, щоб не міняли її розмірів).</summary>
	private static void Attach(Node3D model, string file)
	{
		if (!Def.Attachments.TryGetValue(file, out var attachments))
			return;
		foreach (var attachment in attachments)
		{
			if (Instantiate(attachment.Scene) is not { } node)
				continue;
			node.Position = new Vector3(attachment.Position[0], attachment.Position[1], attachment.Position[2]);
			node.Scale = new Vector3(attachment.Scale[0], attachment.Scale[1], attachment.Scale[2]);
			model.AddChild(node);
		}
	}

	/// <summary>Поворот моделі з front_yaw (градуси): за назвою файлу (один рівень), інакше за id будівлі (усі рівні).</summary>
	public static float FrontYaw(string id, string file) =>
		Def.FrontYaw.TryGetValue(file, out float yaw) ? yaw : Def.FrontYaw.GetValueOrDefault(id);

	/// <summary>Множник розміру будівлі цього рівня з building_scale; 1 — немає запису.</summary>
	public static float BuildingScale(string id, int level) =>
		Def.BuildingScale.TryGetValue(id, out var levels) && levels.Count > 0 ? levels[Mathf.Clamp(level, 1, levels.Count) - 1] : 1f;

	/// <summary>Житель з файлу за ключем models.json (townie, townette); null — збирати кодом. Воїни — сцени scenes/units (UnitView).</summary>
	public static Actor? Character(string key) =>
		Def.Characters.TryGetValue(key, out string? path) && Instantiate(path) is { } model ? new Actor(Scaled(model, Def.CharacterHeight)) : null;

	/// <summary>
	/// Вантаж у руках (carry у models.json) розміром CarrySize по найбільшому боку, центр — у точці тримання;
	/// null — запису чи файлу ще немає (тоді житель несе значок ресурсу).
	/// </summary>
	public static Node3D? CarryModel(string id)
	{
		if (!Def.Carry.TryGetValue(id, out string? path))
			return null;
		if (!CarryFiles.TryGetValue(path, out bool exists))
			CarryFiles[path] = exists = ResourceLoader.Exists(path);
		if (!exists || Instantiate(path) is not { } model)
			return null;
		var bounds = Bounds(model);
		float longest = Mathf.Max(bounds.Size.X, Mathf.Max(bounds.Size.Y, bounds.Size.Z));
		float scale = Def.CarrySize / Mathf.Max(longest, 0.01f);
		model.Scale = new Vector3(scale, scale, scale);
		model.Position = -bounds.GetCenter() * scale;
		var holder = new Node3D { Name = "Load" };
		holder.AddChild(model);
		return holder;
	}

	/// <summary>Усі сітки сцени, злиті в одну з урахуванням вкладених перетворень (для MultiMesh).</summary>
	public static ArrayMesh? Mesh(string name)
	{
		string path = ResolvePath(name);
		if (Meshes.TryGetValue(path, out var cached))
			return cached;
		var root = Instantiate(path);
		if (root is null)
			return null;

		var merged = new ArrayMesh();
		foreach (var (instance, transform) in MeshInstances(root, Transform3D.Identity))
		{
			for (int s = 0; s < instance.Mesh.GetSurfaceCount(); s++)
			{
				var tool = new SurfaceTool();
				tool.AppendFrom(instance.Mesh, s, transform);
				tool.Commit(merged);
				merged.SurfaceSetMaterial(merged.GetSurfaceCount() - 1,
					instance.GetSurfaceOverrideMaterial(s) ?? instance.Mesh.SurfaceGetMaterial(s));
			}
		}
		root.Free();
		Meshes[path] = merged;
		return merged;
	}

	/// <summary>Розміри сцени (для масштабу, висоти значка над будівлею й риштування).</summary>
	public static Aabb Bounds(Node3D root)
	{
		Aabb? total = null;
		foreach (var (instance, transform) in MeshInstances(root, Transform3D.Identity))
		{
			var box = transform * instance.Mesh.GetAabb();
			total = total is { } t ? t.Merge(box) : box;
		}
		return total ?? new Aabb(Vector3.Zero, Vector3.One);
	}

	private static Node3D? Instantiate(string path)
	{
		if (!Scenes.TryGetValue(path, out var scene))
		{
			scene = ResourceLoader.Exists(path) ? GD.Load<PackedScene>(path) : null;
			if (scene is null)
				GD.PushWarning($"Модель не знайдено: {path}");
			Scenes[path] = scene;
		}
		return scene?.Instantiate<Node3D>();
	}

	/// <summary>
	/// Однаковий масштаб для всіх, але завелике — зменшити, щоб уміститися в клітинку; низ — на землі.
	/// extra — множник окремої будівлі (building_scale): менша комора, більша ратуша;
	/// yaw — поворот моделі навколо Y (front_yaw), щоб її перед дивився в +Z.
	/// </summary>
	private static Node3D Fit(Node3D model, float extra = 1f, float yaw = 0f)
	{
		var bounds = Bounds(model);
		float widest = Mathf.Max(bounds.Size.X, bounds.Size.Z);
		float scale = Mathf.Min(Def.Scale, Def.Footprint / Mathf.Max(widest, 0.01f)) * extra;
		var holder = new Node3D { Name = "Model" };
		model.Scale = new Vector3(scale, scale, scale);
		var center = bounds.GetCenter();
		model.Position = new Vector3(-center.X * scale, -bounds.Position.Y * scale, -center.Z * scale);
		var turn = new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(yaw)), Vector3.Zero);
		var turned = new Node3D { Name = "Front", Transform = turn };
		turned.AddChild(model);
		holder.AddChild(turned);
		holder.SetMeta("height", bounds.Size.Y * scale);
		holder.SetMeta("size", (turn * new Aabb(Vector3.Zero, bounds.Size * scale)).Size);
		return holder;
	}

	/// <summary>Модель розміром 1 (Tripo нормалізує найбільший бік) збільшити в scale разів, низ — на землі.</summary>
	private static Node3D Scaled(Node3D model, float scale)
	{
		var bounds = Bounds(model);
		model.Scale = new Vector3(scale, scale, scale);
		model.Position = Vector3.Down * bounds.Position.Y * scale;
		return model;
	}

	private static Spinner? FindSpinner(Node3D model)
	{
		foreach (var node in model.FindChildren("*", "Node3D", recursive: true, owned: false).OfType<Node3D>())
		{
			string name = node.Name.ToString();
			if (name.Contains("_fan", System.StringComparison.Ordinal) || name.Contains("_saw", System.StringComparison.Ordinal))
				return new Spinner(node, Vector3.Back);
			if (name.Contains("_wheel", System.StringComparison.Ordinal))
				return new Spinner(node, Vector3.Right);
		}
		return null;
	}

	private static IEnumerable<(MeshInstance3D Instance, Transform3D Transform)> MeshInstances(Node node, Transform3D parent)
	{
		var transform = node is Node3D spatial ? parent * spatial.Transform : parent;
		if (node is MeshInstance3D { Mesh: not null } instance)
			yield return (instance, transform);
		foreach (var child in node.GetChildren())
		{
			foreach (var item in MeshInstances(child, transform))
				yield return item;
		}
	}
}
