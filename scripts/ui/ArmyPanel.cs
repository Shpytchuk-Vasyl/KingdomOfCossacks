using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Військо, як прапор у меню дій референсу: наші загони (усього, вільних, у бою), сили Корони,
/// коли наступний напад, і коронні будівлі від найближчої — показати на карті чи напасти.
/// Вміст будується раз і далі оновлюється на місці; рядки будівель перестворюються, лише коли змінився їхній набір.
/// Так прокрутка не стрибає вгору посеред бою, а «Показати» й «Напасти» не зникають між натиском і відпусканням.
/// </summary>
public partial class ArmyPanel : CartouchePanel
{
	private const float RefreshSeconds = 0.5f;
	private const float BodyWidth = 600f;

	private static readonly Color SoldierColor = new(0.4f, 0.55f, 0.95f);
	private static readonly Color RoyalColor = new(0.85f, 0.3f, 0.25f);

	private readonly Colony _colony;
	private readonly Action _close;
	private readonly List<UnitColumn> _columns = new();
	private readonly List<TargetRow> _targets = new();
	private Label _noArmy = null!;
	private Label _crown = null!;
	private ScrollContainer _scroll = null!;
	private VBoxContainer _list = null!;
	private RealTimer _refresh;

	/// <summary>Наш тип воїнів: картка з числом (перестворюється, коли число змінилось) і підпис «вільні N».</summary>
	private sealed record UnitColumn(string Id, VBoxContainer Box, Label Details)
	{
		public Control? Card { get; set; }
		public int Count { get; set; } = -1;
	}

	/// <summary>Коронна будівля в списку: значок (бій чи корона) і підпис із захисниками поруч.</summary>
	private sealed record TargetRow(Building Building, HBoxContainer Row, TextureRect Icon, Label Text);

	public ArmyPanel(Colony colony, Action close) : base("flag")
	{
		_colony = colony;
		_close = close;
	}

	/// <summary>Для Godot (гаряче перезавантаження скриптів); у грі не використовується.</summary>
	public ArmyPanel() : base("flag")
	{
		_colony = null!;
		_close = () => { };
	}

	/// <summary>Прокрутка списку коронних будівель (для тестів).</summary>
	internal ScrollContainer TargetScroll => _scroll;

	/// <summary>Рядки коронних будівель: будівля й її рядок (для тестів).</summary>
	internal IEnumerable<(Building Building, Control Row)> TargetRows => _targets.Select(t => (t.Building, (Control)t.Row));

