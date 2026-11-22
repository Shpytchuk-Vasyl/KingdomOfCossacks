using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>Крок навчання: текст і що має статися, щоб він закрився сам.</summary>
public sealed class AdvisorStepDef
{
	private readonly string _text = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Text { get => KingdomOfCossacks.Text.Tr(_text); init => _text = value; }
	/// <summary>Ціль, як у місіях (build, townies…); виконано — крок закривається.</summary>
	public GoalDef? Done { get; init; }
	/// <summary>Подія інтерфейсу чи бою: action_menu, building_panel, book, attack, control.</summary>
	public string? Event { get; init; }
	/// <summary>Id будівлі: кнопка «Показати» відкриває меню будівництва одразу на ній.</summary>
	public string? Build { get; init; }
	/// <summary>
	/// Id будівлі: кнопка «Показати» веде камеру до нашої такої будівлі й відкриває її панель — щоб покращити
	/// (наприклад, «торкніться Каменоломні й натисніть зірку»).
	/// </summary>
	public string? Select { get; init; }
	/// <summary>Крок чекає мовчки, доки це не виконано («наука 1-го рівня» — і тоді Ганна підказує, що покращити).</summary>
	public GoalDef? After { get; init; }
}

/// <summary>Підказка до ситуації: when — умова в коді (Advisor.Conditions).</summary>
public sealed class AdvisorTipDef
{
	public string When { get; init; } = "";
	private readonly string _text = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Text { get => KingdomOfCossacks.Text.Tr(_text); init => _text = value; }
	/// <summary>Id будівлі: кнопка «Показати» відкриває меню будівництва одразу на ній («нема де жити» → хата).</summary>
	public string? Build { get; init; }
	/// <summary>Скільки ігрових секунд умова має триматися, перш ніж підказка з'явиться (типово 15; 0 — одразу, як замкнений частокіл).</summary>
	public float Hold { get; init; } = Advisor.TipHoldSeconds;
	/// <summary>Показувати щоразу, коли умова виникає знову (типово — раз за гру).</summary>
	public bool Repeat { get; init; }
}

public sealed class AdvisorDef : DataFile
{
	public const string DefaultPath = "res://data/advisor/advisor.json";
	public static readonly string[] Events = { "action_menu", "building_panel", "book", "attack", "control" };

	private readonly string _name = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Name { get => KingdomOfCossacks.Text.Tr(_name); init => _name = value; }
	/// <summary>Навчання за id регіону кампанії.</summary>
	public Dictionary<string, List<AdvisorStepDef>> Missions { get; init; } = new();
	public List<AdvisorTipDef> Tips { get; init; } = new();

	public static AdvisorDef Load(string path = DefaultPath) => DataJson.Parse<AdvisorDef>(DataJson.ReadText(path), "порадниця");
}

/// <summary>
/// Порадниця — Сотничиха Ганна: портрет і бульбашка в лівому нижньому куті. У перших місіях веде
/// крок за кроком (крок закривається сам, щойно гравець зробив, що треба), а в будь-якій грі
/// раз підказує, коли щось пішло не так (безхатні, страйк, повний склад…).
/// Згорнута — лише портрет; тап по ньому розгортає. Кнопка «Показати»: з build — меню будівництва одразу
/// на потрібній будівлі, з select — камера до нашої будівлі і її панель.
/// </summary>
public partial class Advisor : HBoxContainer
{
	/// <summary>Портрет Ганни — єдине місце, де вказано файл: нову картинку підключати тут.</summary>
	public const string PortraitPath = "res://assets/advisor/sotnychykha.png";

	/// <summary>Підказка спрацьовує, лише якщо умова тримається стільки ігрових секунд: не смикаємо через мить (підказка може задати своє — hold).</summary>
	public const float TipHoldSeconds = 15f;
	/// <summary>Перевірка раз на стільки ігрових секунд: delta в _Process Godot уже помножив на швидкість гри.</summary>
	internal const float CheckInterval = 0.25f;
	private const float PortraitSize = 84f;
	private const float BubbleWidth = 360f;

	/// <summary>
	/// Вмикається й вимикається в налаштуваннях (Settings.AdvisorEnabled, зберігається між запусками); в автотестах —
	/// вимкнена, хіба що з --advisor: тоді бот грає, а Ганна веде, і в лозі видно, коли яка репліка («[порадниця] …»).
	/// Статичне свідомо: це вибір гравця, а не стан місії.
	/// </summary>
	public static bool Enabled => !AutoTest && Settings.AdvisorEnabled;

	private static readonly bool AutoTest = CommandLine.Has("--autotest") && !CommandLine.Has("--advisor");

