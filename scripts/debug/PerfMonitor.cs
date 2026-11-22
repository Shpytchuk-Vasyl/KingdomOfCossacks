using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Заміри швидкодії (лише debug-збірка): `-- --perf`. Щосекунди друкує один рядок у stdout / logcat:
/// <c>[perf] t=… fps=… ms=… ms_max=… logic=… render_cpu=… gpu=… draw=… prims=… mem_mb=… vram_mb=… nodes=… units=… …</c>.
/// Числа — вбудовані монітори Godot (<see cref="Performance"/>), час кадру й рендеру — за останню секунду,
/// пам'ять і вузли — на кінець секунди. Кількість юнітів, жителів, будівель і важких вузлів (скелети,
/// AnimationPlayer, Label3D) рахується за сигналами дерева сцени, без обходу дерева.
/// Час скриптів (<c>logic</c>, <c>phys_logic</c>) — між першим і останнім _Process / _PhysicsProcess кадру: вузол-мітка
/// з найменшим пріоритетом обробки й сам монітор з найбільшим. Вбудований TimeProcess у Godot 4 — це найдовший
/// за секунду крок головного циклу разом із рендером і очікуванням GPU, тож він іде окремо як <c>loop_max</c>.
/// Такти симуляції: <c>ticks</c> — пройдено за секунду, <c>stalled</c> — простояли, чекаючи наказів мережевої гри;
/// <c>tick_ms</c> — увесь <c>_PhysicsProcess</c> на один пройдений такт.
/// Інші прапорці: `--perf-overlay` — ще й надпис на екрані; `--perf-warmup=с` (10) — скільки секунд не брати
/// в підсумок; `--perf-quit=с` — вийти через стільки секунд реального часу й надрукувати <c>[perf-summary]</c>;
/// `--perf-uncapped` — без vsync, щоб на ПК бачити запас понад 60 fps; `--perf-file` — ще й у файл
/// <see cref="FilePath"/> (Huawei ховає лог застосунку в logcat; файл забирають через `adb shell run-as`).
/// Щоб знайти, що найдорожче, — вимикачі без зміни коду гри: `--perf-off=shadows,fog,multimesh,mm_shadows,skinned,anim,anim_lod,label3d,shaders`
/// (тіні сонця; серпанок; усі MultiMesh — ліс, каміння, трава; лише тіні від MultiMesh; люди й коні зі скелетом;
/// AnimationPlayer; ощадливі анімації <see cref="Visual.AnimationLod"/> — тоді всі фігури щокадру, як до оптимізації;
/// написи Label3D; шейдери землі й води → простий матеріал) і `--perf-scale=0.5` — масштаб 3D-рендеру.
/// `--perf-distance=м` — відстань стратегічної камери (наближення: 4–8 м, телефон — 18 м, ПК — 30 м).
/// `--perf-gc=с` — на цій секунді один раз повне збирання сміття .NET з фіналізаторами: рідні об'єкти Godot (Image,
/// сітки, ресурси) звільняються, лише коли збирач прибере їхні обгортки C#, тож різниця пам'яті процесу до й після
/// показує, скільки тримали обгортки, до яких збирач ще не дійшов.
/// `--perf-shaders=с` — на цій секунді один раз перепис різних шейдерів сцени (PerfMonitor.Shaders.cs).
/// `--perf-textures=с` — на цій секунді один раз перепис текстур: з чого складається tex_mb (PerfMonitor.Textures.cs).
/// `--perf-aa=msaa|fxaa|none` — згладжування вікна незалежно від графіки: порівняти MSAA і FXAA в одній збірці.
/// `--scene=res://….tscn` — одразу перейти в цю сцену (на Android сцену в командному рядку не передати).
/// На Android прапорці кладуться у файл <see cref="CommandLine.ArgsFile"/>, див. __docs/developer-guide/performance.md.
/// </summary>
public partial class PerfMonitor : Node
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private readonly Dictionary<string, int> _counts = new();
	private readonly HashSet<string> _off = new();
	private StandardMaterial3D? _plainMaterial;
	private Label? _overlay;
	private Rid _viewport;
	private float _warmup = 10f;
	private float _quitAfter;
	private float _cameraDistance;
	private float _gcAt = -1f;
	// --perf-aa: згладжування вікна для порівняння в тій самій збірці (ставиться на першому звіті, після Settings).
	private string? _antialiasing;
	private ulong _startUsec;
	private ulong _lastFrameUsec;
	private ulong _windowStartUsec;
	private long _windowStartAlloc;
	private int _windowStartGc;

	// Накопичене за поточну секунду.
	private int _frames;
	private double _frameMsSum;
	private double _frameMsMax;
	private ulong _logicStartUsec;
	private ulong _physicsStartUsec;
	private double _logicMsSum;
	private double _physicsMsSum;
	private int _ticks;
	private int _stalledTicks;
	private double _stalledMs;
	private double _renderCpuSum;
	private double _renderGpuSum;
	private double _drawSum;
	private double _drawMax;
	private double _primsSum;
	private double _objectsSum;

	// Для підсумку після розігріву.
	private readonly List<double> _secondFps = new();
	private readonly List<double> _secondMs = new();
	private double _worstFrameMs;
	private double _summaryDraw;
	private double _summaryPrims;
	private double _peakStaticMb;
	private double _peakVideoMb;
	private int _peakNodes;
	private bool _summaryPrinted;

	/// <summary>Куди --perf-file пише ті самі рядки, що й у лог (з debug-APK: run-as … cat files/perf.log).</summary>
	public const string FilePath = "user://perf.log";

	private FileAccess? _file;

	public static bool IsRequested() =>
		OS.IsDebugBuild() && (CommandLine.Has("--perf") || CommandLine.Has("--perf-overlay"));

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		if (CommandLine.Value("--scene") is { } scene)
			Callable.From(() => GetTree().ChangeSceneToFile(scene)).CallDeferred();
		ProcessPriority = int.MaxValue;
		ProcessPhysicsPriority = int.MaxValue;
		AddChild(new StartMarker());
		if (CommandLine.Has("--perf-uncapped"))
		{
			DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
			Engine.MaxFps = 0;
		}
		if (CommandLine.Value("--perf-warmup") is { } warmup)
			_warmup = float.Parse(warmup, Inv);
		if (CommandLine.Value("--perf-quit") is { } quit)
			_quitAfter = float.Parse(quit, Inv);
		if (CommandLine.Value("--perf-gc") is { } gcAt)
			_gcAt = float.Parse(gcAt, Inv);
		if (CommandLine.Value("--perf-shaders") is { } shadersAt)
			_shadersAt = float.Parse(shadersAt, Inv);
		if (CommandLine.Value("--perf-textures") is { } texturesAt)
			_texturesAt = float.Parse(texturesAt, Inv);
		_antialiasing = CommandLine.Value("--perf-aa");

		foreach (string item in (CommandLine.Value("--perf-off") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
			_off.Add(item);
		Visual.AnimationLod.Enabled = !_off.Contains("anim_lod");
		if (CommandLine.Value("--perf-distance") is { } distance)
			_cameraDistance = float.Parse(distance, Inv);
		if (CommandLine.Value("--perf-scale") is { } scale)
			GetViewport().Scaling3DScale = float.Parse(scale, Inv);

		_viewport = GetViewport().GetViewportRid();
		RenderingServer.ViewportSetMeasureRenderTime(_viewport, true);

		var tree = GetTree();
		tree.NodeAdded += node => Count(node, 1);
		tree.NodeRemoved += node => Count(node, -1);
		CountExisting(tree.Root);

		if (CommandLine.Has("--perf-overlay"))
		{
			_overlay = new Label { Position = new Vector2(8, 8), MouseFilter = Control.MouseFilterEnum.Ignore };
			_overlay.AddThemeColorOverride("font_color", Colors.Yellow);
			_overlay.AddThemeColorOverride("font_outline_color", Colors.Black);
			_overlay.AddThemeConstantOverride("outline_size", 4);
			_overlay.AddThemeFontSizeOverride("font_size", 14);
			AddChild(_overlay);
		}

		if (CommandLine.Has("--perf-file"))
			_file = FileAccess.Open(FilePath, FileAccess.ModeFlags.Write);

		var screen = DisplayServer.ScreenGetSize();
		Emit($"[perf-device] os={OS.GetName()} model={OS.GetModelName().Replace(' ', '_')} cpu={OS.GetProcessorName().Replace(' ', '_')} " +
			$"cores={OS.GetProcessorCount()} gpu={RenderingServer.GetVideoAdapterName().Replace(' ', '_')} " +
			$"api={RenderingServer.GetVideoAdapterApiVersion().Replace(' ', '_')} method={RenderingServer.GetCurrentRenderingMethod()} " +
			$"driver={RenderingServer.GetCurrentRenderingDriverName()} screen={screen.X}x{screen.Y} " +
			$"window={DisplayServer.WindowGetSize().X}x{DisplayServer.WindowGetSize().Y} vsync={DisplayServer.WindowGetVsyncMode()} " +
			$"max_fps={Engine.MaxFps} args={string.Join(',', OS.GetCmdlineUserArgs())}");

		_startUsec = _lastFrameUsec = _windowStartUsec = Time.GetTicksUsec();
		_windowStartAlloc = GC.GetTotalAllocatedBytes(false);
		_windowStartGc = GC.CollectionCount(0);
	}

	public override void _Process(double delta)
	{
		// Справжній час між кадрами: delta масштабується швидкістю гри (×3 в автотесті).
		ulong now = Time.GetTicksUsec();
		double frameMs = (now - _lastFrameUsec) / 1000.0;
		_lastFrameUsec = now;

		_frames++;
		_frameMsSum += frameMs;
		_frameMsMax = Math.Max(_frameMsMax, frameMs);
		if (_logicStartUsec > 0)
			_logicMsSum += (now - _logicStartUsec) / 1000.0;
		_renderCpuSum += RenderingServer.ViewportGetMeasuredRenderTimeCpu(_viewport) + RenderingServer.GetFrameSetupTimeCpu();
		_renderGpuSum += RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
		double draw = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
		_drawSum += draw;
		_drawMax = Math.Max(_drawMax, draw);
		_primsSum += Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
		_objectsSum += Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame);

		if (now - _windowStartUsec >= 1_000_000)
			Report(now);
	}

	public override void _PhysicsProcess(double delta)
	{
		double ms = _physicsStartUsec > 0 ? (Time.GetTicksUsec() - _physicsStartUsec) / 1000.0 : 0;
		_physicsMsSum += ms;
		// Такт, що стояв (мережева гра чекала наказів), — окремо: у ціну такту симуляції його не беремо.
		if (Sim.Stalled)
		{
			_stalledTicks++;
			_stalledMs += ms;
		}
		else
			_ticks++;
	}

	public override void _Notification(int what)
	{
		if (what == NotificationWMCloseRequest)
			PrintSummary();
	}

	public override void _ExitTree() => PrintSummary();

	/// <summary>
	/// --perf-gc: повне збирання, фіналізатори, ще раз збирання (фіналізатори відпускають рідні об'єкти, а ті — свої
	/// обгортки). Пам'ять процесу ОС (PSS на Android) видно ззовні — dumpsys meminfo до й після цього рядка.
	/// </summary>
	private void ForceCollect(double t, double staticMbBefore)
	{
		double heapBefore = GC.GetTotalMemory(false) / 1048576.0;
		ulong start = Time.GetTicksUsec();
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		double ms = (Time.GetTicksUsec() - start) / 1000.0;
		double staticMbAfter = Performance.GetMonitor(Performance.Monitor.MemoryStatic) / 1048576.0;
		Emit(string.Create(Inv, $"[perf-gc] t={t:0} ms={ms:0} gc_mb={heapBefore:0.0}->{GC.GetTotalMemory(false) / 1048576.0:0.0} mem_mb={staticMbBefore:0.0}->{staticMbAfter:0.0}"));
	}

	private void Report(ulong now)
	{
		double seconds = (now - _windowStartUsec) / 1_000_000.0;
		double t = (now - _startUsec) / 1_000_000.0;
		int n = Math.Max(_frames, 1);
		double fps = _frames / seconds;
		double avgMs = _frameMsSum / n;
		double staticMb = Performance.GetMonitor(Performance.Monitor.MemoryStatic) / 1048576.0;
		double videoMb = Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576.0;
		double textureMb = Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / 1048576.0;
		double bufferMb = Performance.GetMonitor(Performance.Monitor.RenderBufferMemUsed) / 1048576.0;
		int nodes = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
		int orphans = (int)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
		long alloc = GC.GetTotalAllocatedBytes(false);
		int gc = GC.CollectionCount(0);
		if (_antialiasing is { } mode)
		{
			_antialiasing = null;
			var root = GetTree().Root;
			root.Msaa3D = mode == "msaa" ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;
			root.ScreenSpaceAA = mode == "fxaa" ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
			Emit($"[perf-aa] msaa={root.Msaa3D} screen_space_aa={root.ScreenSpaceAA}");
		}
		if (_gcAt >= 0 && t >= _gcAt)
		{
			_gcAt = -1f;
			ForceCollect(t, staticMb);
		}
		if (_shadersAt >= 0 && t >= _shadersAt)
		{
			_shadersAt = -1f;
			ReportShaders(t);
		}
		if (_texturesAt >= 0 && t >= _texturesAt)
		{
			_texturesAt = -1f;
			ReportTextures(t);
		}

		var line = new StringBuilder("[perf]");
		Add(line, "t", t, "0");
		Add(line, "scene", GetTree().CurrentScene?.Name.ToString() ?? "-");
		Add(line, "fps", fps, "0.0");
		Add(line, "engine_fps", Performance.GetMonitor(Performance.Monitor.TimeFps), "0");
		Add(line, "ms", avgMs, "0.00");
		Add(line, "ms_max", _frameMsMax, "0.0");
		Add(line, "logic", _logicMsSum / n, "0.00");
		Add(line, "phys_logic", _physicsMsSum / n, "0.00");
		Add(line, "loop_max", Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000, "0.0");
		Add(line, "phys_max", Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000, "0.0");
		int ticks = Math.Max(_ticks, 1);
		Add(line, "ticks", _ticks, "0");
		Add(line, "stalled", _stalledTicks, "0");
		Add(line, "tick_ms", (_physicsMsSum - _stalledMs) / ticks, "0.00");
		Add(line, "render_cpu", _renderCpuSum / n, "0.00");
		Add(line, "gpu", _renderGpuSum / n, "0.00");
		Add(line, "draw", _drawSum / n, "0");
		Add(line, "draw_max", _drawMax, "0");
		Add(line, "objects", _objectsSum / n, "0");
		Add(line, "prims", _primsSum / n, "0");
		Add(line, "mem_mb", staticMb, "0.0");
		Add(line, "vram_mb", videoMb, "0.0");
		Add(line, "tex_mb", textureMb, "0.0");
		Add(line, "buf_mb", bufferMb, "0.0");
		Add(line, "gc_mb", GC.GetTotalMemory(false) / 1048576.0, "0.0");
		Add(line, "alloc_kb_s", (alloc - _windowStartAlloc) / 1024.0 / seconds, "0");
		Add(line, "gc0", gc - _windowStartGc, "0");
		Add(line, "nodes", nodes, "0");
		Add(line, "orphans", orphans, "0");
		foreach (string key in CountKeys)
			Add(line, key, _counts.GetValueOrDefault(key), "0");
		Add(line, "speed", Engine.TimeScale, "0.#");
		// Згорнуте вікно Godot не малює: рендер-числа застигають, fps злітає — такі секунди не для порівняння.
		Add(line, "min", DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized ? 1 : 0, "0");
		Emit(line.ToString());

		if (_overlay is not null)
		{
			_overlay.Text = $"{fps:0} fps  {avgMs:0.0} ms (макс {_frameMsMax:0})  скрипти {_logicMsSum / n:0.0}+{_physicsMsSum / n:0.0}  рендер {_renderCpuSum / n:0.0}/{_renderGpuSum / n:0.0}\n" +
				$"draw {_drawSum / n:0}  prims {_primsSum / n / 1000:0}k  пам'ять {staticMb:0} МБ  відео {videoMb:0} МБ  вузлів {nodes}\n" +
				$"юнітів {_counts.GetValueOrDefault("units")}  жителів {_counts.GetValueOrDefault("walkers")}  будівель {_counts.GetValueOrDefault("buildings")}  " +
				$"скелетів {_counts.GetValueOrDefault("skeletons")}  анім {_counts.GetValueOrDefault("anim_players")}";
		}

		if (t >= _warmup)
		{
			_secondFps.Add(fps);
			_secondMs.Add(avgMs);
			_worstFrameMs = Math.Max(_worstFrameMs, _frameMsMax);
			_summaryDraw = Math.Max(_summaryDraw, _drawSum / n);
			_summaryPrims = Math.Max(_summaryPrims, _primsSum / n);
			_peakStaticMb = Math.Max(_peakStaticMb, staticMb);
			_peakVideoMb = Math.Max(_peakVideoMb, videoMb);
			_peakNodes = Math.Max(_peakNodes, nodes);
		}

		_windowStartUsec = now;
		_windowStartAlloc = alloc;
		_windowStartGc = gc;
		_frames = 0;
		_frameMsSum = _frameMsMax = _logicMsSum = _physicsMsSum = _renderCpuSum = _renderGpuSum = 0;
		_ticks = _stalledTicks = 0;
		_stalledMs = 0;
		_drawSum = _drawMax = _primsSum = _objectsSum = 0;

		if (_quitAfter > 0 && t >= _quitAfter)
		{
			PrintSummary();
			GetTree().Quit();
		}
	}

	/// <summary>Підсумок після розігріву: середні fps, найгірша секунда, найдовший кадр і піки.</summary>
	private void PrintSummary()
	{
		if (_summaryPrinted || _secondFps.Count == 0)
			return;
		_summaryPrinted = true;
		var sorted = _secondFps.OrderBy(f => f).ToList();
		var line = new StringBuilder("[perf-summary]");
		Add(line, "seconds", _secondFps.Count, "0");
		Add(line, "fps_avg", _secondFps.Average(), "0.0");
		Add(line, "fps_min", sorted[0], "0.0");
		Add(line, "fps_p10", sorted[(int)(sorted.Count * 0.1)], "0.0");
		Add(line, "ms_avg", _secondMs.Average(), "0.00");
		Add(line, "ms_worst", _worstFrameMs, "0.0");
		Add(line, "draw_max", _summaryDraw, "0");
		Add(line, "prims_max", _summaryPrims, "0");
		Add(line, "mem_mb_max", _peakStaticMb, "0.0");
		Add(line, "vram_mb_max", _peakVideoMb, "0.0");
		Add(line, "nodes_max", _peakNodes, "0");
		Emit(line.ToString());
	}

	/// <summary>Рядок — у лог, а з --perf-file ще й у файл (одразу на диск: гру на телефоні часто просто закривають).</summary>
	private void Emit(string line)
	{
		GD.Print(line);
		if (_file is null)
			return;
		_file.StoreLine(line);
		_file.Flush();
	}

	private static void Add(StringBuilder line, string key, double value, string format) =>
		line.Append(' ').Append(key).Append('=').Append(value.ToString(format, Inv));

	private static void Add(StringBuilder line, string key, string value) =>
		line.Append(' ').Append(key).Append('=').Append(value.Replace(' ', '_'));

	/// <summary>Перший у черзі обробки кадру: звідси рахується час скриптів до самого монітора (останнього).</summary>
	private sealed partial class StartMarker : Node
	{
		private PerfMonitor _owner = null!;

		public override void _Ready()
		{
			_owner = GetParent<PerfMonitor>();
			ProcessMode = ProcessModeEnum.Always;
			ProcessPriority = int.MinValue;
			ProcessPhysicsPriority = int.MinValue;
		}

		public override void _Process(double delta) => _owner._logicStartUsec = Time.GetTicksUsec();

		public override void _PhysicsProcess(double delta) => _owner._physicsStartUsec = Time.GetTicksUsec();
	}

	private static readonly string[] CountKeys =
		{ "units", "walkers", "buildings", "skeletons", "anim_players", "meshes", "multimeshes", "label3d", "particles", "lights" };

	private void CountExisting(Node node)
	{
		Count(node, 1);
		foreach (var child in node.GetChildren())
			CountExisting(child);
	}

	private void Count(Node node, int sign)
	{
		string? key = node switch
		{
			Unit => "units",
			Walker => "walkers",
			Building => "buildings",
			Skeleton3D => "skeletons",
			AnimationPlayer => "anim_players",
			MeshInstance3D => "meshes",
			MultiMeshInstance3D => "multimeshes",
			Label3D => "label3d",
			GpuParticles3D or CpuParticles3D => "particles",
			Light3D => "lights",
			_ => null,
		};
		if (key is not null)
			_counts[key] = _counts.GetValueOrDefault(key) + sign;
		// Після того, як гра налаштує вузол у тому ж кадрі.
		if (sign > 0 && _off.Count > 0)
			Callable.From(() => SwitchOff(node)).CallDeferred();
		// Після _Ready камери: на телефоні вона сама множить відстань на 0,6.
		if (sign > 0 && _cameraDistance > 0 && node is Camera.StrategyCamera camera)
			Callable.From(() => camera.Distance = _cameraDistance).CallDeferred();
	}

	private void SwitchOff(Node node)
	{
		if (!IsInstanceValid(node))
			return;
		switch (node)
		{
			case Light3D light when _off.Contains("shadows"):
				light.ShadowEnabled = false;
				break;
			case WorldEnvironment { Environment: { } environment } when _off.Contains("fog"):
				environment.FogEnabled = false;
				break;
			case MultiMeshInstance3D multiMesh when _off.Contains("multimesh"):
				multiMesh.Visible = false;
				break;
			case MultiMeshInstance3D multiMesh when _off.Contains("mm_shadows"):
				multiMesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
				break;
			case MeshInstance3D { Skin: not null } skinned when _off.Contains("skinned"):
				skinned.Visible = false;
				break;
			case MeshInstance3D { MaterialOverride: ShaderMaterial } shaded when _off.Contains("shaders"):
				shaded.MaterialOverride = _plainMaterial ??= new StandardMaterial3D { AlbedoColor = new Color(0.4f, 0.55f, 0.3f) };
				break;
			case AnimationPlayer player when _off.Contains("anim"):
				player.Active = false;
				break;
			case Label3D label when _off.Contains("label3d"):
				label.Visible = false;
				break;
		}
	}
}
