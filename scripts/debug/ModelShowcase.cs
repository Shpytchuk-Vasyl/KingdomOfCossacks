using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Вітрина: усі будівлі всіх рівнів, королівський табір (з частоколом і брамами), усе військо, жителі,
/// природа (дерева, трава, квіти, ставок) й анімації людей з файлів — як їх показує гра (модель з файлу за models.json або
/// зібрана кодом), без економіки й бою. Щоб порівнювати й вибирати невдалі.
/// Підпис: назва рівня, звідки модель і кількість трикутників; під моделлю — клітинка карти 2 × 2 м.
/// Керування: WASD — рух, коліщатко — наближення, Q / E — поворот, 1–8 — до розділу, «Місця» — двері й робочі місця
/// жителів (spots у models.json; --spots, --spots-grid — із сіткою в одиницях моделі). Запуск з меню (debug) або
/// godot res://scenes/model_showcase.tscn [-- --section=3 --distance=12 --yaw=90 --pitch=89 --target=15,-12 --buildings=quarry,mill --snap=файл.png]
/// </summary>
public partial class ModelShowcase : Node3D, UI.IBackHandler
{
	private const float Tile = 2f;
	private const float Cell = 3.4f;
	private const float BlockGap = 1.6f;
	private const float RowStep = 5.5f;
	private const int BlocksPerRow = 3;
	private const float TurnSpeed = 90f;
	private const float SectionDistance = 34f;

	private const float PondRadius = 5f;

	/// <summary>Прогрес будівництва для ряду «Будівництво».</summary>
	private static readonly float[] ConstructionStages = { 0.05f, 0.3f, 0.6f, 0.9f };

	private static readonly string[] SectionNames = { "Будівлі", "Табір", "Військо", "Жителі", "Речі", "Природа", "Анімації", "Робота" };

	/// <summary>Розмір, до якого збільшено дрібні речі в розділі «Речі»: у грі вони по кілька десятків сантиметрів.</summary>
	private const float ItemSize = 1.6f;

	/// <summary>Зброя, кобза й гармата для розділу «Речі» (вантаж жителів — з models.json, carry).</summary>
	private static readonly string[] PropModels =
	{
		"weapon_musket", "weapon_pistol", "weapon_sabre", "weapon_lance", "weapon_linstock", "instrument_kobza", "cannon_field",
	};
	private static readonly Color TileColor = new(0.38f, 0.53f, 0.26f);

	private const float MarchRadius = 1.3f;
	private const float MarchTurnSpeed = 0.7f;

	// Смерть у розділі «Анімації» повторюється, щойно тіло мало б зникнути.
	private const float DieReplaySeconds = 4f;

	/// <summary>
	/// Поза вітрини, що повторюється: смерть — щоразу на свіжому вигляді (як у грі: кліпи смерті, вершник зіскакує з коня),
	/// дія — раз на перезарядку.
	/// </summary>
	private sealed record Replay(Node3D Holder, string TypeId, float Period, bool Attack)
	{
		public UnitView? View { get; set; }
		public float Left { get; set; }
	}

	private readonly List<Spinner> _spinners = new();
	private readonly List<Node3D> _marchers = new();
	private readonly List<Replay> _replays = new();
	private float _marchTime;
	private readonly List<float> _sections = new();
	private Camera.StrategyCamera _camera = null!;
	// Місця біля будівель (двері, робочі): кнопка «Місця» або --spots; --spots-grid — ще й сітка в одиницях моделі.
	private readonly Node3D _spots = new() { Name = "Spots" };
	private float _z;
	private float _width;

