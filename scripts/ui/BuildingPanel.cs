using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Панель будівлі, як у референсі: герб (що будівля робить) і зірки рівня, під ними — усе головне
/// одним стовпчиком (робота, місто, склад, напад), а «?» у правому куті — що будівля робить (рецепт).
/// Внизу «знести · зірка (покращення) · готово». Без стрілок і сторінок: гортати нічого не треба.
/// Вміст перебудовується лише коли змінився його стан: так кнопки не зникають між натиском і відпусканням.
/// </summary>
public partial class BuildingPanel : CartouchePanel
{
	private const float RefreshSeconds = 0.25f;
	private const float BodyWidth = 400f;
	/// <summary>Ратуша й склади — ширина книги міста: там ті самі сторінки «Настрій» і «Склад».</summary>
	private const float WideBodyWidth = 680f;
	/// <summary>Герб, заголовок, нижні кнопки й відступи — те, що не прокручується.</summary>
	private const float ChromeHeight = 230f;
	private const float SmallButtonSize = 48f;
	private static readonly Color WorkerColor = new(0.45f, 0.8f, 0.35f);
	private static readonly Color ResidentColor = new(0.95f, 0.75f, 0.35f);
	private static readonly Color SoldierColor = new(0.4f, 0.55f, 0.95f);
	private static readonly Color Muted = new(0.85f, 0.85f, 0.75f);

	private readonly Colony _colony;
	private readonly Building _building;
	private readonly Action _close;
	/// <summary>Головне про будівлю — показується одразу, розділ за розділом.</summary>
	private readonly List<Section> _sections = new();
	private readonly Dictionary<string, int> _send = new();
	/// <summary>Чайки, яких гравець не посилає (рядок «Чайка «…»: 0 з 1»); решта вільних іде.</summary>
	private readonly HashSet<Unit> _keepChaikas = new();
	private string _signature = "";
	private RealTimer _refresh;
	private bool _confirmDemolish;

	private VBoxContainer _body = null!;
	private Label _title = null!;
	private Label _notice = null!;
	private HBoxContainer _starsHolder = null!;
	private Button _demolish = null!;
	private Button _help = null!;
	private Button _upgrade = null!;
	private ScrollContainer _scroll = null!;
	private Section? _recipe;
	private Section? _upgradeSection;
	private View _view;

	private sealed record Section(string Name, Action<VBoxContainer> Build, Func<string> Signature);

	/// <summary>Що зараз у панелі: головне, «що робить» (кнопка «?») чи покращення (зірка).</summary>
	private enum View
	{
		Main,
		Recipe,
		Upgrade,
	}

	public BuildingPanel(Colony colony, Building building, Action close) : base(CrestOf(building, colony.Balance.Military))
	{
		_colony = colony;
		_building = building;
		_close = close;
	}

	/// <summary>Для Godot (гаряче перезавантаження скриптів); у грі не використовується.</summary>
	public BuildingPanel() : base(null)
	{
		_colony = null!;
		_building = null!;
		_close = () => { };
	}

	public Building Building => _building;

	/// <summary>Назви розділів, що зараз у панелі (для тестів).</summary>
	internal IEnumerable<string> SectionNames => _sections.Select(s => s.Name);

	private float Width => _building.Def.Id == BuildingIds.GuildHall || _building.Def.IsStorage ? WideBodyWidth : BodyWidth;

	/// <summary>Герб: що будівля робить (продукція, воїн, житло) або чия вона.</summary>
	private static string CrestOf(Building building, MilitaryDef military)
	{
		if (building.Faction != Teams.Local && !building.IsStructure)
			return "crown";
		if (building.IsStructure)
			return "fortification";
		var level = building.LevelDef;
		if (level.Productions.FirstOrDefault() is { } production)
			return production.IsUnit ? Icons.IdOfUnit(production.Unit!) : production.IsResearch ? "research" : Icons.IdOf(production.OutputType);
		return building.Def.Id == BuildingIds.GuildHall ? "townies"
			: building.Def.IsWell ? "water"
			: building.Def.IsMarket ? "trade"
			: "house";
	}

