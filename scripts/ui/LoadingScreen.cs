using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Екран завантаження (автозавантаження): тло головного меню (містечко з фортецею над річкою), а внизу — плашка з
/// крапками, що біжать по колу (як у Windows), і «Завантаження…»; з меню перехід виходить без стрибка. Закриває гру,
/// поки будується сцена гри: «Почати» в кампанії, вільна гра, мережева гра, «Продовжити», «Спробувати ще раз».
/// Порядок:
/// 1. Екран з'являється одразу (кадр-два, щоб гравець побачив, що натискання спрацювало, і не тиснув удруге).
/// 2. Сцена й усі моделі гри (будівлі, воїни, жителі, дерева) вантажаться у фонових потоках (<see cref="Preload"/>):
///    головний потік вільний, крапки крутяться рівно, а кроки побудови беруть моделі вже з пам'яті, а не з диска.
///    Моделі, яких карта не взяла, звільняються, щойно екран починає згасати (<see cref="FadeOut"/>).
///    На Direct3D 12 і Android фонові потоки вимкнено (<see cref="CanLoadInThreads"/>): сцена й моделі читаються в кроках.
/// 3. Міняється сцена, і вона будується кроками між кадрами (<see cref="Run"/>). 3D тим часом не малюється: інакше під
///    непрозорим екраном телефон щокадру малював би недобудоване місто й компілював для нього шейдери.
/// 4. Ще кілька кадрів під екраном уже з 3D (перші кадри міста — компіляція шейдерів), і екран згасає. У мережевій
///    грі — лише коли догрузились усі пристрої (<see cref="WaitingForPlayers"/>), а доти пише «Чекаємо інших гравців…».
/// Поки триває завантаження, сцена гри не обробляється (ProcessMode.Disabled): доба не йде, воїни не рухаються.
/// У журнал — рядок «[завантаження]» з тривалістю кожної фази й кроку та довгими кадрами, а за кілька секунд — ще
/// один про ривки перших секунд гри: так видно, що саме гальмує на телефоні. Кадри міряються годинником: delta кадру
/// Godot обрізає (не більше 8 кроків фізики, ~0,13 с), тож багатосекундний кадр за ним виглядав би коротким.
/// На телефоні найдовше триває перший запуск: шейдери й конвеєри GPU компілюються для кожної нової моделі, поки їх
/// не збережено в кеш на диску (project.godot: rendering_device/pipeline_cache/save_chunk_size_mb — пише кеш ще під
/// час гри, бо Android зазвичай вбиває гру, не даючи вийти), і C# компілюється JIT-ом Mono при першому виклику.
/// </summary>
public partial class LoadingScreen : CanvasLayer
{
	/// <summary>Нижче за рамку телефона ScreenSetup (128), вище за все в грі.</summary>
	private const int CanvasLayerIndex = 120;
	/// <summary>Кадрів між появою екрана й початком завантаження: перший кадр малює екран, другий — показує.</summary>
	private const int FramesBeforeChange = 2;
	/// <summary>Кадрів після останнього кроку: перші кадри міста дорогі (шейдери), хай мине під екраном.</summary>
	private const int FramesToSettle = 4;
	/// <summary>Скільки мілісекунд кроків виконувати за кадр: дрібні кроки йдуть разом, а крапки оновлюються щонайменше так часто.</summary>
	private const double StepBudgetMs = 40;
	/// <summary>Не блимати: навіть швидке завантаження показується хоча б стільки.</summary>
	private const double MinVisibleSeconds = 0.35;
	private const float FadeSeconds = 0.25f;
	/// <summary>Кадр, довший за це, — у журнал: гравець бачить його як завмирання.</summary>
	private const double SlowFrameMs = 100;
	/// <summary>Скільки секунд гри після згасання ще рахувати довгі кадри (нові шейдери, моделі, що вперше в кадрі).</summary>
	private const double WatchSeconds = 5;
	/// <summary>Те саме тло, що й у головному меню: з меню на екран завантаження — без стрибка.</summary>
	private const string BackgroundTexture = "res://assets/ui/menu_background.png";
	/// <summary>Під картинкою — на час, поки вона не завантажилась, і якщо її не буде.</summary>
	private static readonly Color Backdrop = new(0.08f, 0.07f, 0.06f);
	private static readonly Color PlateColor = new(0.06f, 0.05f, 0.04f, 0.62f);