	public override void _Ready()
	{
		base._Ready();
		var header = new HBoxContainer();
		Content.AddChild(header);
		header.AddChild(new Label { Text = Text.Tr("Військо"), ThemeTypeVariation = "Heading", SizeFlagsHorizontal = SizeFlags.ExpandFill });
		header.AddChild(Widgets.IconButton("confirm", "", _close));
		var body = new VBoxContainer { CustomMinimumSize = new Vector2(BodyWidth, 0) };
		body.AddThemeConstantOverride("separation", 6);
		Content.AddChild(body);

		// Наші: картка на тип — усього, а під нею скільки вільних і скільки в бою.
		var ours = Widgets.Row(8);
		body.AddChild(ours);
		foreach (string id in UnitIds.Ours)
		{
			var column = new VBoxContainer();
			column.AddThemeConstantOverride("separation", 0);
			ours.AddChild(column);
			var details = new Label { HorizontalAlignment = HorizontalAlignment.Center };
			details.AddThemeFontSizeOverride("font_size", 13);
			column.AddChild(details);
			_columns.Add(new UnitColumn(id, column, details));
		}
		_noArmy = Note(Text.Tr("Воїнів немає. Табір навчає козаків, гармашів і вершників; Корчма — кобзарів; Верф будує чайки."));
		body.AddChild(_noArmy);
		_crown = Note("");
		body.AddChild(_crown);

		_scroll = new ScrollContainer { CustomMinimumSize = new Vector2(BodyWidth, 170), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		body.AddChild(_scroll);
		_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_list.AddThemeConstantOverride("separation", 4);
		_scroll.AddChild(_list);
		Refresh();
	}

	public override void _Process(double delta)
	{
		if (_refresh.Tick(delta, RefreshSeconds))
			Refresh();
	}

	/// <summary>Нові числа на місці; Label не перемальовується, якщо текст той самий.</summary>
	private void Refresh()
	{
		var battlefield = _colony.Battlefield;
		var military = _colony.Balance.Military;

		foreach (var column in _columns)
		{
			var all = battlefield.AllUnits.Where(u => u.Team == _colony.Team && u.Stats.TypeId == column.Id).ToList();
			if (column.Count != all.Count)
			{
				if (column.Card is { } old)
				{
					column.Box.RemoveChild(old);
					old.QueueFree();
				}
				column.Card = Widgets.Card(Icons.IdOfUnit(column.Id), SoldierColor, $"{all.Count}");
				column.Box.AddChild(column.Card);
				column.Box.MoveChild(column.Card, 0);
				column.Count = all.Count;
			}
			column.Details.Text = Text.Tr("{0}\nвільні {1}", military.Units[column.Id].Name, all.Count(u => u.Fight is null && u.Carrier is null));
		}
		_noArmy.Visible = battlefield.Units.All(u => u.Team != _colony.Team);

		// Корона.
		int royals = battlefield.Units.Count(u => u.Team == Team.Royals);
		_crown.Text = !_colony.HasEnemy ? Text.Tr("Ворогів у цих краях немає.")
			: _colony.RoyalAi.IsDefeated ? Text.Tr("Шляхту вигнано — застав більше немає!")
			: Text.Tr("Корона: воїнів {0}, застав {1}. Наступний напад — близько {2:0}-го дня.", royals, _colony.RoyalAi.OutpostCount, _colony.RoyalAi.NextAttackDay);

		var targets = _colony.Buildings
			.Where(b => b.Faction == Team.Royals && !b.IsStructure)
			.OrderBy(b => _colony.GuildHall is { } hall ? b.GlobalPosition.DistanceSquaredTo(hall.GlobalPosition) : 0)
			.ToList();
		if (!targets.SequenceEqual(_targets.Select(t => t.Building)))
			RebuildTargets(targets);
		_scroll.Visible = targets.Count > 0;

		float radius = military.DefenseRadius;
		foreach (var target in _targets)
		{
			var building = target.Building;
			int defenders = battlefield.Units.Count(u => u.Team == Team.Royals && u.Home is not null
				&& u.Home.GlobalPosition.DistanceTo(building.GlobalPosition) <= radius);
			target.Icon.Texture = Icons.Get(building.InFight ? "battle" : "crown");
			target.Text.Text = Text.Tr("{0} · захисників поруч {1}", building.LevelDef.Name, defenders);
		}
	}

	/// <summary>Набір коронних будівель змінився (захопили, зруйнували, поставили нову) — рядки заново, прокрутка та сама.</summary>
	private void RebuildTargets(List<Building> targets)
	{
		foreach (var old in _targets)
		{
			_list.RemoveChild(old.Row);
			old.Row.QueueFree();
		}
		_targets.Clear();
		foreach (var target in targets)
		{
			var building = target;
			var row = Widgets.Row(8);
			row.MouseFilter = MouseFilterEnum.Pass;
			_list.AddChild(row);
			var icon = Icons.Make("crown", 26, RoyalColor);
			row.AddChild(icon);
			var text = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			row.AddChild(text);
			row.AddChild(SmallButton(Text.Tr("Показати"), () =>
			{
				if (IsInstanceValid(building))
					_colony.Camera.Target = building.GlobalPosition;
			}));
			row.AddChild(SmallButton(Text.Tr("Напасти"), () =>
			{
				if (!IsInstanceValid(building))
					return;
				_close();
				_colony.Camera.Target = building.GlobalPosition;
				_colony.Controls?.Select(building);
			}));
			_targets.Add(new TargetRow(building, row, icon, text));
		}
	}

	private static Button SmallButton(string text, Action onPressed)
	{
		var button = new Button { Text = text, CustomMinimumSize = new Vector2(110, 48), FocusMode = FocusModeEnum.None };
		button.AddThemeFontSizeOverride("font_size", 15);
		button.Pressed += onPressed;
		return button;
	}

	private static Label Note(string text)
	{
		var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(BodyWidth, 0) };
		label.AddThemeFontSizeOverride("font_size", 15);
		return label;
	}
}
