using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Меню будівництва, як у референсі: одна смуга карток знизу екрана, без розділів, гортається пальцем.
/// У картці — мініатюра, назва й ціна («6» — вистачає, «1/6» червоним — бракує). Над смугою — що дає
/// вибрана будівля, скільки їх уже є, і кнопка-значок ✓ «будувати» (без підпису). Хрестика немає: смугу закриває
/// тап повз неї (ColonyControls), «Назад» чи Esc. Будівель, яких зараз не можна ставити (наука, ліміт, заборона місії),
/// у смузі немає. Місце обирають потім: привид будівлі тягнуть пальцем і ставлять ✓.
/// </summary>
public partial class BuildPicker : CartouchePanel
{
	private const float RefreshSeconds = 0.5f;
	private const float CardWidth = 132f;
	private const float PreviewHeight = 78f;
	private const float CostIcon = 22f;
	/// <summary>Два рядки ціни (значок 22 + підпис 15 пт).</summary>
	private const float CostRowsHeight = 48f;
	private const float BuildButtonWidth = 76f;
	/// <summary>Палець зсунувся більше — це прокрутка смуги, а не вибір картки.</summary>
	private const float TapSlop = 14f;
	private static readonly Color CardBack = new(0.16f, 0.09f, 0.05f, 0.9f);
	private static readonly Color Muted = new(0.85f, 0.85f, 0.75f);

	// Остання вибрана будівля пам'ятається між відкриттями — зручно ставити кілька однакових.
	// Статичне свідомо: це пам'ять інтерфейсу, а не стан гри; зниклої зі смуги просто не знайдеться.
	private static string? _lastId;

	private readonly Colony _colony;
	private readonly string? _requested;
	private readonly Action<BuildingDef> _start;
	private readonly List<BuildingDef> _buildings = new();
	private readonly List<PanelContainer> _cards = new();
	private readonly List<HFlowContainer> _costs = new();
	/// <summary>Що показано в ціні кожної картки — перебудовуємо, лише коли змінилось.</summary>
	private readonly List<string> _costShown = new();
	private readonly List<BuildingPreview> _previews = new();
	/// <summary>
	/// Картки, чиїм мініатюрам ще не дали модель: по одній за кадр, від вибраної картки в обидва боки (її й сусідок
	/// видно першими). Усі за один кадр — це десятки моделей, що вперше вантажаться з диска (на телефоні їх наперед не
	/// вантажать): меню відкривалось би із завмиранням, а під сітки й текстури, передані у відеопам'ять за один кадр,
	/// рушій розширює свої проміжні буфери передавання (staging) і вже ніколи їх не зменшує — це ~30 МБ відеопам'яті
	/// на всю решту гри (__docs/architecture/ui.md, «Меню будівництва»).
	/// </summary>
	private readonly Queue<int> _unshown = new();
	/// <summary>Чому порадниця не змогла відкрити свою будівлю — замість «Збудовано…», доки гравець не вибере іншу.</summary>
	private string? _note;
	private int _index = -1;
	private RealTimer _refresh;
	private Vector2? _pressAt;

	private Label _name = null!;
	private HBoxContainer _starsHolder = null!;
	private HBoxContainer _summary = null!;
	private Label _status = null!;
	private Button _build = null!;
	private ScrollContainer _scroll = null!;

	/// <summary>Смуга будівель, які зараз можна ставити в цьому місті.</summary>
	/// <param name="colony">Місто.</param>
	/// <param name="select">Одразу вибрати цю будівлю (порадниця); null — ту, що минулого разу.</param>
	/// <param name="start">Натиснули ✓ — почати ставити цю будівлю.</param>
	public BuildPicker(Colony colony, string? select, Action<BuildingDef> start) : base("build")
	{
		_colony = colony;
		_requested = select;
		_start = start;
		// Спершу базові (build_first: хата, лісоруб, рибальня…), далі — як розділи в economy.json (місто, їжа,
		// сировина…), але однією смугою: новачок знаходить лісоруба, не гортаючи повз школу й ринок.
		var order = colony.Balance.Categories.Select(c => c.Id).ToList();
		var first = colony.Balance.BuildFirst;
		_buildings.AddRange(colony.Balance.Buildings
			.Where(b => !b.RoyalOnly && b.Id != BuildingIds.GuildHall && colony.IsAvailable(b, out _))
			.OrderBy(b => first.Contains(b.Id) ? first.IndexOf(b.Id) : first.Count + order.IndexOf(b.Category)));
	}

	/// <summary>Для Godot (гаряче перезавантаження скриптів); у грі не використовується.</summary>
	public BuildPicker() : base("build")
	{
		_colony = null!;
		_start = _ => { };
	}

