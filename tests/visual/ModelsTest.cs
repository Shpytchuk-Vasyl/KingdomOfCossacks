using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Visual;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Моделі з data/models/models.json і сцени воїнів scenes/units: кожен файл існує, і ніщо не перевищує
/// бюджет телефона. Нова (згенерована) модель, що не вмістилась, — помилка тут, а не гальма в грі.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ModelsTest
{
	private const int BuildingBudget = 6000;
	private const int NatureBudget = 400;
	/// <summary>Дерево з файлу: їх на карті тисячі, але дальні квадрати лісу беруть LOD (performance.md, «Дерева KayKit»).</summary>
	private const int TreeBudget = 600;

	[TestCase]
	public void EveryModelExistsAndFitsTheBudget()
	{
		var def = ModelLibrary.Def;
		var balance = Economy.EconomyBalance.Load();
		var problems = new List<string>();
		problems.AddRange(def.Buildings.Keys.Where(id => balance.Buildings.All(b => b.Id != id)).Select(id => $"{id}: такої будівлі немає в балансі"));

		var paths = def.Buildings.Values.SelectMany(levels => levels)
			.Select(ModelLibrary.ResolvePath)
			.Distinct();
		foreach (string path in paths)
		{
			int tris = Triangles(path, problems);
			if (tris > BuildingBudget)
				problems.Add($"{path}: {tris} трикутників > {BuildingBudget}");
		}

		var files = def.Buildings.Values.SelectMany(levels => levels).Select(System.IO.Path.GetFileNameWithoutExtension).ToHashSet();
		foreach (var (file, attachments) in def.Attachments)
		{
			if (!files.Contains(file))
				problems.Add($"attachments: моделі {file} немає серед будівель");
			foreach (var attachment in attachments)
			{
				if (!ResourceLoader.Exists(attachment.Scene))
					problems.Add($"attachments {file}: немає сцени {attachment.Scene}");
				if (attachment.Position.Count != 3 || attachment.Scale.Count != 3)
					problems.Add($"attachments {file}: position і scale — по три числа");
			}
		}

		// Вантаж у руках: ключ — id значка ресурсу (поки моделі немає, житель несе значок); самих файлів може ще не бути.
		problems.AddRange(def.Carry.Keys.Where(id => !ResourceLoader.Exists($"{UI.Icons.Folder}{id}.svg")).Select(id => $"carry: немає значка {id}"));

		foreach (string name in def.Rocks.Append(def.Stump))
		{
			string path = ModelLibrary.ResolvePath(name);
			int tris = Triangles(path, problems);
			if (tris > NatureBudget)
				problems.Add($"{path}: {tris} трикутників > {NatureBudget} (дерев і каменів на карті сотні)");
		}

		var kinds = System.Enum.GetNames<TreeKind>().Select(k => k.ToLowerInvariant()).ToHashSet();
		foreach (var (kind, tree) in def.Trees)
		{
			if (!kinds.Contains(kind))
				problems.Add($"trees: породи {kind} немає (є {string.Join(", ", kinds)})");
			if (tree.Height <= 0f || tree.Width <= 0f)
				problems.Add($"trees {kind}: height і width мають бути більші за 0");
			int tris = Triangles(tree.Model, problems);
			if (tris > TreeBudget)
				problems.Add($"{tree.Model}: {tris} трикутників > {TreeBudget} (дерев на карті тисячі)");
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>
	/// Дерево з файлу (trees у models.json) — та сама форма з висотою height, кольорами у вершинах (листя — альфа 1,
	/// його гойдає вітер і фарбує відтінок екземпляра) і з LOD для дальніх квадратів лісу.
	/// </summary>
	[TestCase]
	public void TreesFromFilesKeepLeafColorsAndLods()
	{
		foreach (var kind in System.Enum.GetValues<TreeKind>())
		{
			if (!ModelLibrary.Def.Trees.TryGetValue(kind.ToString().ToLowerInvariant(), out var def))
				continue;
			var mesh = Nature.Tree(kind);
			AssertThat(mesh.GetFaces().Length / 3).OverrideFailureMessage($"{kind}: не з файлу {def.Model}")
				.IsEqual(ModelLibrary.Mesh(def.Model)!.GetFaces().Length / 3);
			AssertThat(mesh.GetAabb().End.Y).OverrideFailureMessage($"{kind}: висота").IsEqualApprox(def.Height, 0.01f);
			var colors = mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Color].AsColorArray();
			AssertThat(colors.Any(c => c.A > 0.5f) && colors.Any(c => c.A < 0.5f)).OverrideFailureMessage($"{kind}: немає листя чи кори").IsTrue();
			var surface = RenderingServer.MeshGetSurface(mesh.GetRid(), 0);
			AssertThat(surface.ContainsKey("lods") && surface["lods"].AsGodotArray().Count > 0).OverrideFailureMessage($"{kind}: без LOD").IsTrue();
		}
	}

	/// <summary>
	/// Кожен тип воїна з балансу й мішень — сцена scenes/units/&lt;тип&gt;.tscn з UnitView, кільцем і здоров'ям.
	/// У кожного AnimationTree перехід state має still і moving, а кліпи вузлів є в моделі;
	/// воїни на суші ще й падають (die) і б'ють (action).
	/// </summary>
	[TestCase]
	public void EveryUnitTypeHasAnAnimatedScene()
	{
		var balance = Economy.EconomyBalance.Load();
		var problems = new List<string>();
		var types = balance.Military.Units.Select(u => (u.Key, (UnitStats?)u.Value.ToStats(u.Key))).Append(("target", null));
		foreach (var (typeId, stats) in types)
		{
			string path = UnitView.ScenePath(typeId);
			if (!ResourceLoader.Exists(path))
			{
				problems.Add($"{typeId}: немає сцени {path}");
				continue;
			}
			var node = GD.Load<PackedScene>(path).Instantiate();
			if (node is not UnitView view)
			{
				problems.Add($"{path}: корінь не UnitView");
				node.Free();
				continue;
			}
			if (view.GetNodeOrNull<MeshInstance3D>("%Ring") is null || view.GetNodeOrNull<UI.UnitBar>("%Bar") is null)
				problems.Add($"{path}: немає %Ring або %Bar");

			var trees = view.FindChildren("*", nameof(AnimationTree), recursive: true, owned: false).OfType<AnimationTree>().ToList();
			foreach (var tree in trees)
				problems.AddRange(TreeProblems(tree).Select(p => $"{path} {view.GetPathTo(tree)}: {p}"));
			if (stats is { Domain: UnitDomain.Land })
			{
				var states = view.States.ToList();
				foreach (string state in new[] { UnitView.Still, UnitView.Moving, UnitView.Dying }.Except(states))
					problems.Add($"{path}: немає стану {state}");
				if (!view.HasAction)
					problems.Add($"{path}: немає дії (action)");
			}
			view.Free();
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>
	/// Речі воїнів (PropsTree: пози мушкета й пальника по станах, кобза на спині чи в руках, віддача й дим гармати)
	/// йдуть разом з моделлю: ті самі стани, дія тієї ж довжини (UnitView дає обом деревам одну швидкість),
	/// і кожна доріжка бібліотеки знаходить свій вузол у сцені (перейменували вузол — тест упаде, а не зброя зникне мовчки).
	/// </summary>
	[TestCase]
	public void UnitPropsFollowTheModel()
	{
		var balance = Economy.EconomyBalance.Load();
		var problems = new List<string>();
		int withProps = 0;
		foreach (string typeId in balance.Military.Units.Keys)
		{
			string path = UnitView.ScenePath(typeId);
			if (!ResourceLoader.Exists(path))
				continue;
			var view = GD.Load<PackedScene>(path).Instantiate<Node3D>();
			if (view.GetNodeOrNull<AnimationTree>("PropsTree") is { } props)
			{
				withProps++;
				var model = view.GetNode<AnimationTree>("Model/AnimationTree");
				var propsGraph = (AnimationNodeBlendTree)props.TreeRoot;
				var modelGraph = (AnimationNodeBlendTree)model.TreeRoot;
				if (!Inputs(propsGraph).SequenceEqual(Inputs(modelGraph)))
					problems.Add($"{path}: стани PropsTree ({string.Join(", ", Inputs(propsGraph))}) ≠ стани моделі ({string.Join(", ", Inputs(modelGraph))})");
				var player = props.GetNode<AnimationPlayer>(props.AnimPlayer);
				if (modelGraph.HasNode("attack") != propsGraph.HasNode("attack"))
					problems.Add($"{path}: дія є лише в одному з дерев");
				else if (modelGraph.HasNode("attack"))
				{
					float modelLength = ClipLength(model, modelGraph), propsLength = ClipLength(props, propsGraph);
					if (Mathf.Abs(modelLength - propsLength) > 0.01f)
						problems.Add($"{path}: дія PropsTree {propsLength:0.00} с ≠ кліп моделі {modelLength:0.00} с — перезапусти tools/art/unit_props.gd");
				}
				foreach (string name in player.GetAnimationList())
				{
					var animation = player.GetAnimation(name);
					for (int i = 0; i < animation.GetTrackCount(); i++)
					{
						string node = animation.TrackGetPath(i).ToString().Split(':')[0];
						if (view.GetNodeOrNull(node) is null)
							problems.Add($"{path}: {name} — немає вузла {node}");
					}
				}
			}
			view.Free();
		}
		AssertThat(withProps).IsGreater(0);
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	private static IEnumerable<string> Inputs(AnimationNodeBlendTree graph)
	{
		var state = (AnimationNodeTransition)graph.GetNode("state");
		return Enumerable.Range(0, state.InputCount).Select(i => state.GetInputName(i));
	}

	private static float ClipLength(AnimationTree tree, AnimationNodeBlendTree graph)
	{
		var player = tree.GetNode<AnimationPlayer>(tree.AnimPlayer);
		var clip = ((AnimationNodeAnimation)graph.GetNode("attack")).Animation;
		return player.HasAnimation(clip) ? (float)player.GetAnimation(clip).Length : -1f;
	}

	private static IEnumerable<string> TreeProblems(AnimationTree tree)
	{
		if (tree.TreeRoot is not AnimationNodeBlendTree graph)
		{
			yield return "корінь не AnimationNodeBlendTree";
			yield break;
		}
		if (!graph.HasNode("state") || graph.GetNode("state") is not AnimationNodeTransition state)
		{
			yield return "немає переходу state";
			yield break;
		}
		var inputs = Enumerable.Range(0, state.InputCount).Select(i => state.GetInputName(i)).ToList();
		foreach (string needed in new[] { UnitView.Still, UnitView.Moving }.Except(inputs))
			yield return $"state без входу {needed}";

		var player = tree.GetNodeOrNull<AnimationPlayer>(tree.AnimPlayer);
		if (player is null)
		{
			yield return $"немає AnimationPlayer {tree.AnimPlayer}";
			yield break;
		}
		// Вузли графа — властивості nodes/<назва>/node.
		var clips = graph.GetPropertyList()
			.Select(p => p["name"].AsString())
			.Where(n => n.StartsWith("nodes/", System.StringComparison.Ordinal) && n.EndsWith("/node", System.StringComparison.Ordinal))
			.Select(n => graph.Get(n).As<AnimationNode>())
			.OfType<AnimationNodeAnimation>()
			.Select(a => a.Animation.ToString());
		foreach (string clip in clips.Where(c => !player.HasAnimation(c)))
			yield return $"у моделі немає кліпу {clip}";
	}

	private static int Triangles(string path, List<string> problems)
	{
		if (!ResourceLoader.Exists(path))
		{
			problems.Add($"{path}: файлу немає");
			return 0;
		}
		var root = GD.Load<PackedScene>(path).Instantiate();
		int tris = root.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false)
			.Append(root)
			.OfType<MeshInstance3D>()
			.Where(m => m.Mesh is not null)
			.Sum(m => m.Mesh.GetFaces().Length / 3);
		root.Free();
		return tris;
	}

	/// <summary>Найбільша сторона текстури моделі в грі (process/size_limit у .import): будівлі й люди 512, вантаж жителів 256.</summary>
	private const int TextureLimit = 512;
	private const int CarryTextureLimit = 256;

	/// <summary>
	/// Текстури згенерованих моделей обмежені за розміром: між 1024 і 512 (вантаж — 256) на око різниці
	/// немає, а APK легший на ~75 МБ. Нова модель з Tripo приносить текстуру 1024–2048 без обмеження — тут вона й спіймається.
	/// Чайка — виняток: її видно зблизька в поході. Карти шорсткості (_rm) у збірку не йдуть.
	/// </summary>
	[TestCase]
	public void ModelTexturesAreSizeLimited()
	{
		const string folder = "res://assets/models/generated";
		var problems = new List<string>();
		foreach (string file in DirAccess.GetFilesAt(folder).Where(f => f.EndsWith(".import", System.StringComparison.Ordinal)))
		{
			string name = file[..^".import".Length];
			if (name.EndsWith(".glb", System.StringComparison.Ordinal) || name.Contains("_rm.", System.StringComparison.Ordinal)
				|| name.StartsWith("chaika_", System.StringComparison.Ordinal))
				continue;
			var limit = System.Text.RegularExpressions.Regex.Match(FileAccess.GetFileAsString($"{folder}/{file}"), @"process/size_limit=(\d+)");
			int max = name.StartsWith("carry_", System.StringComparison.Ordinal) ? CarryTextureLimit : TextureLimit;
			int value = limit.Success ? int.Parse(limit.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
			if (value == 0 || value > max)
				problems.Add($"{name}: size_limit {value} — постав {max} (Import → Process → Size Limit)");
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>
	/// Палітри KayKit, які бере гра, — 256 px, а не 1024 з набору: без втрат текстура йде у відеопам'ять нестиснутою
	/// (1024 px — 4 МБ), а плавні градієнти при зменшенні не міняються. Перевставлений набір повернув би 1024.
	/// </summary>
	[TestCase]
	public void KayKitPalettesAreSizeLimited()
	{
		string[] palettes =
		[
			"res://assets/models/kaykit_medieval_hexagon/decoration/nature/hexagons_medieval.png.import",
			"res://assets/models/kaykit_forest/forest_texture.png.import",
		];
		foreach (string palette in palettes)
			AssertThat(FileAccess.GetFileAsString(palette)).Contains("process/size_limit=256");
	}

	/// <summary>
	/// Матеріали всіх моделей гри ділять кілька шейдерів: кожен окремий ключ шейдера рушій тримає з усіма варіантами
	/// (на телефоні ~5 МБ, performance.md, «Пам'ять»). Нова модель з іншим ключем (двостороння, без фільтра, прозора…) —
	/// помилка тут: або привести її матеріал до наявного ключа (як barracks_2, double_sided_post_import.gd), або свідомо
	/// додати ключ у перелік.
	/// </summary>
	[TestCase]
	public void ModelMaterialsShareFewShaders()
	{
		string[] allowed =
		[
			// Моделі з текстурою: люди, воїни, KayKit, Tripo без PBR (model_post_import.gd — анізотропний фільтр).
			"filter=LinearWithMipmapsAnisotropic",
			// Будівлі Tripo з картою нормалей (pbr_post_import.gd), двосторонні — і barracks_2, kharakternyk
			// (double_sided_post_import.gd).
			"NormalMapping filter=LinearWithMipmapsAnisotropic cull=Disabled roughness_ch=Green",
			// Без освітлення шейдер у рази менший; ці два ділять кільця, кулі, спалахи, дим гармат, привид будівлі.
			"shading=Unshaded",
			"transparency=Alpha shading=Unshaded",
		];
		var found = new SortedDictionary<string, string>(System.StringComparer.Ordinal);
		var paths = ModelLibrary.ScenePaths().Concat(UnitView.ScenePaths()).Distinct();
		foreach (string path in paths)
		{
			var root = GD.Load<PackedScene>(path).Instantiate();
			foreach (var instance in root.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).OfType<MeshInstance3D>())
			{
				for (int s = 0; instance.Mesh is not null && s < instance.Mesh.GetSurfaceCount(); s++)
				{
					if (instance.GetActiveMaterial(s) is BaseMaterial3D material)
						found.TryAdd(Debug.PerfMonitor.MaterialKey(material), path);
				}
			}
			root.Free();
		}
		var extra = found.Where(kv => !allowed.Contains(kv.Key)).Select(kv => $"{kv.Key}  ({kv.Value})");
		AssertThat(string.Join("\n", extra)).IsEmpty();
	}
}