	private enum Phase
	{
		Idle,
		/// <summary>Екран показано, завантаження ще не почалось.</summary>
		Showing,
		/// <summary>Сцена й моделі вантажаться у фонових потоках.</summary>
		Preloading,
		/// <summary>Сцену змінено, чекаємо, поки нова стане в дерево (і, можливо, віддасть кроки).</summary>
		Changing,
		/// <summary>Сцена будується кроками.</summary>
		Building,
		/// <summary>Сцена готова, кілька кадрів під екраном.</summary>
		Settling,
	}

	private static LoadingScreen? _instance;

	private Control _root = null!;
	private TextureRect _art = null!;
	private Label _label = null!;
	private Phase _phase;
	private string _scenePath = "";
	private Node? _oldScene;
	private int _frames;
	private double _shownAt;
	private double _phaseStarted;
	private IEnumerator<object?>? _steps;
	private Node? _building;
	private ProcessModeEnum _buildingMode;
	private bool _was3DDisabled;
	/// <summary>Коли почався поточний кадр (годинник, а не обрізаний delta).</summary>
	private double _frameAt;
	private Tween? _fade;
	private readonly List<Action> _afterLoad = new();
	/// <summary>Шляхи, що вантажаться у фонових потоках.</summary>
	private readonly List<string> _preloading = new();
	/// <summary>Завантажене наперед: тримаємо до кінця завантаження, щоб кеш ресурсів не звільнив його до кроків побудови.</summary>
	private readonly List<Resource> _held = new();
	/// <summary>Що й скільки мілісекунд тривало: фази, кроки побудови, довгі кадри під екраном.</summary>
	private readonly List<(string What, double Ms)> _timings = new();
	private double _watchUntil;
	private int _slowFrames;
	private double _worstFrameMs;

	/// <summary>Іде завантаження сцени гри: «Назад» і повторні натискання ігноруються.</summary>
	public static bool IsLoading => _instance is { _phase: not Phase.Idle };

	/// <summary>
	/// Мережева гра: наша копія вже готова, а інший пристрій ще вантажиться. Перші ходи (до <see cref="Net.Lockstep.MinDelay"/>)
	/// ідуть без чужих наказів, а далі гра стоїть, доки не прийдуть накази всіх, — тобто доки всі не догрузились.
	/// Хтось відпав — хост перестає його чекати; вийшов хост — гостя виводить у меню (<see cref="Cancel"/>).
	/// </summary>
	private static bool WaitingForPlayers => Net.Lockstep.Current is { Turn: < Net.Lockstep.MinDelay };

	public override void _Ready()
	{
		_instance = this;
		Layer = CanvasLayerIndex;
		ProcessMode = ProcessModeEnum.Always;
		_root = new Control { MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
		_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);
		var backdrop = new ColorRect { Color = Backdrop, MouseFilter = Control.MouseFilterEnum.Ignore };
		backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(backdrop);
		// Як у MainMenu: картинка заповнює весь екран, краї обрізаються. Текстура береться лише на час завантаження.
		_art = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_art.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_art);