	public BuildingDef? Current => _index >= 0 && _index < _buildings.Count ? _buildings[_index] : null;

	public override void _Ready()
	{
		base._Ready();

		// Верхній рядок: назва й зірки · що дає · скільки збудовано · ✓ (будувати; лише значок, без підпису).
		var info = Widgets.Row(12);
		info.MouseFilter = MouseFilterEnum.Pass;
		Content.AddChild(info);
		var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
		titles.AddThemeConstantOverride("separation", 0);
		info.AddChild(titles);
		_name = new Label { ThemeTypeVariation = "Heading" };
		titles.AddChild(_name);
		_starsHolder = Widgets.Row(0);
		titles.AddChild(_starsHolder);
		_summary = Widgets.Row(4);
		_summary.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_summary.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		info.AddChild(_summary);
		_status = new Label { VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkCenter };
		_status.AddThemeFontSizeOverride("font_size", 15);
		_status.AddThemeColorOverride("font_color", Muted);
		info.AddChild(_status);
		_build = Widgets.IconButton("confirm", "", Build);
		_build.CustomMinimumSize = new Vector2(BuildButtonWidth, Widgets.ButtonSize);
		_build.TooltipText = Text.Tr("Будувати");
		foreach (string state in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color" })
			_build.AddThemeColorOverride(state, Widgets.Gold);
		info.AddChild(_build);

		// Смуга карток: гортається пальцем (картки пропускають дотик далі, до прокрутки).
		_scroll = new ScrollContainer
		{
			HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
			VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
			ScrollDeadzone = (int)TapSlop,
		};
		Content.AddChild(_scroll);
		var strip = Widgets.Row(8);
		strip.MouseFilter = MouseFilterEnum.Pass;
		_scroll.AddChild(strip);
		for (int i = 0; i < _buildings.Count; i++)
			strip.AddChild(MakeCard(i));

		if (_buildings.Count == 0)
		{
			var empty = new Label { Text = Text.Tr("Зараз нічого не можна збудувати: покращте Ратушу або розвивайте науку"), CustomMinimumSize = new Vector2(0, PreviewHeight) };
			empty.AddThemeColorOverride("font_color", Muted);
			strip.AddChild(empty);
		}

		int requested = _buildings.FindIndex(b => b.Id == (_requested ?? _lastId));
		// Порадниця просила будівлю, якої зараз не можна ставити, — кажемо чому.
		if (_requested is not null && requested < 0 && _colony.Balance.Buildings.FirstOrDefault(b => b.Id == _requested) is { } wanted
			&& !_colony.IsAvailable(wanted, out string why))
			_note = $"{wanted.Name}: {why}";
		Select(requested >= 0 ? requested : _buildings.Count > 0 ? 0 : -1, keepNote: true);
		int first = Math.Max(_index, 0);
		foreach (int card in Enumerable.Range(0, _previews.Count).OrderBy(i => Math.Abs(i - first)))
			_unshown.Enqueue(card);
	}

	public override void _Process(double delta)
	{
		// Мініатюри — по одній за кадр (_unshown).
		if (_unshown.TryDequeue(out int next))
			_previews[next].Show(_buildings[next], 1);
		// Ресурси й ліміти змінюються самі (працівники несуть товар) — оновлюємо ціни й кнопку.
		if (!_refresh.Tick(delta, RefreshSeconds))
			return;
		Refresh();
	}

	private PanelContainer MakeCard(int index)
	{
		var def = _buildings[index];
		var card = new PanelContainer { CustomMinimumSize = new Vector2(CardWidth, 0), MouseFilter = MouseFilterEnum.Pass };
		card.AddThemeStyleboxOverride("panel", CardStyle(false));
		var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		box.AddThemeConstantOverride("separation", 2);
		card.AddChild(box);
		var preview = new BuildingPreview { CustomMinimumSize = new Vector2(CardWidth - 12, PreviewHeight) };
		box.AddChild(preview);
		_previews.Add(preview);
		var name = new Label
		{
			Text = def.Name,
			HorizontalAlignment = HorizontalAlignment.Center,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			CustomMinimumSize = new Vector2(CardWidth - 12, 0),
			MouseFilter = MouseFilterEnum.Ignore,
		};
		name.AddThemeFontSizeOverride("font_size", 15);
		box.AddChild(name);
		// Багато складників — переносяться в другий рядок, а картка лишається тієї ж ширини.
		// Місце на два рядки — в кожній картці: тоді всі картки й смуга однакової висоти, хоч яка будівля
		// вибрана й хоч як міняється «є/треба», і нічого в смузі не перескакує (школа — єдина з чотирма складниками).
		var costs = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(CardWidth - 12, CostRowsHeight) };
		costs.AddThemeConstantOverride("h_separation", 6);
		box.AddChild(costs);
		_costs.Add(costs);
		_costShown.Add("");
		_cards.Add(card);

		// Вибір — на відпускання й лише без зсуву пальця: зсув гортає смугу.
		card.GuiInput += @event =>
		{
			if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click)
				return;
			if (click.Pressed)
				_pressAt = click.GlobalPosition;
			else if (_pressAt is { } start && start.DistanceTo(click.GlobalPosition) <= TapSlop)
				Select(index);
		};
		return card;
	}

	/// <summary>Ціна в картці: значок і число; бракує — «є/треба» червоним.</summary>
	private void FillCosts(int index)
	{
		var def = _buildings[index];
		var costs = def.Levels[0].Costs;
		// Лише поки бракує: «1/6» міняється, а «6» стоїть, хоч на складі й прибуває.
		string shown = string.Join(",", costs.Select(kv => Math.Min(_colony.Stock.Get(kv.Key), kv.Value)));
		if (shown == _costShown[index] && _costs[index].GetChildCount() > 0)
			return;
		_costShown[index] = shown;
		var row = _costs[index];
		foreach (var child in row.GetChildren())
		{
			row.RemoveChild(child);
			child.QueueFree();
		}
		if (costs.Count == 0)
		{
			row.AddChild(new Label { Text = Text.Tr("безкоштовно") });
			return;
		}
		var culture = System.Globalization.CultureInfo.CurrentCulture;
		foreach (var (resource, need) in costs)
		{
			int have = _colony.Stock.Get(resource);
			var item = Widgets.Row(1);
			item.AddChild(Icons.Make(Icons.IdOf(resource), CostIcon, ResourceInfo.DisplayColor(resource).Lightened(0.6f)));
			var label = new Label { Text = have < need ? $"{Math.Max(0, have).ToString(culture)}/{need.ToString(culture)}" : need.ToString(culture) };
			label.AddThemeFontSizeOverride("font_size", 15);
			if (have < need)
				label.AddThemeColorOverride("font_color", Widgets.Lacking.Lightened(0.3f));
			item.AddChild(label);
			row.AddChild(item);
		}
	}

	private static StyleBoxFlat CardStyle(bool selected)
	{
		var style = new StyleBoxFlat
		{
			BgColor = selected ? CardBack.Lightened(0.12f) : CardBack,
			BorderColor = selected ? Widgets.Gold : new Color(0.55f, 0.4f, 0.22f),
			ContentMarginLeft = 6,
			ContentMarginRight = 6,
			ContentMarginTop = 4,
			ContentMarginBottom = 4,
		};
		style.SetBorderWidthAll(selected ? 3 : 1);
		style.SetCornerRadiusAll(8);
		return style;
	}

	private void Select(int index, bool keepNote = false)
	{
		if (!keepNote)
			_note = null;
		if (_index >= 0 && _index < _cards.Count)
			_cards[_index].AddThemeStyleboxOverride("panel", CardStyle(false));
		_index = index;
		var def = Current;
		foreach (var child in _starsHolder.GetChildren())
			child.QueueFree();
		foreach (var child in _summary.GetChildren())
			child.QueueFree();
		if (def is null)
		{
			_name.Text = Text.Tr("Будівництво");
			Refresh();
			return;
		}

		_lastId = def.Id;
		_cards[index].AddThemeStyleboxOverride("panel", CardStyle(true));
		_name.Text = def.Name;
		_starsHolder.AddChild(Widgets.Stars(1, def.Levels.Count));
		_summary.AddChild(Recipes.Summary(def, def.Levels[0], _colony.Balance.Military, 300));
		// Вибрана картка має бути видно — після розкладки, коли відомі розміри.
		var card = _cards[index];
		Callable.From(() =>
		{
			if (IsInstanceValid(card))
				_scroll.EnsureControlVisible(card);
		}).CallDeferred();
		Refresh();
	}

	private void Refresh()
	{
		for (int i = 0; i < _buildings.Count; i++)
			FillCosts(i);
		var def = Current;
		_build.Disabled = def is null || !_colony.CanStartPlacing(def);
		_status.Text = _note ?? (def is null ? ""
			: _colony.MaxCountOf(def) is { } max ? Text.Tr("Збудовано {0} з {1}", _colony.CountOf(def), max)
			: Text.Tr("Збудовано {0}", _colony.CountOf(def)));
	}

	private void Build()
	{
		if (Current is { } def && _colony.CanStartPlacing(def))
			_start(def);
	}
}
