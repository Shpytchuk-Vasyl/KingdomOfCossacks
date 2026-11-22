using System.Linq;
using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Набір графіки в налаштуваннях — єдине, що вибирає гравець. Окремих перемикачів немає: тіні, траву тощо
/// виводить сам набір.
/// </summary>
public enum GraphicsQuality
{
	/// <summary>Для дуже слабких телефонів: як низька, а ще менша чіткість, рідший ліс, далеко — ні природи, ні людей.</summary>
	VeryLow,
	Low,
	Medium,
	High,
}

/// <summary>
/// Що саме вмикає графіка — виводиться з набору (<see cref="For"/>; __docs/architecture/rendering.md, «Налаштування графіки»):
/// низька — нічого з цього, середня — плавні анімації, повна чіткість і згладжування, висока — усе.
/// Гравець пунктів окремо не бачить.
/// </summary>
/// <param name="Shadows">Тіні сонця (Visual.Sun) — найдорожче в рендері: без них утричі менше викликів малювання.</param>
/// <param name="Meadow">Трава кущиками й польові квіти (WorldMap, шари MultiMesh).</param>
/// <param name="SmoothAnimation">
/// Люди й воїни анімуються як завжди (Visual.AnimationLod), дерева гойдаються від вітру. Вимкнено — далекі
/// фігури оновлюються вдвічі рідше, ближні — через кадр, листя не гойдається.
/// </param>
/// <param name="FullResolution">3D у роздільності з project.godot (ПК 1, телефон 0,75); вимкнено — ще ×0,8.</param>
/// <param name="Antialiasing">
/// Згладжування країв 3D — MSAA 2x головного вікна (його беруть і мініатюри меню будівництва, UI.BuildingPreview).
/// На плитковому GPU за часом майже безкоштовне (зразки рахуються в плитці), але буфери зразків рушій тримає в пам'яті
/// весь час — на Xiaomi ~14 МБ. FXAA перевірено й не вжито: на Mali він повільніший (окремий прохід тонмапінгу, +3 мс на
/// кадр) і тримає власний проміжний буфер (__docs/developer-guide/performance.md, «Пам'ять»).
/// </param>
/// <param name="Minimal">
/// Дуже низька графіка (для телефонів, яким бракує відеокарти): 3D ще менш чітке (<see cref="Settings.MinimalResolution"/>),
/// дерев у лісі вдвічі менше (з наступної карти), далекі квадрати природи й далекі люди та коні не малюються, а за кадр
/// рушій робить до <see cref="Settings.MinimalPhysicsSteps"/> тактів: слабкий телефон малює рідше, зате встигає рахувати
/// гру — у мережевій грі інакше на нього чекали б усі, а наодинці гра на ньому сповільнювалась би. Заміри на Huawei
/// DRA-L21 — __docs/developer-guide/performance.md.
/// </param>
public readonly record struct GraphicsOptions(bool Shadows, bool Meadow, bool SmoothAnimation, bool FullResolution, bool Antialiasing = false, bool Minimal = false)
{
	public static GraphicsOptions For(GraphicsQuality quality) => quality switch
	{
		GraphicsQuality.VeryLow => new(false, false, false, false, false, true),
		GraphicsQuality.Low => new(false, false, false, false, false),
		GraphicsQuality.Medium => new(false, false, true, true, true),
		_ => new(true, true, true, true, true),
	};

	/// <summary>
	/// Якому набору відповідає; якщо жодному (старий settings.cfg з окремими перемикачами) — найближчому:
	/// тіні чи трава — висока, плавні анімації чи повна чіткість — середня, нічого — низька.
	/// </summary>
	public GraphicsQuality Quality =>
		Minimal ? GraphicsQuality.VeryLow
		: Shadows || Meadow ? GraphicsQuality.High
		: SmoothAnimation || FullResolution || Antialiasing ? GraphicsQuality.Medium
		: GraphicsQuality.Low;

	/// <summary>Набори від найнижчого — як кнопки в налаштуваннях.</summary>
	public static readonly GraphicsQuality[] Presets = { GraphicsQuality.VeryLow, GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High };
}

/// <summary>
/// Хто показує наслідки налаштувань (сонце — тіні, карта — траву, звук — гучність). Вузол додає себе в групу
/// <see cref="Group"/>; після кожної зміни <see cref="Settings"/> кличе <see cref="ApplySettings"/>.
/// Нові вузли читають налаштування самі, коли створюються.
/// </summary>
public interface ISettingsListener
{
	public const string Group = "settings_listener";

	void ApplySettings();
}