		// Плашка внизу посередині: середина картинки лишається видною, а крапки й напис читаються на будь-якому тлі.
		var bottom = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore, GrowVertical = Control.GrowDirection.Begin };
		bottom.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		bottom.AddThemeConstantOverride("margin_bottom", 40);
		_root.AddChild(bottom);
		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		bottom.AddChild(center);
		var plate = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		plate.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = PlateColor,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomLeft = 14,
			CornerRadiusBottomRight = 14,
			ContentMarginLeft = 28,
			ContentMarginRight = 28,
			ContentMarginTop = 14,
			ContentMarginBottom = 14,
		});
		center.AddChild(plate);
		var box = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
		box.AddThemeConstantOverride("separation", 16);
		plate.AddChild(box);
		box.AddChild(new LoadingSpinner { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter });
		_label = new Label { Text = Text.Tr("Завантаження…"), VerticalAlignment = VerticalAlignment.Center };
		box.AddChild(_label);
		SetProcess(false);
	}

	public override void _ExitTree()
	{
		if (_instance == this)
			_instance = null;
	}

	/// <summary>Перейти на сцену під екраном завантаження. Без автозавантаження (юніт-тести) — звичайна зміна сцени.</summary>
	public static void ChangeScene(SceneTree tree, string path)
	{
		if (_instance is null)
		{
			tree.ChangeSceneToFile(path);
			return;
		}
		if (IsLoading)
			return;
		_instance.Begin(path);
	}

	/// <summary>Почати поточну сцену заново («Спробувати ще раз») під екраном завантаження.</summary>
	public static void ReloadScene(SceneTree tree)
	{
		if (tree.CurrentScene is { SceneFilePath: { Length: > 0 } path })
			ChangeScene(tree, path);
		else
			tree.ReloadCurrentScene();
	}

	/// <summary>
	/// Перервати завантаження (мережева гра: хост вийшов, поки гра вантажилась): кроки — геть, екран згасає, а сцену
	/// міняє той, хто перервав.
	/// </summary>
	public static void Cancel()
	{
		if (_instance is not { _phase: not Phase.Idle } loader)
			return;
		loader._steps?.Dispose();
		loader._steps = null;
		loader._building = null;
		loader._oldScene = null;
		loader._afterLoad.Clear();
		loader.FadeOut();
	}

	/// <summary>
	/// Збудувати сцену кроками (<paramref name="steps"/> — ітератор з yield return між кроками). Якщо сцену відкрито
	/// з екрана завантаження — кроки йдуть між кадрами, а сцена до кінця не обробляється; інакше (юніт-тести,
	/// сцена гри одразу з командного рядка) — усі одразу, як звичайний _Ready.
	/// </summary>
	public static void Run(Node node, IEnumerable<object?> steps)
	{
		if (_instance is { _phase: Phase.Changing } loader && node.IsInsideTree())
			loader.Adopt(node, steps);
		else
			Steps.RunAll(steps);
	}

	/// <summary>Зробити, коли сцена догрузиться (одразу, якщо завантаження немає).</summary>
	public static void AfterLoad(Action action)
	{
		if (_instance is { _phase: Phase.Preloading or Phase.Changing or Phase.Building } loader)
			loader._afterLoad.Add(action);
		else
			action();
	}

	/// <summary>Що вантажити у фонових потоках разом зі сценою: для сцени гри — усі моделі будівель, жителів і воїнів.</summary>
	private static IEnumerable<string> Preload(string scenePath) =>
		scenePath == Campaign.GameSession.GameScene
			? Visual.ModelLibrary.ScenePaths().Concat(Battle.UnitView.ScenePaths())
			: Enumerable.Empty<string>();

	private void Begin(string path)
	{
		_fade?.Kill();
		_scenePath = path;
		_oldScene = GetTree().CurrentScene;
		_phase = Phase.Showing;
		_frames = 0;
		_shownAt = _phaseStarted = _frameAt = Now;
		_timings.Clear();
		_watchUntil = 0;
		_art.Texture = ResourceLoader.Load<Texture2D>(BackgroundTexture);
		_label.Text = Text.Tr("Завантаження…");
		_root.Modulate = Colors.White;
		_root.Show();
		// Під непрозорим екраном 3D не потрібне; вмикається знову в Settle, на останні кадри під екраном.
		_was3DDisabled = GetTree().Root.Disable3D;
		GetTree().Root.Disable3D = true;
		SetProcess(true);
	}

	/// <summary>
	/// Чи можна вантажувати сцени й моделі у фонових потоках (ResourceLoader.LoadThreadedRequest). Рушій зависає
	/// назавжди, коли матеріал моделі у фоновому потоці компілює шейдер, — і з підпотоками, і без них: на Direct3D 12
	/// (Windows без Vulkan: старі драйвери, віртуальні машини) і на Android (Xiaomi з Mali-G57, Vulkan 1.1: перший бій
	/// після нового встановлення, коли кешу шейдерів ще немає). Там усе вантажиться звичайним шляхом, у головному потоці:
	/// довше крутяться крапки, зате гра не зависає.
	/// </summary>
	internal static bool CanLoadInThreads => RenderingServer.GetCurrentRenderingDriverName() != "d3d12" && !OS.HasFeature("android");

	/// <summary>
	/// Почати фонове завантаження одного файлу. Кожен файл і так іде окремим завданням, тож моделі вантажаться паралельно;
	/// підпотоків (useSubThreads) немає свідомо: те, що завантажили підпотоки (текстури моделі), рушій лишає в кеші
	/// ресурсів і тоді, коли саму модель уже звільнено, — до кінця гри. На карті з кількома будівлями це ~26 МБ текстур
	/// моделей, яких ця карта не бере.
	/// </summary>
	internal static Error RequestPreload(string path) => ResourceLoader.LoadThreadedRequest(path, useSubThreads: false);

	/// <summary>Почати фонове завантаження сцени й моделей; з них не вдалося запустити — сцена піде звичайним шляхом.</summary>
	private void StartPreload()
	{
		_preloading.Clear();
		var paths = CanLoadInThreads ? Preload(_scenePath).Prepend(_scenePath).Distinct() : Enumerable.Empty<string>();
		foreach (string path in paths)
		{
			if (RequestPreload(path) == Error.Ok)
				_preloading.Add(path);
		}
		Mark("показ");
		_phase = Phase.Preloading;
	}

	private bool PreloadDone() =>
		_preloading.All(path => ResourceLoader.LoadThreadedGetStatus(path) != ResourceLoader.ThreadLoadStatus.InProgress);

	/// <summary>Забрати завантажене з фонових потоків і змінити сцену.</summary>
	private void ChangeToScene()
	{
		PackedScene? scene = null;
		foreach (string path in _preloading)
		{
			if (ResourceLoader.LoadThreadedGetStatus(path) != ResourceLoader.ThreadLoadStatus.Loaded
				|| ResourceLoader.LoadThreadedGet(path) is not { } resource)
				continue;
			_held.Add(resource);
			if (path == _scenePath)
				scene = resource as PackedScene;
		}
		_preloading.Clear();
		Mark($"моделі ({_held.Count})");

		_phase = Phase.Changing;
		var error = scene is not null ? GetTree().ChangeSceneToPacked(scene) : GetTree().ChangeSceneToFile(_scenePath);
		if (error != Error.Ok)
		{
			GD.PushError($"[завантаження] сцена {_scenePath}: {error}");
			Settle();
		}
	}

	private void Adopt(Node node, IEnumerable<object?> steps)
	{
		Mark("поява сцени");
		_steps = steps.GetEnumerator();
		// Верхній вузол сцени: поки будується, ні він, ні діти не обробляються (крім тих, що ProcessMode.Always).
		_building = node;
		while (_building.GetParent() is { } parent && parent != GetTree().Root)
			_building = parent;
		_buildingMode = _building.ProcessMode;
		_building.ProcessMode = ProcessModeEnum.Disabled;
		_phase = Phase.Building;
	}

	private static double Now => Time.GetTicksMsec() / 1000.0;

	/// <summary>Записати, скільки тривала фаза, що закінчилась, і почати відлік наступної.</summary>
	private void Mark(string what)
	{
		_timings.Add((what, (Now - _phaseStarted) * 1000));
		_phaseStarted = Now;
	}

	/// <summary>Заміри одним рядком; однакові кроки поспіль — разом: «будівлі 16× 1035 (найдовший 312)».</summary>
	private string Summary()
	{
		var parts = new List<string>();
		for (int i = 0; i < _timings.Count;)
		{
			int j = i;
			while (j < _timings.Count && _timings[j].What == _timings[i].What)
				j++;
			var run = _timings.GetRange(i, j - i);
			parts.Add(run.Count == 1
				? $"{run[0].What} {run[0].Ms:F0}"
				: $"{run[0].What} {run.Count}× {run.Sum(t => t.Ms):F0} (найдовший {run.Max(t => t.Ms):F0})");
			i = j;
		}
		return string.Join(", ", parts);
	}

	public override void _Process(double delta)
	{
		// Годинником: delta Godot обрізає до ~0,13 с.
		double frameMs = (Now - _frameAt) * 1000;
		_frameAt = Now;
		// Довгий кадр, поки міняється сцена чи місто вперше малюється під екраном (кадри з кроками — у часі кроків).
		if (_phase is Phase.Changing or Phase.Settling && frameMs >= SlowFrameMs)
			_timings.Add(("кадр", frameMs));
		switch (_phase)
		{
			case Phase.Idle:
				Watch(frameMs);
				break;
			case Phase.Showing:
				if (++_frames >= FramesBeforeChange)
					StartPreload();
				break;
			case Phase.Preloading:
				if (PreloadDone())
					ChangeToScene();
				break;
			case Phase.Changing:
				// Сцена без кроків (не гра) — просто дочекатися, поки вона стане поточною.
				if (GetTree().CurrentScene is { } scene && scene != _oldScene && IsInstanceValid(scene))
					Settle();
				break;
			case Phase.Building:
				RunSteps();
				break;
			case Phase.Settling:
				if (++_frames < FramesToSettle || Now - _shownAt < MinVisibleSeconds)
					break;
				// Мережева гра: свою копію збудовано, а гра стоїть на першому ході, доки не догрузяться інші.
				if (!WaitingForPlayers)
					FadeOut();
				else if (_label.Text != Text.Tr("Чекаємо інших гравців…"))
				{
					_label.Text = Text.Tr("Чекаємо інших гравців…");
					GD.Print($"[завантаження] своя копія готова за {Now - _shownAt:F1} с — чекаємо інших гравців");
				}
				break;
		}
	}

	private void RunSteps()
	{
		long frameStarted = Stopwatch.GetTimestamp();
		try
		{
			while (Stopwatch.GetElapsedTime(frameStarted).TotalMilliseconds < StepBudgetMs)
			{
				// Крок віддає (yield return) назву зробленого — для журналу; останній крок — саме місто.
				long started = Stopwatch.GetTimestamp();
				bool more = _steps!.MoveNext();
				string what = (more ? _steps.Current as string : null) ?? "місто";
				_timings.Add((what, Stopwatch.GetElapsedTime(started).TotalMilliseconds));
				if (!more)
				{
					Settle();
					return;
				}
			}
		}
		catch (Exception e)
		{
			// Як і виняток у _Ready: пишемо в журнал і відкриваємо, що вийшло, — а не висимо під екраном назавжди.
			GD.PushError($"[завантаження] {e}");
			Settle();
		}
	}

	/// <summary>Сцена готова: увімкнути її й 3D, виконати відкладене, кілька кадрів почекати під екраном.</summary>
	private void Settle()
	{
		if (_phase == Phase.Building)
			Mark("будування разом");
		_steps?.Dispose();
		_steps = null;
		if (_building is not null && IsInstanceValid(_building))
			_building.ProcessMode = _buildingMode;
		_building = null;
		_oldScene = null;
		GetTree().Root.Disable3D = _was3DDisabled;
		_phase = Phase.Settling;
		_frames = 0;
		var actions = _afterLoad.ToArray();
		_afterLoad.Clear();
		foreach (var action in actions)
			action();
	}

	private void FadeOut()
	{
		if (_phase == Phase.Settling)
			Mark("перші кадри");
		_phase = Phase.Idle;
		GetTree().Root.Disable3D = _was3DDisabled;
		// Моделі вже взяли собі кеші ModelLibrary й UnitView; решту (непотрібне цій карті) рушій звільнить, коли збирач
		// сміття .NET прибере їхні обгортки C#. Сам збирач дійде до них не скоро: обгортки пережили завантаження, і їх
		// бере лише рідке повне збирання (у замірі на ПК — через ~35 с). Тож збираємо одразу, поки екран ще непрозорий:
		// пауза — десятки мілісекунд. Обгортки моделей у кешах живі й лишаються.
		bool held = _held.Count > 0;
		_held.Clear();
		if (held)
			GC.Collect();
		GD.Print($"[завантаження] {Now - _shownAt:F1} с, мс: {Summary()}");
		// Ще кілька секунд рахуємо довгі кадри вже в грі (Watch), потім обробка вимикається.
		_watchUntil = Now + WatchSeconds;
		_slowFrames = 0;
		_worstFrameMs = 0;
		_fade = CreateTween();
		_fade.TweenProperty(_root, "modulate:a", 0f, FadeSeconds);
		_fade.TweenCallback(Callable.From(() =>
		{
			_root.Hide();
			// Картинка потрібна лише під час завантаження: у грі пам'ять телефона — для міста.
			_art.Texture = null;
		}));
	}

	/// <summary>Перші секунди гри після екрана: скільки кадрів довших за <see cref="SlowFrameMs"/> і який найдовший.</summary>
	private void Watch(double frameMs)
	{
		if (frameMs >= SlowFrameMs)
		{
			_slowFrames++;
			_worstFrameMs = Math.Max(_worstFrameMs, frameMs);
		}
		if (Now < _watchUntil)
			return;
		GD.Print($"[завантаження] перші {WatchSeconds:F0} с гри: кадрів понад {SlowFrameMs:F0} мс — {_slowFrames}, найдовший — {_worstFrameMs:F0} мс");
		SetProcess(false);
	}
}