	public override void _Ready()
	{
		_spots.Visible = CommandLine.Has("--spots") || CommandLine.Has("--spots-grid");
		AddChild(_spots);
		SceneEnvironment.AddTo(this);
		var sun = SceneEnvironment.Sun();
		sun.RotationDegrees = new Vector3(-55, 30, 0);
		AddChild(sun);

		var balance = EconomyBalance.Load();
		var royalTypes = balance.Royal.Recruit.Keys.ToHashSet();

		Section("Будівлі");
		var house = balance.Get("settlement");
		var mill = balance.Get("windmill");
		Row(ConstructionStages.Select(p => (Cell, (System.Func<Node3D>)(() => UnderConstruction(house, p, false)), $"Будівництво {p:P0}"))
			.Append((Cell, () => UnderConstruction(mill, 0.5f, false), "Будівництво 50 %"))
			.Append((Cell, () => UnderConstruction(house, 0.5f, true), "Покращення 50 %")));
		// --buildings=quarry,windmill — лише ці будівлі (щоб зблизька зняти кілька моделей).
		var only = CommandLine.Value("--buildings")?.Split(',').ToHashSet();
		Blocks(balance.Buildings.Where(b => only is null ? !b.RoyalOnly : only.Contains(b.Id)));

		Section("Коронний табір");
		_z -= Tile * 2f;
		Row(new (float, System.Func<Node3D>, string)[] { (Cell, WallSample, "Частокіл і брами: стіни змикаються з сусідами") });
		_z -= Tile * 2f;
		Blocks(balance.Royal.Camp.Distinct().Select(balance.Get));

		Section("Військо");
		var units = balance.Military.Units.OrderBy(u => royalTypes.Contains(u.Key)).ToList();
		Row(units.Select(u => (Cell * 1.2f, (System.Func<Node3D>)(() => UnitModel(u.Key, u.Value, royalTypes.Contains(u.Key) ? Team.Royals : Team.Cossacks)),
			$"{u.Value.Name}\n{u.Key}")));
		Row(units.Select(u => (Cell * 1.2f, (System.Func<Node3D>)(() => Marching(UnitModel(u.Key, u.Value, royalTypes.Contains(u.Key) ? Team.Royals : Team.Cossacks))),
			$"{u.Value.Name}\nу русі")));

		Section("Жителі");
		Row(new (float, System.Func<Node3D>, string)[]
		{
			(Cell, () => Still(new Townie()), "Житель"),
			(Cell, () => Still(new Townette()), "Жителька"),
			(Cell, () => Marching(Still(new Townie())), "Житель\nу русі"),
			(Cell, () => Marching(Still(new Townette())), "Жителька\nу русі"),
		});

		// Дрібні речі збільшено до ItemSize, щоб текстуру було видно на око (порівнювати обмеження розміру текстур).
		Section("Речі");
		Row(ModelLibrary.Def.Carry.Select(c => (Cell, (System.Func<Node3D>)(() => Item(c.Value)), $"Вантаж\n{c.Key}")));
		Row(PropModels.Select(id => (Cell, (System.Func<Node3D>)(() => Item($"res://assets/models/generated/{id}.glb")), id)));

		Section("Природа");
		var plants = new (string, Mesh)[]
		{
			("Дуб", Nature.Tree(TreeKind.Oak)),
			("Береза", Nature.Tree(TreeKind.Birch)),
			("Сосна", Nature.Tree(TreeKind.Pine)),
			("Ялина", Nature.Tree(TreeKind.Spruce)),
			("Кущ", Nature.Bush),
			("Трава", Nature.Tuft),
			("Маки", Nature.Flowers(0)),
			("Ромашки", Nature.Flowers(1)),
			("Волошки", Nature.Flowers(2)),
		};
		Row(plants.Select(p => (Cell, (System.Func<Node3D>)(() => Plant(p.Item2)), p.Item1)));
		var pond = new Vector3(PondRadius + 1f, 0, _z - PondRadius);
		_z -= PondRadius * 2f + RowStep;

		Section("Анімації");
		foreach (var (typeId, def) in units)
		{
			var poses = Poses(typeId, def.ToStats(typeId).ReloadTime).ToList();
			if (poses.Count > 0)
				Row(poses);
		}
		foreach (var (key, path) in ModelLibrary.Def.Characters)
			Row(Clips(path).Select(clip => (Cell, (System.Func<Node3D>)(() => Animated(key, clip)),
				$"{System.IO.Path.GetFileNameWithoutExtension(path)}\n{clip}")));

		Section("Робота");
		Jobs(balance.Buildings.Where(b => !b.RoyalOnly && !b.Levels[0].Blocking && !b.Levels[0].Gate
			&& (only is null || only.Contains(b.Id))));

		AddGround(pond);

		// Вузький кут: менше викривлень по краях кадру, моделі легше порівнювати.
		_camera = new Camera.StrategyCamera { Fov = 40f, Distance = SectionDistance, YawDegrees = 0f, MaxDistance = 160f, MinDistance = 6f, ZoomStep = 5f };
		int start = int.TryParse(CommandLine.Value("--section"), out int s) ? s : 1;
		_camera.Target = SectionFocus(start);
		if (float.TryParse(CommandLine.Value("--distance"), System.Globalization.CultureInfo.InvariantCulture, out float distance))
			_camera.Distance = distance;
		if (float.TryParse(CommandLine.Value("--yaw"), System.Globalization.CultureInfo.InvariantCulture, out float yaw))
			_camera.YawDegrees = yaw;
		// --pitch=89 — згори (перевірити, куди повернута будівля); --target=x,z — куди дивиться камера.
		if (float.TryParse(CommandLine.Value("--pitch"), System.Globalization.CultureInfo.InvariantCulture, out float pitch))
			_camera.PitchDegrees = pitch;
		if (CommandLine.Value("--target")?.Split(',') is [var tx, var tz])
			_camera.Target = new Vector3(float.Parse(tx, System.Globalization.CultureInfo.InvariantCulture), 0, float.Parse(tz, System.Globalization.CultureInfo.InvariantCulture));
		AddChild(_camera);
		AddToGroup(UI.IBackHandler.Group);
		BuildButtons(SectionNames);
		GD.Print($"[вітрина] будівель: {balance.Buildings.Count}, військ: {units.Count}, розділи z: {string.Join(" ", _sections.Select(z => z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))}");
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		foreach (var spinner in _spinners)
			spinner.Node.RotateObjectLocal(spinner.Axis, dt * 1.2f);
		March(dt);
		foreach (var replay in _replays)
		{
			replay.Left -= dt;
			if (replay.Left > 0)
				continue;
			replay.Left = replay.Period;
			if (replay.Attack)
			{
				replay.View?.Attack(replay.Period);
				continue;
			}
			replay.View?.QueueFree();
			replay.View = UnitView.Create(replay.TypeId);
			replay.Holder.AddChild(replay.View);
			replay.View.Fall();
		}

		float turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0);
		_camera.YawDegrees += turn * TurnSpeed * dt;
	}

	/// <summary>Клавіші 1–8: до розділу (будівлі, табір, військо, жителі, речі, природа, анімації, робота).</summary>
	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventKey { Pressed: true, Echo: false } key && key.Keycode is >= Key.Key1 and <= Key.Key9)
		{
			_camera.Target = SectionFocus((int)(key.Keycode - Key.Key0));
			_camera.Distance = SectionDistance;
		}
	}

	public void GoBack() => GetTree().ChangeSceneToFile(Campaign.GameSession.MainMenuScene);

	/// <summary>Для телефона: розділи й поворот кнопками (тягнути пальцем і щипок камера вміє сама).</summary>
	private void BuildButtons(string[] sections)
	{
		var layer = new CanvasLayer();
		AddChild(layer);
		var root = new UI.SafeAreaRoot();
		layer.AddChild(root);
		var bar = new HBoxContainer();
		bar.AddThemeConstantOverride("separation", 8);
		root.AddChild(bar);
		bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide, Control.LayoutPresetMode.KeepSize, 8);
		// --label=ДО — великий підпис унизу ліворуч: коли дві вітрини відкрито поруч (порівняти, напр., якість текстур).
		if (CommandLine.Value("--label") is { } caption)
		{
			var label = new Label { Text = caption, ThemeTypeVariation = "Heading" };
			label.AddThemeFontSizeOverride("font_size", 64);
			root.AddChild(label);
			label.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.KeepSize, 16);
		}

		void Add(string text, System.Action onPressed)
		{
			var button = new Button { Text = text, CustomMinimumSize = new Vector2(64, 48) };
			button.Pressed += onPressed;
			bar.AddChild(button);
		}

		Add("‹ Меню", GoBack);
		for (int i = 0; i < sections.Length; i++)
		{
			int number = i + 1;
			Add(sections[i], () =>
			{
				_camera.Target = SectionFocus(number);
				_camera.Distance = SectionDistance;
			});
		}
		Add("Місця", () => _spots.Visible = !_spots.Visible);
		Add("‹ Поворот", () => _camera.YawDegrees -= 45f);
		Add("Поворот ›", () => _camera.YawDegrees += 45f);
	}

	/// <summary>Розділ (з 1) так, щоб у кадрі були його перші ряди.</summary>
	private Vector3 SectionFocus(int number) =>
		new(_width / 2f, 0, _sections[Mathf.Clamp(number, 1, _sections.Count) - 1] - RowStep * 1.1f);

	/// <summary>Заголовок розділу на землі зліва, далі — ряди з моделями.</summary>
	private void Section(string title)
	{
		_z -= RowStep * 0.6f;
		_sections.Add(_z);
		AddChild(new Label3D
		{
			Text = title,
			Position = new Vector3(-1f, 0.05f, _z),
			RotationDegrees = new Vector3(-90, 0, 0),
			HorizontalAlignment = HorizontalAlignment.Left,
			FontSize = 96,
			OutlineSize = 18,
			PixelSize = 0.01f,
		});
		_z -= RowStep * 0.6f;
	}

	/// <summary>Будівлі блоками: кожна — усі її рівні поруч; по BlocksPerRow блоків у ряду.</summary>
	private void Blocks(IEnumerable<BuildingDef> buildings)
	{
		float block = 3 * Cell + BlockGap;
		int index = 0;
		foreach (var def in buildings)
		{
			if (index > 0 && index % BlocksPerRow == 0)
				_z -= RowStep;
			float x = index % BlocksPerRow * block;
			for (int level = 1; level <= def.Levels.Count; level++)
			{
				var model = BuildingModel(def, level, out string source);
				Place(model, new Vector3(x + (level - 1) * Cell, 0, _z), $"{def.Levels[level - 1].Name} · {level}\n{source}");
				SpotGizmos.Add(_spots, model, CommandLine.Has("--spots-grid"));
			}
			_width = Mathf.Max(_width, x + 3 * Cell);
			index++;
		}
		_z -= RowStep;
	}

	/// <summary>
	/// Розділ «Робота»: кожна будівля всіх рівнів з жителем, що по колу обходить її робочі місця (кліп роботи), а в склад,
	/// хату, корчму… заходить крізь двері; місця й двері видно завжди. У хаті — жителька.
	/// </summary>
	private void Jobs(IEnumerable<BuildingDef> buildings)
	{
		var marks = new Node3D { Name = "JobSpots" };
		AddChild(marks);
		float block = 3 * Cell + BlockGap;
		int index = 0;
		foreach (var def in buildings)
		{
			if (index > 0 && index % BlocksPerRow == 0)
				_z -= RowStep;
			float x = index % BlocksPerRow * block;
			for (int level = 1; level <= def.Levels.Count; level++)
			{
				var model = BuildingModel(def, level, out _);
				// Без підпису: він закриває жителя біля будівлі (будівлі з підписами — у розділі «Будівлі»).
				Place(model, new Vector3(x + (level - 1) * Cell, 0, _z), null);
				SpotGizmos.Add(marks, model, false);
				AddChild(ShowcaseWorker.Create(model, def.Levels[level - 1].Housing > 0));
			}
			_width = Mathf.Max(_width, x + 3 * Cell);
			index++;
		}
		_z -= RowStep;
	}

	private void Row(IEnumerable<(float Width, System.Func<Node3D> Make, string Label)> items)
	{
		float x = 0;
		foreach (var (width, make, label) in items)
		{
			var model = make();
			Place(model, new Vector3(x, 0, _z), label);
			x += width;
		}
		_width = Mathf.Max(_width, x);
		_z -= RowStep;
	}

	/// <summary>Річ з файлу, збільшена так, що найбільший бік — ItemSize, і поставлена на клітинку.</summary>
	private static Node3D Item(string path)
	{
		var holder = new Node3D();
		if (!ResourceLoader.Exists(path))
			return holder;
		var model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
		var bounds = ModelLibrary.Bounds(model);
		float scale = ItemSize / Mathf.Max(0.01f, Mathf.Max(bounds.Size.X, Mathf.Max(bounds.Size.Y, bounds.Size.Z)));
		model.Scale = Vector3.One * scale;
		model.Position = -new Vector3(bounds.GetCenter().X, bounds.Position.Y, bounds.GetCenter().Z) * scale;
		holder.AddChild(model);
		return holder;
	}

	/// <summary>Модель на клітинці з підписом під нею (label null — без підпису).</summary>
	private void Place(Node3D model, Vector3 spot, string? label)
	{
		var tile = new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = new Vector2(Tile, Tile) },
			Position = spot + Vector3.Up * 0.005f,
			MaterialOverride = LowPoly.Material(TileColor),
		};
		AddChild(tile);
		model.Position = spot;
		// Люди й воїни будують вигляд у _Ready, тож трикутники рахуємо вже в сцені.
		AddChild(model);
		// Воїни й жителі стоять (Still), але моделі з файлів рухаються: кліп «стоїть».
		foreach (var animated in model.FindChildren("*", recursive: true, owned: false).Where(n => n is Actor or UnitView))
			animated.ProcessMode = ProcessModeEnum.Always;
		if (label is null)
			return;
		AddChild(new Label3D
		{
			Text = $"{label} · {Triangles(model)}",
			Position = spot + new Vector3(0, 0.5f, Tile * 0.5f + 0.4f),
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FontSize = 48,
			OutlineSize = 12,
			PixelSize = 0.0075f,
			Width = Cell / 0.0075f,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			// --no-labels — без підписів (знімки зблизька).
			Visible = !CommandLine.Has("--no-labels"),
		});
	}

	/// <summary>Як у Building: модель з файлу за models.json, а якщо її немає — зібрана кодом.</summary>
	private Node3D BuildingModel(BuildingDef def, int level, out string source)
	{
		var model = ModelLibrary.Building(def.Id, level, out var spinner);
		if (model is not null)
		{
			var levels = ModelLibrary.Def.Buildings[def.Id];
			source = System.IO.Path.GetFileNameWithoutExtension(levels[Mathf.Clamp(level, 1, levels.Count) - 1]);
		}
		else
		{
			model = BuildingModels.Build(def.Id, new Color(def.ColorHex));
			source = "код";
		}
		if (spinner is not null)
			_spinners.Add(spinner);
		return model;
	}

	/// <summary>Будівля, що зводиться (або покращується до 2-го рівня), на прогресі 0–1: як у грі, половина — доставка, половина — робота.</summary>
	private static Building UnderConstruction(BuildingDef def, float progress, bool upgrade)
	{
		var building = new Building();
		building.Setup(def, Vector2I.Zero, Tile, 1);
		if (upgrade)
		{
			building.Complete();
			building.StartUpgrade();
		}
		int delivered = Mathf.RoundToInt(Mathf.Min(progress * 2f, 1f) * building.TotalMaterials);
		for (int i = 0; i < delivered; i++)
			building.Deliver();
		building.AddBuildWork(Mathf.Max(progress * 2f - 1f, 0f) * def.Levels[upgrade ? 1 : 0].BuildSeconds);
		return building;
	}

	private static Node3D UnitModel(string typeId, UnitDef def, Team team)
	{
		var unit = new Unit();
		unit.Setup(null!, team, def.ToStats(typeId));
		return Still(unit);
	}

	/// <summary>Без логіки: вигляд будується в _Ready, а бій і прогулянки (_Process) вимкнено.</summary>
	private static Node3D Still(Node3D node)
	{
		node.ProcessMode = ProcessModeEnum.Disabled;
		return node;
	}

	private static int Triangles(Node node)
	{
		int total = node switch
		{
			MeshInstance3D { Mesh: { } mesh } => mesh.GetFaces().Length / 3,
			MultiMeshInstance3D { Multimesh: { Mesh: { } mesh } multi } => mesh.GetFaces().Length / 3 * multi.InstanceCount,
			_ => 0,
		};
		return total + node.GetChildren().Sum(Triangles);
	}

	/// <summary>Земля як у грі (трава плямами) зі ставком: берег, пісок, піна — той самий шейдер, що й на карті.</summary>
	private void AddGround(Vector3 pond)
	{
		var size = new Vector2(_width + 16f, -_z + 16f);
		var center = new Vector3(_width / 2f, 0, _z / 2f);
		var origin = new Vector2(center.X, center.Z) - size / 2f;
		int width = Mathf.CeilToInt(size.X / Tile), height = Mathf.CeilToInt(size.Y / Tile);
		var mask = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
		for (int i = 0; i < width; i++)
			for (int j = 0; j < height; j++)
			{
				var spot = origin + new Vector2(i + 0.5f, j + 0.5f) * Tile;
				bool water = spot.DistanceTo(new Vector2(pond.X, pond.Z)) < PondRadius;
				mask.SetPixel(i, j, new Color(0, 0, water ? 1 : 0));
			}
		mask.Resize(width * 4, height * 4, Image.Interpolation.Cubic);
		var area = new Vector2(width, height) * Tile;

		var plane = new PlaneMesh { Size = area, SubdivideWidth = width * 2, SubdivideDepth = height * 2 };
		AddChild(new MeshInstance3D
		{
			Mesh = plane,
			Position = new Vector3(origin.X + area.X / 2f, -0.01f, origin.Y + area.Y / 2f),
			MaterialOverride = Nature.Ground(mask, origin, area, Nature.VertexStep(plane)),
			ExtraCullMargin = 2f,
		});
		AddChild(new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = Vector2.One * (PondRadius + Tile) * 2f },
			Position = pond + Vector3.Up * 0.02f,
			MaterialOverride = Nature.Water(mask, origin, area),
		});
	}

	/// <summary>Усі кліпи моделі людини чи коня з файлу.</summary>
	private static IEnumerable<string> Clips(string path)
	{
		if (!ResourceLoader.Exists(path))
			return Enumerable.Empty<string>();
		var root = GD.Load<PackedScene>(path).Instantiate();
		var clips = root.FindChild("AnimationPlayer", recursive: true, owned: false) is AnimationPlayer player
			? player.GetAnimationList().Order().ToList()
			: new List<string>();
		root.Free();
		return clips;
	}

	/// <summary>Житель, що безперервно грає один кліп.</summary>
	private static Node3D Animated(string key, string clip)
	{
		if (ModelLibrary.Character(key) is not { } actor)
			return new Node3D();
		actor.Still = clip;
		actor.Moving = clip;
		return actor;
	}

	/// <summary>
	/// Воїн у кожному стані своєї сцени (still, moving, die) і з дією (attack) — як їх вмикає гра, але на місці.
	/// Смерть повторюється, дія — раз на перезарядку. Без анімацій (чайка) — порожньо.
	/// </summary>
	private IEnumerable<(float, System.Func<Node3D>, string)> Poses(string typeId, float reload)
	{
		var probe = UnitView.Create(typeId);
		var states = probe.States.ToList();
		bool action = probe.HasAction;
		probe.Free();

		foreach (string state in states)
			yield return (Cell, () => state == UnitView.Dying ? Death(typeId) : Pose(typeId, state, 0f), $"{typeId}\n{state}");
		if (action)
			yield return (Cell, () => Pose(typeId, UnitView.Still, reload), $"{typeId}\nattack");
	}

	/// <summary>Воїн у стані; period &gt; 0 — ще й дія раз на period.</summary>
	private UnitView Pose(string typeId, string state, float period)
	{
		var view = UnitView.Create(typeId);
		view.ForcedState = state;
		if (period > 0)
			_replays.Add(new Replay(view, typeId, period, Attack: true) { View = view });
		return view;
	}

	/// <summary>
	/// Місце, де воїн гине знову й знову: свіжий вигляд падає в _Process (Fall потребує дерева сцени).
	/// Перший, що стоїть до першого кадру, — щоб підпис порахував трикутники.
	/// </summary>
	private Node3D Death(string typeId)
	{
		var holder = new Node3D();
		var view = UnitView.Create(typeId);
		holder.AddChild(view);
		_replays.Add(new Replay(holder, typeId, DieReplaySeconds, Attack: false) { View = view });
		return holder;
	}

	/// <summary>Воїн чи житель, що ходить по колу в межах клітинки: гра сама вмикає кліп ходьби (їзди).</summary>
	private Node3D Marching(Node3D walker)
	{
		var holder = new Node3D();
		holder.AddChild(walker);
		_marchers.Add(walker);
		return holder;
	}

	private void March(float dt)
	{
		_marchTime += dt * MarchTurnSpeed;
		for (int i = 0; i < _marchers.Count; i++)
		{
			float angle = _marchTime + i * 0.7f;
			var marcher = _marchers[i];
			marcher.Position = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * MarchRadius;
			// Дотична до кола: обличчям туди, куди йде (у грі вперед — це +Z).
			var direction = new Vector3(-Mathf.Sin(angle), 0, Mathf.Cos(angle));
			marcher.Rotation = new Vector3(0, Mathf.Atan2(direction.X, direction.Z), 0);
		}
	}

	/// <summary>Рослина однією копією MultiMesh: шейдер листя бере відтінок з custom data екземпляра.</summary>
	private static MultiMeshInstance3D Plant(Mesh mesh)
	{
		var multiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh };
		multiMesh.InstanceCount = 1;
		multiMesh.SetInstanceTransform(0, Transform3D.Identity);
		multiMesh.SetInstanceCustomData(0, Colors.White);
		return new MultiMeshInstance3D { Multimesh = multiMesh };
	}

	/// <summary>Частокіл 3 × 3 клітинки з брамами з півдня й зі сходу: кути, прямі стіни й повернута брама.</summary>
	private static Node3D WallSample()
	{
		var root = new Node3D();
		var gates = new HashSet<Vector2I> { new(1, 2), new(2, 1) };
		var ring = new HashSet<Vector2I>();
		for (int x = 0; x < 3; x++)
			for (int y = 0; y < 3; y++)
			{
				if (x != 1 || y != 1)
					ring.Add(new Vector2I(x, y));
			}
		foreach (var tile in ring)
		{
			var piece = BuildingModels.Build(gates.Contains(tile) ? "gate" : "palisade", Colors.White, BuildingModels.LinksAt(tile, ring.Contains));
			piece.Position = new Vector3(tile.X, 0, tile.Y - 2) * Tile;
			root.AddChild(piece);
		}
		return root;
	}
}