	public override void _Ready()
	{
		base._Ready();

		var header = Widgets.Row(6);
		header.MouseFilter = MouseFilterEnum.Pass;
		Content.AddChild(header);
		// Порожнє місце ліворуч на ширину «?» — щоб назва стояла рівно посередині.
		header.AddChild(new Control { CustomMinimumSize = new Vector2(SmallButtonSize, SmallButtonSize), MouseFilter = MouseFilterEnum.Ignore });
		var titles = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		titles.AddThemeConstantOverride("separation", 0);
		header.AddChild(titles);
		_title = new Label { ThemeTypeVariation = "Heading", HorizontalAlignment = HorizontalAlignment.Center };
		titles.AddChild(_title);
		_starsHolder = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		titles.AddChild(_starsHolder);
		_help = SmallButton("?", () => Toggle(View.Recipe));
		_help.TooltipText = Text.Tr("Що робить");
		_help.SizeFlagsVertical = SizeFlags.ShrinkBegin;
		header.AddChild(_help);

		// Попередження «знести?» — лише поки гравець вирішує.
		_notice = new Label { ThemeTypeVariation = "Caption", HorizontalAlignment = HorizontalAlignment.Center, Visible = false };
		_notice.AddThemeColorOverride("font_color", Widgets.Lacking.Lightened(0.25f));
		Content.AddChild(_notice);

		_scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		Content.AddChild(_scroll);
		_body = new VBoxContainer { CustomMinimumSize = new Vector2(Width, 0) };
		_body.AddThemeConstantOverride("separation", 8);
		_scroll.AddChild(_body);
		_body.MinimumSizeChanged += FitScroll;

		var footer = new HBoxContainer();
		footer.AddThemeConstantOverride("separation", 10);
		Content.AddChild(footer);
		_demolish = Widgets.IconButton("demolish", "", Demolish);
		_demolish.TooltipText = Text.Tr("Знести");
		footer.AddChild(_demolish);
		// Зірка без підпису: золота — покращити вже можна.
		_upgrade = Widgets.IconButton("star", "", () => Toggle(View.Upgrade));
		_upgrade.TooltipText = Text.Tr("Покращити");
		footer.AddChild(_upgrade);
		footer.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
		footer.AddChild(Widgets.IconButton("confirm", "", _close));

		BuildSections();
		Rebuild();
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_building) || !_colony.Buildings.Contains(_building))
		{
			_close();
			return;
		}

		if (!_refresh.Tick(delta, RefreshSeconds))
			return;

		// Будівля змінилась (добудували, покращили, захопили) — набір розділів інший.
		string shape = Shape();
		if (shape != _shape)
		{
			BuildSections();
			Rebuild();
			return;
		}
		if (Signature() != _signature)
			Rebuild();
	}

	private string _shape = "";

	/// <summary>Від чого залежить набір розділів.</summary>
	private string Shape() =>
		$"{_building.Faction}|{_building.State}|{_building.Level}|{_building.IsUpgrading}|{_colony.Battlefield.FightAt(_building) is not null}";

	private void BuildSections()
	{
		_shape = Shape();
		_sections.Clear();

		var level = _building.LevelDef;
		bool own = _building.Faction == _colony.Team;
		bool fight = _colony.Battlefield.FightAt(_building) is not null;

		// Б'ються за свою будівлю — спершу захист, хоч би вона ще будувалася чи покращувалась: на майданчик теж нападають,
		// і без цього розділу гравцеві нічим було б послати на нього воїнів.
		if (own && fight && !_building.IsStructure)
			_sections.Add(new Section(Text.Tr("Захист"), BuildSend, SendSignature));

		// Свій майданчик — спершу будівництво, а вже потім «споруда?»: інакше вежа, частокіл і брама, що ще будуються,
		// показували б міцність замість будівельників.
		if (own && _building.State == BuildingState.Construction)
		{
			_sections.Add(new Section(_building.IsUpgrading ? Text.Tr("Покращення йде") : Text.Tr("Будівництво"), BuildConstruction,
				() => $"{Mathf.RoundToInt(_building.Progress * 50)}|{_building.Assigned.Count}|{_colony.Townies.Count(t => t.IsFree)}"));
		}
		else if (_building.IsStructure)
		{
			_sections.Add(new Section(Text.Tr("Споруда"), BuildStructure, () => $"{Mathf.CeilToInt(_building.StructureHp)}"));
		}
		else if (!own)
		{
			_sections.Add(new Section(Text.Tr("Напад"), BuildSend, SendSignature));
		}
		else
		{
			if (_building == _colony.GuildHall)
			{
				_sections.Add(new Section(Text.Tr("Місто"), BuildTown, TownSignature));
				_sections.Add(new Section(Text.Tr("Настрій"), BuildMood, () => MoodPage.Signature(_colony)));
			}
			if (level.Workers > 0 || level.Housing > 0 || level.Garrison > 0)
				_sections.Add(new Section(Text.Tr("Робота"), BuildWork, WorkSignature));
			if (level.Productions.Any(p => p.IsResearch))
				_sections.Add(new Section(Text.Tr("Наука"), BuildResearch, () => $"{_colony.ResearchLevel}|{_colony.ResearchPoints}|{_colony.ResearchCap}"));
			if (_building.Def.IsStorage)
				_sections.Add(new Section(Text.Tr("Склад"), BuildStorage, StorageSignature));
			if (_building.Def.KeptResource is not null)
				_sections.Add(new Section(Text.Tr("Коні"), BuildKept, KeptSignature));
		}

		// «Що робить» — за кнопкою «?»; якщо більше показати нічого, то одразу в панелі.
		bool working = own && !_building.IsStructure && _building.State == BuildingState.Active;
		_recipe = working && (level.Productions.Count > 0 || Recipes.Facts(_building.Def, level).Any())
			? new Section(Text.Tr("Що робить"), BuildRecipe, RecipeSignature)
			: null;
		if (_sections.Count == 0 && _recipe is not null)
		{
			_sections.Add(_recipe);
			_recipe = null;
		}
		_upgradeSection = own && _building.State == BuildingState.Active && _building.NextLevel is not null && !_building.Def.RoyalOnly
			? new Section(Text.Tr("Покращення"), BuildUpgrade, UpgradeSignature)
			: null;
		if (_sections.Count == 0 && _upgradeSection is not null)
		{
			_sections.Add(_upgradeSection);
			_upgradeSection = null;
		}
		if ((_view == View.Recipe && _recipe is null) || (_view == View.Upgrade && _upgradeSection is null))
			_view = View.Main;

		_title.Text = _building.LevelDef.Name;
		foreach (var child in _starsHolder.GetChildren())
			child.QueueFree();
		if (_building.Def.Levels.Count > 1)
			_starsHolder.AddChild(Widgets.Stars(_building.Level, _building.Def.Levels.Count));
		_demolish.Visible = own && _building != _colony.GuildHall;
	}

	/// <summary>Розділи, що зараз у панелі.</summary>
	private IReadOnlyList<Section> Shown => _view switch
	{
		View.Recipe when _recipe is not null => new[] { _recipe },
		View.Upgrade when _upgradeSection is not null => new[] { _upgradeSection },
		_ => _sections,
	};

	private string Signature() => string.Join("#", Shown.Select(s => s.Signature()));

	private void Rebuild()
	{
		var shown = Shown;
		_signature = Signature();
		foreach (var child in _body.GetChildren())
		{
			_body.RemoveChild(child);
			child.QueueFree();
		}
		// Назва розділу — коли їх кілька або відкрито «?» чи зірку (видно, куди привела кнопка).
		bool headings = shown.Count > 1 || _view != View.Main;
		foreach (var section in shown)
		{
			if (headings)
				_body.AddChild(new Label { Text = section.Name, ThemeTypeVariation = "Caption", HorizontalAlignment = HorizontalAlignment.Center });
			section.Build(_body);
		}
		_help.Visible = _recipe is not null;
		_help.Modulate = _view == View.Recipe ? Widgets.Gold : Colors.White;
		_upgrade.Visible = _upgradeSection is not null;
		_upgrade.Modulate = _view == View.Upgrade || (_upgradeSection is not null && !UpgradeBlocked(out _)) ? Widgets.Gold : Colors.White;
	}

	/// <summary>«?» чи зірка: відкрити свій вигляд, натиснути ще раз — повернутися до головного.</summary>
	private void Toggle(View view)
	{
		_view = _view == view ? View.Main : view;
		// Не посеред обробки натиску: кнопки під пальцем зараз перебудуються.
		Callable.From(() => Rebuild()).CallDeferred();
	}

	/// <summary>Висота прокрутки — за вмістом, але не вища за екран мінус заголовок і кнопки.</summary>
	private void FitScroll()
	{
		float maxHeight = Mathf.Max(160f, GetViewportRect().Size.Y - ChromeHeight);
		_scroll.CustomMinimumSize = new Vector2(Width, Mathf.Min(_body.GetCombinedMinimumSize().Y, maxHeight));
	}

	private void Demolish()
	{
		if (!_confirmDemolish)
		{
			_confirmDemolish = true;
			_demolish.Modulate = Widgets.Lacking;
			_notice.Text = Text.Tr("Знести? Матеріали не повернуться. Натисніть ще раз");
			_notice.Visible = true;
			return;
		}
		if (_colony.Demolish(_building))
			_close();
	}

	// ── Дрібниці ───────────────────────────────────────────────────────────────

	private static Button SmallButton(string text, Action onPressed)
	{
		var button = new Button { Text = text, CustomMinimumSize = new Vector2(SmallButtonSize, SmallButtonSize), FocusMode = FocusModeEnum.None };
		button.AddThemeFontSizeOverride("font_size", 24);
		button.Pressed += onPressed;
		return button;
	}

	private static Label Note(string text, bool warning)
	{
		var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(BodyWidth, 0) };
		label.AddThemeFontSizeOverride("font_size", 15);
		label.AddThemeColorOverride("font_color", warning ? Widgets.Lacking.Lightened(0.25f) : Muted);
		return label;
	}
}