	public static readonly IReadOnlyDictionary<string, Func<Colony, bool>> Conditions = new Dictionary<string, Func<Colony, bool>>
	{
		["homeless"] = c => c.GuildHall is not null && c.Townies.Any(t => t.Home is null),
		["unhappy"] = c => c.Happiness < 50,
		["storage_full"] = c => c.Buildings.Any(b => b.Warning == BuildingWarning.StorageFull),
		["no_well"] = c => c.Buildings.Any(b => b.Warning == BuildingWarning.NoWell),
		["merchant"] = c => c.Merchant.IsPresent,
		["stalled"] = c => c.HasStalledSites,
		["attacked"] = c => c.Battlefield.Fights.Any(f => f.AttackerTeam == Team.Royals),
		// Частокіл замкнувся — жителі чи будівлі по той бік стіни від Ратуші. Рахує Colony лише тоді, коли стіна стає
		// чи падає, а не щокадру.
		["enclosed"] = c => c.WallEnclosed,
		// Курінь навчив першого характерника — пояснити, що він уміє.
		["kharakternyk"] = c => c.Battlefield.AllUnits.Any(u => u.Team == c.Team && u.Stats.TypeId == UnitIds.Kharakternyk),
		// Кобзар у бою вперше підсилив наших воїнів — пояснити, що означає золотий значок кобзаря біля їхніх смужок.
		["kobzar_support"] = c => c.Battlefield.AllUnits.Any(u => u.Team == c.Team && u.Inspired),
		// Їжі на всіх не вистачає: однієї харчової будівлі замало — підказати, яку поставити.
		["hungry_no_fish"] = c => c.IsHungry && HasOwn(c, BuildingIds.Farm) && !HasOwn(c, BuildingIds.FishingHut),
		["hungry_no_farm"] = c => c.IsHungry && !HasOwn(c, BuildingIds.Farm),
		["hungry"] = c => c.IsHungry && HasOwn(c, BuildingIds.Farm) && HasOwn(c, BuildingIds.FishingHut),
		// Їдять одне й те саме — лише з правилом різноманітності (happiness.monotonous_meal; зараз вимкнене).
		["one_food_no_farm"] = c => c.HasMonotonousMeals && !HasOwn(c, BuildingIds.Farm),
		["one_food_no_fish"] = c => c.HasMonotonousMeals && !HasOwn(c, BuildingIds.FishingHut),
		["one_food"] = c => c.HasMonotonousMeals && HasOwn(c, BuildingIds.Farm) && HasOwn(c, BuildingIds.FishingHut),
	};

	private static bool HasOwn(Colony colony, string id) =>
		colony.Buildings.Any(b => b.Faction == colony.Team && b.Def.Id == id);

	private readonly Colony _colony;
	private readonly Action<string> _openBuild;
	private readonly AdvisorDef _def;
	private readonly List<AdvisorStepDef> _steps;
	private readonly HashSet<string> _shownTips = new();
	private readonly Dictionary<string, float> _holding = new();
	private int _step;
	/// <summary>Поточний крок чекає своєї умови after (мовчки; тим часом можуть бути підказки до ситуації).</summary>
	private bool _waiting;
	private AdvisorTipDef? _tip;
	private bool _collapsed;
	private float _check;

	private PanelContainer _bubble = null!;
	private Label _text = null!;
	private Button _show = null!;
	private Button _next = null!;
	private Button _hide = null!;

	/// <summary>Порадниця цього міста; навчання — за регіоном поточної місії.</summary>
	/// <param name="colony">Місто.</param>
	/// <param name="openBuild">Відкрити меню будівництва на будівлі з цим id (кнопка «Показати»).</param>
	public Advisor(Colony colony, Action<string> openBuild)
	{
		_colony = colony;
		_openBuild = openBuild;
		_def = AdvisorDef.Load();
		_steps = GameSession.Instance.Region is { } region ? _def.Missions.GetValueOrDefault(region.Id, new()) : new();
	}

	/// <summary>Для тестів: свої кроки навчання замість кроків поточної місії.</summary>
	internal Advisor(Colony colony, Action<string> openBuild, List<AdvisorStepDef> steps) : this(colony, openBuild) => _steps = steps;

	/// <summary>Для тестів: свої кроки й лише ці підказки до ситуації (без імені порадниці).</summary>
	internal Advisor(Colony colony, Action<string> openBuild, List<AdvisorStepDef> steps, List<AdvisorTipDef> tips) : this(colony, openBuild, steps) =>
		_def = new AdvisorDef { Tips = tips };