/// <summary>
/// Налаштування гравця — одне місце для всієї гри: звук, порадниця, графіка. Зберігаються в
/// user://settings.cfg (ConfigFile) щойно змінились і діють одразу (<see cref="ISettingsListener"/>).
/// Статичне: це вибір гравця на всі запуски, а не стан гри.
/// Автотести, знімки й тестові карти (--autotest, --snap, --mission=, --testmap=, --screenshot=) файл не читають
/// і не пишуть — вони завжди однакові; --graphics=low|medium|high задає набір графіки для них (і для замірів).
/// Типова графіка: на телефоні — середня (тіні й трава — найдорожчі для мобільного GPU), на ПК — висока.
/// </summary>
public static class Settings
{
	public const string FilePath = "user://settings.cfg";
	/// <summary>Чіткість 3D без «повної чіткості» — частка від тієї, що в project.godot.</summary>
	public const float ReducedResolution = 0.8f;
	/// <summary>Дуже низька графіка: 3D ще менш чітке (телефон: 0,75 × 0,6 = 0,45) — відеокарті слабкого телефона менше фарбувати.</summary>
	public const float MinimalResolution = 0.6f;
	/// <summary>Дуже низька графіка: скільки тактів рушій може зробити за кадр (типово — з project.godot, 8).</summary>
	public const int MinimalPhysicsSteps = 16;
	private const string PhysicsStepsSetting = "physics/common/max_physics_steps_per_frame";
	private const string ScaleSetting = "rendering/scaling_3d/scale";

	private const string AudioSection = "audio";
	private const string GameSection = "game";
	private const string GraphicsSection = "graphics";

	private static bool _loaded;
	private static bool _saveQueued;
	private static bool _music = true;
	private static float _musicVolume = 1f;
	private static float _soundVolume = 1f;
	private static bool _advisor = true;
	private static bool _firstPerson;
	private static GraphicsQuality _quality = GraphicsQuality.High;

	/// <summary>Чи читати й писати файл: автоматичні запуски мають бути однаковими на будь-якому комп'ютері.</summary>
	public static bool Persistent { get; } =
		!(CommandLine.Has("--autotest") || CommandLine.Value("--snap") is not null || CommandLine.Value("--screenshot") is not null
			|| CommandLine.Value("--mission") is not null || CommandLine.Value("--testmap") is not null);

	public static GraphicsQuality DefaultQuality => OS.HasFeature("mobile") ? GraphicsQuality.Medium : GraphicsQuality.High;

	public static bool MusicEnabled
	{
		get
		{
			EnsureLoaded();
			return _music;
		}
		set => Change(() => _music = value);
	}

	/// <summary>Гучність музики, 0–1.</summary>
	public static float MusicVolume
	{
		get
		{
			EnsureLoaded();
			return _musicVolume;
		}
		set => Change(() => _musicVolume = Mathf.Clamp(value, 0f, 1f));
	}

	/// <summary>Гучність звуків (постріли, молот, фанфари), 0–1.</summary>
	public static float SoundVolume
	{
		get
		{
			EnsureLoaded();
			return _soundVolume;
		}
		set => Change(() => _soundVolume = Mathf.Clamp(value, 0f, 1f));
	}

	/// <summary>Порадниця Ганна: підказки й навчання.</summary>
	public static bool AdvisorEnabled
	{
		get
		{
			EnsureLoaded();
			return _advisor;
		}
		set => Change(() => _advisor = value);
	}

	/// <summary>Керований воїн — від першої особи, а не камерою згори за ним. Перемикається в бою кнопкою «Очі» (V).</summary>
	public static bool FirstPersonView
	{
		get
		{
			EnsureLoaded();
			return _firstPerson;
		}
		set => Change(() => _firstPerson = value);
	}

	/// <summary>Набір графіки: Дуже низька · Низька · Середня · Висока.</summary>
	public static GraphicsQuality Quality
	{
		get
		{
			EnsureLoaded();
			return _quality;
		}
		set => Change(() => _quality = value);
	}

	/// <summary>Що саме ввімкнено — завжди з набору <see cref="Quality"/>.</summary>
	public static GraphicsOptions Graphics => GraphicsOptions.For(Quality);

	/// <summary>Масштаб 3D-рендеру для поточної графіки: з project.godot (з поправкою для телефона), а без повної чіткості — менше.</summary>
	public static float RenderScale
	{
		get
		{
			float project = (float)ProjectSettings.GetSettingWithOverride(ScaleSetting).AsDouble();
			return Graphics.Minimal ? project * MinimalResolution : Graphics.FullResolution ? project : project * ReducedResolution;
		}
	}

