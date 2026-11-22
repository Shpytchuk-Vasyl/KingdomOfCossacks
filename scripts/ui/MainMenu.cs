using System.Linq;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Головне меню: кампанія, вільна гра, мережева гра (і кнопки для розробки, якщо ввімкнено). У лівому нижньому куті —
/// три значки: вихід, налаштування, «Про гру»; у правому — версія гри.
/// </summary>
public partial class MainMenu : Control, IBackHandler
{
	private const string BattlePrototypeScene = "res://scenes/battle_prototype.tscn";
	private const string ModelShowcaseScene = "res://scenes/model_showcase.tscn";
	private const string BackgroundTexture = "res://assets/ui/menu_background.png";
	private static readonly Color TitleOutline = new(0.16f, 0.09f, 0.04f);

	/// <summary>Перемикач у project.godot: у головному меню видно кнопки для розробки (прототип бою, тестові карти, значки, вітрина моделей).</summary>
	public const string DebugToolsSetting = "game/debug/menu_tools";

	/// <summary>
	/// Кнопки для розробки в меню: <c>game/debug/menu_tools</c> у project.godot
	/// (Project Settings → Game → Debug, з «Advanced Settings»). Не <c>OS.IsDebugBuild()</c>: debug-збіркою гра йде й
	/// тоді, коли в неї грають як гравець (з редактора, APK для перевірки на телефоні), а там ці кнопки лише заважають.
	/// Магазинна збірка (export-release) бере перемикач з project.godot, де він вимкнений.
	/// </summary>
	public static bool ShowDebugTools => ProjectSettings.GetSetting(DebugToolsSetting, false).AsBool();

	private VBoxContainer _box = null!;
	private HBoxContainer _corner = null!;

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GetTree().Paused = false;