	/// <summary>Для Godot (гаряче перезавантаження скриптів); у грі не використовується.</summary>
	public Advisor()
	{
		_colony = null!;
		_openBuild = _ => { };
		_def = new AdvisorDef();
		_steps = new();
	}

	private AdvisorStepDef? CurrentStep => _step < _steps.Count ? _steps[_step] : null;

	public override void _Ready()
	{
		AddThemeConstantOverride("separation", 6);
		// Портрет — завжди біля лівого краю: коли бульбашка згорнута, рамка лишається тієї ж ширини, і з End
		// портрет з'їжджав би праворуч.
		Alignment = AlignmentMode.Begin;

		var portrait = new Button
		{
			Icon = GD.Load<Texture2D>(PortraitPath),
			ExpandIcon = true,
			Flat = true,
			CustomMinimumSize = new Vector2(PortraitSize, PortraitSize),
			FocusMode = FocusModeEnum.None,
			SizeFlagsVertical = SizeFlags.ShrinkEnd,
		};
		portrait.AddThemeConstantOverride("icon_max_width", (int)PortraitSize);
		// Без рамки й відступів кнопки з теми — інакше вони з'їдають третину портрета.
		foreach (string state in new[] { "normal", "hover", "pressed", "focus", "hover_pressed" })
			portrait.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
		portrait.Pressed += () => SetCollapsed(!_collapsed);
		AddChild(portrait);

		_bubble = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkEnd };
		AddChild(_bubble);
		var box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 4);
		_bubble.AddChild(box);
		box.AddChild(new Label { Text = _def.Name, ThemeTypeVariation = "Caption" });
		_text = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(BubbleWidth, 0) };
		_text.AddThemeFontSizeOverride("font_size", 16);
		box.AddChild(_text);
		var buttons = new HBoxContainer { Alignment = AlignmentMode.End };
		buttons.AddThemeConstantOverride("separation", 8);
		box.AddChild(buttons);
		_hide = new Button { Text = Text.Tr("Згорнути"), CustomMinimumSize = new Vector2(0, 44), FocusMode = FocusModeEnum.None };
		_hide.Pressed += () => SetCollapsed(true);
		buttons.AddChild(_hide);
		// «Показати»: Ганна не лише каже, а й веде — відкриває будівництво на потрібній будівлі.
		_show = new Button
		{
			Text = Text.Tr("Показати"),
			Icon = Icons.Get("build"),
			ExpandIcon = false,
			CustomMinimumSize = new Vector2(0, 44),
			FocusMode = FocusModeEnum.None,
		};
		_show.AddThemeConstantOverride("icon_max_width", 26);
		_show.Modulate = Widgets.Gold;
		_show.Pressed += ShowBuilding;
		buttons.AddChild(_show);
		_next = new Button { CustomMinimumSize = new Vector2(120, 44), FocusMode = FocusModeEnum.None };
		_next.Pressed += Next;
		buttons.AddChild(_next);

		ShowStep();
	}

	public override void _Process(double delta)
	{
		Visible = Enabled && _text.Text != "";
		if (!Enabled)
			return;

		_check -= (float)delta;
		if (_check > 0)
			return;
		_check = CheckInterval;
		Tick();
	}

	/// <summary>Що зараз у бульбашці (для тестів).</summary>
	internal string ShownText => _text.Text;

	/// <summary>
	/// Одна перевірка (раз на CheckInterval ігрових секунд): крок дочекався чи виконаний, а коли кроків немає
	/// чи крок ще чекає своєї умови — підказки до ситуації.
	/// </summary>
	internal void Tick()
	{
		// Крок чекає своєї умови: настала — Ганна говорить; ні — тим часом підказки до ситуації.
		if (_tip is null && _waiting)
		{
			ShowStep();
			if (_waiting)
				CheckTips(CheckInterval);
			return;
		}

		if (_tip is null && CurrentStep is { } step && IsDone(step))
		{
			Advance();
			return;
		}

		if (_tip is null && CurrentStep is null)
			CheckTips(CheckInterval);
	}

	/// <summary>Де гравець у навчанні й які підказки вже бачив — для збереження місії.</summary>
	public AdvisorSave Progress() => new() { Step = _step, ShownTips = _shownTips.Order(StringComparer.Ordinal).ToList() };

	public void Restore(AdvisorSave save)
	{
		_step = Math.Clamp(save.Step, 0, _steps.Count);
		_shownTips.UnionWith(save.ShownTips);
		ShowStep();
	}

	/// <summary>Поточний крок навчання — або тиша, якщо він ще чекає своєї умови (after).</summary>
	private void ShowStep()
	{
		bool waiting = CurrentStep is { After: { } after } && !after.Evaluate(_colony).Done;
		// Поки чекає — бульбашку не чіпаємо щочверть секунди: лише коли крок став чи перестав чекати.
		if (waiting && _waiting && _text.Text == "")
			return;
		_waiting = waiting;
		Show(waiting ? null : CurrentStep?.Text);
	}

	/// <summary>Подія інтерфейсу (відкрили меню дій, книгу, панель будівлі) — може закрити поточний крок.</summary>
	public void Notify(string eventName)
	{
		if (_tip is null && CurrentStep?.Event == eventName)
			Advance();
	}

	private bool IsDone(AdvisorStepDef step) => step.Event switch
	{
		"attack" => _colony.Battlefield.Fights.Any(f => f.AttackerTeam == _colony.Team),
		"control" => _colony.Battlefield.LocalControl.Controlled is not null,
		_ => step.Done?.Evaluate(_colony).Done ?? false,
	};

	/// <summary>
	/// Підказки до ситуації. elapsed — ігрові секунди від попередньої перевірки: швидкість гри в них уже врахована,
	/// тож hold рахується в ігрових секундах рівно раз, хоч на ×1, хоч на ×3.
	/// </summary>
	private void CheckTips(float elapsed)
	{
		foreach (var tip in _def.Tips)
		{
			bool holds = Conditions.TryGetValue(tip.When, out var condition) && condition(_colony);
			// Підказка «щоразу» (repeat) знову дозволена, щойно умова зникла: замкнув частокіл ще раз — Ганна скаже ще раз.
			if (!holds && tip.Repeat)
				_shownTips.Remove(tip.When);
			if (_shownTips.Contains(tip.When))
				continue;
			_holding[tip.When] = holds ? _holding.GetValueOrDefault(tip.When) + elapsed : 0;
			if (!holds || _holding[tip.When] < tip.Hold)
				continue;
			_shownTips.Add(tip.When);
			_tip = tip;
			Show(tip.Text);
			return;
		}
	}

	private void Advance()
	{
		_step++;
		ShowStep();
	}

	/// <summary>Кнопка «Далі» / «Зрозуміло» / «Добре».</summary>
	internal void Next()
	{
		if (_tip is not null)
		{
			_tip = null;
			ShowStep();
		}
		else if (CurrentStep is { Done: null, Event: null })
		{
			Advance();
		}
		else
		{
			SetCollapsed(true);
		}
	}

	/// <summary>Будівля, яку пропонує показати те, що зараз у бульбашці (підказка чи крок навчання).</summary>
	private string? ShownBuild => _tip is not null ? _tip.Build : CurrentStep?.Build;

	/// <summary>Наша будівля, до якої веде «Показати» кроку з select: спершу та, що вже може покращитися; її поки немає — null.</summary>
	private Building? ShownSelect => _tip is null && CurrentStep?.Select is { } id
		? _colony.Buildings.Where(b => b.Faction == _colony.Team && b.Def.Id == id)
			.OrderByDescending(b => _colony.CanUpgrade(b, out _)).FirstOrDefault()
		: null;

	/// <summary>
	/// «Показати»: меню будівництва на потрібній будівлі (build) або камера до нашої будівлі з її панеллю (select);
	/// підказку прочитано, крок навчання лишається, доки не виконано.
	/// </summary>
	internal void ShowBuilding()
	{
		var select = ShownSelect;
		if (select is null && ShownBuild is null)
			return;
		string? build = ShownBuild;
		if (_tip is not null)
		{
			_tip = null;
			ShowStep();
		}
		SetCollapsed(true);
		if (select is not null)
		{
			_colony.Camera.Target = select.GlobalPosition;
			_colony.Controls?.Select(select);
		}
		else
		{
			_openBuild(build!);
		}
	}

	private void Show(string? text)
	{
		_text.Text = text ?? "";
		bool waits = _tip is null && CurrentStep is { } step && (step.Done is not null || step.Event is not null);
		// Крок чекає на дію гравця — досить «Добре» (згорнути); інакше «Далі» / «Зрозуміло» і окремо «Згорнути».
		_next.Text = waits ? Text.Tr("Добре") : _tip is not null ? Text.Tr("Зрозуміло") : Text.Tr("Далі");
		_hide.Visible = !waits;
		_show.Visible = text is not null && (ShownBuild is not null || ShownSelect is not null);
		if (text is not null)
		{
			GD.Print($"[порадниця] {text}");
			SetCollapsed(false);
		}
	}

	private void SetCollapsed(bool collapsed)
	{
		_collapsed = collapsed;
		_bubble.Visible = !collapsed;
	}
}