	/// <summary>Застосувати все, що не читається саме (чіткість і згладжування 3D головного вікна). Кличе ScreenSetup на старті.</summary>
	public static void ApplyGlobal(SceneTree tree)
	{
		tree.Root.Scaling3DScale = RenderScale;
		tree.Root.Msaa3D = Graphics.Antialiasing ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;
		Visual.Nature.SetSway(Graphics.SmoothAnimation);
		// Більше тактів за кадр — лише вигляд: такти ті самі, кадрів між ними менше, тож однаковості копій гри це не чіпає.
		Engine.MaxPhysicsStepsPerFrame = Graphics.Minimal ? MinimalPhysicsSteps : ProjectSettings.GetSetting(PhysicsStepsSetting, 8).AsInt32();
	}

	private static void EnsureLoaded()
	{
		if (_loaded)
			return;
		_loaded = true;
		ReadFile();
	}

	private static void ReadFile()
	{
		_quality = ParseQuality(CommandLine.Value("--graphics")) ?? (Persistent ? DefaultQuality : GraphicsQuality.High);
		if (!Persistent)
			return;
		var file = new ConfigFile();
		if (file.Load(FilePath) != Error.Ok)
			return;
		_music = file.GetValue(AudioSection, "music", _music).AsBool();
		_musicVolume = Mathf.Clamp((float)file.GetValue(AudioSection, "music_volume", _musicVolume).AsDouble(), 0f, 1f);
		_soundVolume = Mathf.Clamp((float)file.GetValue(AudioSection, "sound_volume", _soundVolume).AsDouble(), 0f, 1f);
		_advisor = file.GetValue(GameSection, "advisor", _advisor).AsBool();
		_firstPerson = file.GetValue(GameSection, "first_person", _firstPerson).AsBool();
		if (CommandLine.Value("--graphics") is null)
			_quality = QualityFromFile(file, DefaultQuality);
	}

	/// <summary>"verylow" / "low" / "medium" / "high" → набір; інше (порожньо, "custom", одруківка) — null.</summary>
	public static GraphicsQuality? ParseQuality(string? text) => text switch
	{
		"verylow" => GraphicsQuality.VeryLow,
		"low" => GraphicsQuality.Low,
		"medium" => GraphicsQuality.Medium,
		"high" => GraphicsQuality.High,
		_ => null,
	};

	/// <summary>
	/// Набір з settings.cfg. Старі файли могли мати "custom" і окремі пункти — тоді найближчий набір
	/// до тих пунктів (<see cref="GraphicsOptions.Quality"/>); відсутні пункти беруться з типового набору.
	/// </summary>
	public static GraphicsQuality QualityFromFile(ConfigFile file, GraphicsQuality fallback)
	{
		if (ParseQuality(file.GetValue(GraphicsSection, "quality", "").AsString()) is { } quality)
			return quality;
		string[] keys = { "shadows", "meadow", "smooth_animation", "full_resolution" };
		if (!keys.Any(key => file.HasSectionKey(GraphicsSection, key)))
			return fallback;
		var preset = GraphicsOptions.For(fallback);
		return new GraphicsOptions(
			file.GetValue(GraphicsSection, "shadows", preset.Shadows).AsBool(),
			file.GetValue(GraphicsSection, "meadow", preset.Meadow).AsBool(),
			file.GetValue(GraphicsSection, "smooth_animation", preset.SmoothAnimation).AsBool(),
			file.GetValue(GraphicsSection, "full_resolution", preset.FullResolution).AsBool()).Quality;
	}

	private static void Change(System.Action change)
	{
		EnsureLoaded();
		change();
		// Повзунок гучності міняє значення щокадру — пишемо файл один раз, наприкінці кадру.
		if (!_saveQueued)
		{
			_saveQueued = true;
			Callable.From(Save).CallDeferred();
		}
		if (Engine.GetMainLoop() is SceneTree tree)
		{
			ApplyGlobal(tree);
			foreach (var listener in tree.GetNodesInGroup(ISettingsListener.Group).OfType<ISettingsListener>().ToList())
				listener.ApplySettings();
		}
	}

	private static void Save()
	{
		_saveQueued = false;
		if (!Persistent)
			return;
		var file = new ConfigFile();
		file.SetValue(AudioSection, "music", _music);
		file.SetValue(AudioSection, "music_volume", _musicVolume);
		file.SetValue(AudioSection, "sound_volume", _soundVolume);
		file.SetValue(GameSection, "advisor", _advisor);
		file.SetValue(GameSection, "first_person", _firstPerson);
		// Лише набір: окремі пункти виводяться з нього (старі ключі файлу при цьому зникають).
		file.SetValue(GraphicsSection, "quality", _quality.ToString().ToLowerInvariant());
		var error = file.Save(FilePath);
		if (error != Error.Ok)
			GD.PushWarning($"[налаштування] не вдалося записати {FilePath}: {error}");
	}
}