/// <summary>
/// Крапки, що біжать по колу, як у Windows: угорі повільнішають і збиваються докупи, унизу розганяються й
/// розбігаються. Усі крапки рухаються однаково, лише кожна наступна трохи відстає.
/// </summary>
public partial class LoadingSpinner : Control
{
	private const int Dots = 5;
	/// <summary>Секунд на одне коло.</summary>
	private const float Period = 1.7f;
	/// <summary>На скільки (частка кола за часом) кожна крапка відстає від попередньої.</summary>
	private const float Lag = 0.075f;
	/// <summary>0 — рівний рух; ближче до 1 — угорі майже спиняються, унизу мчать.</summary>
	private const float Slowdown = 0.8f;
	private const float Radius = 26f;
	private const float DotRadius = 4.5f;

	private float _time;

	public LoadingSpinner()
	{
		CustomMinimumSize = new Vector2(2 * (Radius + DotRadius) + 4, 2 * (Radius + DotRadius) + 4);
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public override void _Notification(int what)
	{
		// Крутиться, лише коли видно.
		if (what == NotificationVisibilityChanged)
			SetProcess(IsVisibleInTree());
	}

	public override void _Process(double delta)
	{
		// Довгий крок завантаження — великий delta; не стрибати на кілька кіл.
		_time += Mathf.Min((float)delta, 0.1f);
		QueueRedraw();
	}

	public override void _Draw()
	{
		var center = Size / 2;
		for (int i = 0; i < Dots; i++)
		{
			float phase = Mathf.PosMod(_time / Period - i * Lag, 1f);
			// Швидкість кута 1 − Slowdown·cos(2π·phase): угорі (phase 0) мала, унизу (0,5) велика.
			float turn = phase - Slowdown * Mathf.Sin(Mathf.Tau * phase) / Mathf.Tau;
			var at = center + Vector2.FromAngle(-Mathf.Pi / 2 + Mathf.Tau * turn) * Radius;
			DrawCircle(at, DotRadius, Colors.White, antialiased: true);
		}
	}
}