		// Фон — містечко над Дніпром (центр спокійний, бо там кнопки); на будь-якому екрані заповнює все, обрізаючи краї.
		var background = new TextureRect
		{
			Texture = GD.Load<Texture2D>(BackgroundTexture),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			TextureFilter = TextureFilterEnum.LinearWithMipmaps,
		};
		AddChild(background);
		background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		var root = new SafeAreaRoot();
		AddChild(root);
		var center = new CenterContainer();
		root.AddChild(center);
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		// Версія з project.godot (application/config/version) — у куті: з відгуку гравця видно, яка це збірка.
		var version = new Label { Text = "v" + ProjectSettings.GetSetting("application/config/version").AsString(), ThemeTypeVariation = "Caption" };
		version.AddThemeConstantOverride("outline_size", 6);
		version.AddThemeColorOverride("font_outline_color", TitleOutline);
		root.AddChild(version);
		version.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize, 8);
		// Кут зліва: вихід, налаштування, «Про гру» — значками, щоб права колонка лишилась для гри.
		_corner = new HBoxContainer();
		_corner.AddThemeConstantOverride("separation", 8);
		root.AddChild(_corner);
		foreach (var (icon, caption, action) in new (string, string, System.Action)[]
		{
			("exit", Text.Tr("Вихід"), () => GetTree().Quit()),
			("settings", Text.Tr("Налаштування"), ShowSettings),
			("about", Text.Tr("Про гру"), ShowAbout),
		})
		{
			var button = Widgets.IconButton(icon, "", action);
			button.TooltipText = caption;
			_corner.AddChild(button);
		}
		// Після дітей: пресет бере поточний мінімальний розмір, а порожній ряд виріс би вниз за край екрана.
		_corner.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 16);
		_corner.GrowVertical = GrowDirection.Begin;

		_box = new VBoxContainer();
		_box.AddThemeConstantOverride("separation", 14);
		center.AddChild(_box);
		// --net-lobby: одразу екран «Мережева гра» (для знімків); разом з --net-host — уже в лобі хоста.
		if (CommandLine.Has("--net-lobby"))
			Callable.From(() => ShowNetLobby(CommandLine.Has("--rich-start"))).CallDeferred();
		// --free-play-setup: одразу сторінка «Вільна гра» (для знімків).
		if (CommandLine.Has("--free-play-setup"))
			ShowFreePlaySetup();
		else
			ShowMain();
		AddToGroup(IBackHandler.Group);
	}

	private bool _onMainPage;

	public void GoBack()
	{
		if (_onMainPage)
			GetTree().Quit();
		else
			ShowMain();
	}

	/// <summary>Порожня сторінка меню; кутові значки видно лише на головній.</summary>
	private void ClearPage(bool main)
	{
		_onMainPage = main;
		_corner.Visible = main;
		foreach (var child in _box.GetChildren())
			child.QueueFree();
	}

	private void ShowMain()
	{
		ClearPage(main: true);

		// Дві колонки: на низькому екрані телефона назва й кнопки одна над одною не вміщаються.
		var columns = new HBoxContainer();
		columns.AddThemeConstantOverride("separation", 48);
		_box.AddChild(columns);
		var titles = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		columns.AddChild(titles);
		// Темний контур: назва стоїть на строкатому фоні (хати, вітряк), без нього золото губиться.
		var title = new Label { Text = Text.Tr("Держава Козаків"), ThemeTypeVariation = "Title", HorizontalAlignment = HorizontalAlignment.Center };
		title.AddThemeConstantOverride("outline_size", 16);
		title.AddThemeColorOverride("font_outline_color", TitleOutline);
		titles.AddChild(title);
		// Під назвою — та сама назва іншою мовою: під «Державою Козаків» — Kingdom of Cossacks, під англійською — українська.
		string otherName = TranslationServer.GetLocale().StartsWith("uk", System.StringComparison.Ordinal) ? "Kingdom of Cossacks" : "Derzhava Kozakiv";
		var caption = new Label { Text = $"{otherName} · 1648", ThemeTypeVariation = "Caption", HorizontalAlignment = HorizontalAlignment.Center };
		caption.AddThemeFontSizeOverride("font_size", 20);
		caption.AddThemeConstantOverride("outline_size", 8);
		caption.AddThemeColorOverride("font_outline_color", TitleOutline);
		titles.AddChild(caption);
		var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		box.AddThemeConstantOverride("separation", 10);
		columns.AddChild(box);

		// Місія, яку покинули (вийшли в меню чи Android закрив гру у фоні), — продовжити з того самого місця.
		// Під назвою гри: у правій колонці на телефоні немає місця ще на одну кнопку.
		if (MissionSave.Load() is { } save)
		{
			titles.AddThemeConstantOverride("separation", 10);
			var resume = AddButton(titles, Text.Tr("Продовжити"), () =>
			{
				if (GameSession.Instance.ContinueSavedMission(save))
					LoadingScreen.ChangeScene(GetTree(), GameSession.GameScene);
				else
					ShowMain();
			});
			resume.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
			titles.AddChild(new Label { Text = Text.Tr("{0}, день {1}", Text.Tr(save.Title), save.Day), ThemeTypeVariation = "Caption", HorizontalAlignment = HorizontalAlignment.Center });
		}
		AddButton(box, Text.Tr("Кампанія"), () =>
		{
			GameSession.Instance.EnsureCampaignLoaded();
			GetTree().ChangeSceneToFile(GameSession.CampaignMapScene);
		});
		AddButton(box, Text.Tr("Вільна гра"), ShowFreePlaySetup);
		AddButton(box, Text.Tr("Мережева гра"), () => ShowNetLobby(false));
		if (ShowDebugTools)
		{
			// Сцени й дані для розробки виключено з експорту (exclude_filter у export_presets.cfg):
			// у такій збірці їхніх кнопок немає навіть з увімкненим перемикачем.
			if (ResourceLoader.Exists(BattlePrototypeScene))
				AddButton(box, Text.Tr("Прототип бою"), () => GetTree().ChangeSceneToFile(BattlePrototypeScene));
			if (TestMapsDef.Available)
			{
				AddButton(box, Text.Tr("Тестові карти"), ShowTestMaps);
				AddButton(box, Text.Tr("Тестова мережева гра"), () => ShowNetLobby(true));
			}
			AddButton(box, Text.Tr("Значки"), ShowIcons);
			if (ResourceLoader.Exists(ModelShowcaseScene))
				AddButton(box, Text.Tr("Вітрина моделей"), () => GetTree().ChangeSceneToFile(ModelShowcaseScene));
		}
	}

	private void ShowSettings()
	{
		ClearPage(main: false);
		_box.AddChild(SettingsScreen.Create(ShowMain));
	}

	/// <summary>
	/// «Про гру»: короткий опис гри, далі ліцензії — чиї значки, шрифти й моделі в грі та на яких умовах, і ліцензії
	/// самого Godot з його складниками (рушій під MIT вимагає показати їх у грі).
	/// </summary>
	private void ShowAbout()
	{
		ClearPage(main: false);
		// На панелі, як налаштування й вільна гра: дрібний текст на строкатому фоні не читається.
		var panel = new PanelContainer();
		_box.AddChild(panel);
		var page = new VBoxContainer();
		page.AddThemeConstantOverride("separation", 10);
		panel.AddChild(page);
		page.AddChild(new Label { Text = Text.Tr("Про гру"), ThemeTypeVariation = "Heading", HorizontalAlignment = HorizontalAlignment.Center });
		// Ширина — під найвужчий телефон (≈ 950 px інтерфейсу мінус безпечна зона), висота — щоб лишилось місце для «Назад».
		var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(800, 280), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		page.AddChild(scroll);
		var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		list.AddThemeConstantOverride("separation", 6);
		scroll.AddChild(list);

		void Line(string text, string variation = "")
		{
			var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
			if (variation != "")
				label.ThemeTypeVariation = variation;
			list.AddChild(label);
		}

		Line(Text.Tr("1648 рік. Україна повстає проти Корони, а ви — козацький сотник."));
		Line(Text.Tr("Зведіть місто від першої хати до Гетьманського двору: годуйте людей, дбайте про їхній настрій, торгуйте з купцями. Коли рушить коронне військо, ведіть козаків у бій — або візьміть одного воїна під своє керування й бийтеся з шаблею в руці. Десять місій від Січі до Києва, вільна гра проти суперників і гра з друзями через Wi-Fi."));
		Line(Text.Tr("Ліцензії"), "Heading");
		Line(Text.Tr("Значки: game-icons.net, CC BY 3.0 — Lorc, Delapouite, Skoll, Sbed."));
		Line(Text.Tr("Шрифти Rubik і Kurale — SIL Open Font License 1.1."));
		Line(Text.Tr("Набори моделей KayKit (Kay Lousberg) і скелет коня Quaternius — CC0."));
		Line(Text.Tr("Рушій Godot Engine і платформа .NET — ліцензія MIT."));
		Line(Text.Tr("Складники Godot та їхні ліцензії:"), "Heading");
		// Назва складника — його ліцензія: з самого рушія, тож список завжди актуальний для цієї версії.
		foreach (var component in Engine.GetCopyrightInfo())
		{
			var parts = component["parts"].AsGodotArray();
			var licenses = parts.Select(p => p.AsGodotDictionary()["license"].AsString()).Distinct();
			Line($"{component["name"].AsString()} — {string.Join(", ", licenses)}", "Caption");
		}
		Line("Godot Engine", "Heading");
		Line(Engine.GetLicenseText(), "Caption");

		AddButton(page, Text.Tr("Назад"), ShowMain).SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
	}

	/// <summary>Сторінка «Вільна гра»: карта, ворог і правила перед стартом.</summary>
	private void ShowFreePlaySetup()
	{
		ClearPage(main: false);
		_box.AddChild(FreePlaySetup.Create(ShowMain, rules =>
		{
			GameSession.Instance.StartFreePlay(rules);
			LoadingScreen.ChangeScene(GetTree(), GameSession.GameScene);
		}));
	}

	/// <summary>
	/// Мережева гра в Wi-Fi: створити, знайти, приєднатися; лобі й «Почати». test — «Тестова мережева гра»: у грі, яку
	/// створить цей пристрій, кожне місто має багатий старт (гостям нічого вмикати не треба).
	/// </summary>
	private void ShowNetLobby(bool test)
	{
		ClearPage(main: false);
		_box.AddChild(NetLobby.Create(ShowMain, test));
	}

	/// <summary>Список тестових карт (лише з <see cref="ShowDebugTools"/>): назва й що на ній перевіряється.</summary>
	private void ShowTestMaps()
	{
		ClearPage(main: false);

		_box.AddChild(new Label { Text = Text.Tr("Тестові карти"), ThemeTypeVariation = "Heading", HorizontalAlignment = HorizontalAlignment.Center });
		var scroll = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(640, 300),
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
		};
		_box.AddChild(scroll);
		var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		list.AddThemeConstantOverride("separation", 6);
		scroll.AddChild(list);

		foreach (var map in TestMapsDef.Load().Maps)
		{
			var button = AddButton(list, map.Name, () =>
			{
				GameSession.Instance.StartTestMap(map);
				LoadingScreen.ChangeScene(GetTree(), GameSession.GameScene);
			});
			button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			list.AddChild(new Label { Text = map.Description, ThemeTypeVariation = "Caption", AutowrapMode = TextServer.AutowrapMode.WordSmart });
		}

		AddButton(_box, Text.Tr("Назад"), ShowMain);
	}

	/// <summary>Усі значки з назвами файлів (лише з <see cref="ShowDebugTools"/>) — щоб переглянути й замінити невдалі.</summary>
	private void ShowIcons()
	{
		ClearPage(main: false);

		_box.AddChild(new Label { Text = Text.Tr("Значки (game-icons.net, CC BY 3.0)"), ThemeTypeVariation = "Heading", HorizontalAlignment = HorizontalAlignment.Center });
		var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(1000, 340), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		_box.AddChild(scroll);
		var grid = new GridContainer { Columns = 10 };
		grid.AddThemeConstantOverride("h_separation", 12);
		grid.AddThemeConstantOverride("v_separation", 8);
		scroll.AddChild(grid);

		using var dir = DirAccess.Open(Icons.Folder);
		// В експортованій грі в теці лежать лише *.svg.import — самі SVG перетворено на текстури.
		var ids = dir.GetFiles()
			.Select(f => f.Replace(".import", "", System.StringComparison.Ordinal))
			.Where(f => f.EndsWith(".svg", System.StringComparison.Ordinal))
			.Select(f => f[..^4])
			.Distinct();
		foreach (string id in ids)
		{
			var cell = new VBoxContainer { CustomMinimumSize = new Vector2(88, 0) };
			cell.AddChild(Icons.Make(id, 48));
			cell.AddChild(new Label { Text = id, ThemeTypeVariation = "Caption", HorizontalAlignment = HorizontalAlignment.Center });
			grid.AddChild(cell);
		}

		AddButton(_box, Text.Tr("Назад"), ShowMain);
	}

	private static Button AddButton(Container parent, string text, System.Action onPressed)
	{
		var button = new Button { Text = text, CustomMinimumSize = new Vector2(320, 56) };
		button.AddThemeFontSizeOverride("font_size", 22);
		button.Pressed += onPressed;
		parent.AddChild(button);
		return button;
	}
}
