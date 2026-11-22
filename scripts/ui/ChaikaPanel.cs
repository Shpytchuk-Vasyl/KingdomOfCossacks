using System;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Military;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Панель чайки (scenes/ui/chaika_panel.tscn): торкнувся своєї чайки — бачиш її ім'я, місця й хто на борту;
/// «+» садить на неї найближчого вільного воїна цього типу, «−» висаджує, «Висадити всіх» — усіх. Розкладка — у сцені,
/// тексти й поведінка — тут. Козак і кобзар займають місце, гармаш із гарматою — два, вершник не сідає.
/// </summary>
public partial class ChaikaPanel : CartouchePanel
{
	public const string ScenePath = "res://scenes/ui/chaika_panel.tscn";
	private const float RefreshSeconds = 0.25f;
	private static readonly Color SoldierColor = new(0.4f, 0.55f, 0.95f);

	private Colony _colony = null!;
	private Unit _chaika = null!;
	private Action _close = () => { };
	private RealTimer _refresh;
	private string _signature = "";

	private Label _title = null!;
	private HBoxContainer _seatsBar = null!;
	private Label _seatsLabel = null!;
	private Label _status = null!;
	private Label _cavalry = null!;
	private Button _unloadAll = null!;

	/// <summary>Рядки посадки: тип воїна → (підпис, «−», «+»). Рядки — у сцені, з назвами Cossack / Kobzar / Gunner.</summary>
	private (string TypeId, Label Label, Button Minus, Button Plus)[] _rows = Array.Empty<(string, Label, Button, Button)>();

	public static ChaikaPanel Create(Colony colony, Unit chaika, Action close)
	{
		var panel = GD.Load<PackedScene>(ScenePath).Instantiate<ChaikaPanel>();
		panel._colony = colony;
		panel._chaika = chaika;
		panel._close = close;
		return panel;
	}

	public Unit Chaika => _chaika;

	public override void _Ready()
	{
		base._Ready();
		_title = GetNode<Label>("%Title");
		_seatsBar = GetNode<HBoxContainer>("%SeatsBar");
		_seatsLabel = GetNode<Label>("%SeatsLabel");
		_status = GetNode<Label>("%Status");
		_cavalry = GetNode<Label>("%CavalryNote");
		_cavalry.Text = Text.Tr("Вершники в чайку не сідають — кінь не влізе");
		_unloadAll = GetNode<Button>("%UnloadAll");
		_unloadAll.Text = Text.Tr("Висадити всіх");
		_unloadAll.Pressed += () => Act(() => _colony.Battlefield.UnseatAll(_chaika));
		var close = GetNode<Button>("%Close");
		close.TooltipText = Text.Tr("Готово");
		close.Pressed += () => _close();

		_rows = Battlefield.SeatOrder.Select(Row).ToArray();
		Refresh();
	}

	private (string, Label, Button, Button) Row(string typeId)
	{
		string node = typeId switch
		{
			UnitIds.Cossack => "Cossack",
			UnitIds.Kobzar => "Kobzar",
			UnitIds.Kharakternyk => "Kharakternyk",
			_ => "Gunner",
		};
		var minus = GetNode<Button>($"%{node}Minus");
		var plus = GetNode<Button>($"%{node}Plus");
		minus.TooltipText = Text.Tr("Висадити");
		plus.TooltipText = Text.Tr("Посадити");
		minus.Pressed += () => Act(() => _colony.Battlefield.Unseat(_chaika, typeId));
		plus.Pressed += () => Act(() =>
		{
			if (_colony.Battlefield.Seat(_chaika, typeId) is { } why)
				_colony.ShowMessage(why);
		});
		return (typeId, GetNode<Label>($"%{node}Label"), minus, plus);
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_chaika) || !_chaika.IsAlive)
		{
			_close();
			return;
		}
		if (!_refresh.Tick(delta, RefreshSeconds))
			return;
		if (Signature() != _signature)
			Refresh();
	}

	/// <summary>Дія з кнопки — після обробки натиску (кнопки зараз оновляться).</summary>
	private void Act(Action action) => Callable.From(() =>
	{
		action();
		Refresh();
	}).CallDeferred();

	private string Signature()
	{
		var battlefield = _colony.Battlefield;
		return $"{battlefield.DutyOf(_chaika)}|{string.Join(",", _chaika.Passengers.Select(u => $"{u.Stats.TypeId}{u.IsAboard}"))}|"
			+ string.Join(",", Battlefield.SeatOrder.Select(id => battlefield.Available(Teams.Local, id).Count()));
	}

	private void Refresh()
	{
		_signature = Signature();
		var battlefield = _colony.Battlefield;
		var military = _colony.Balance.Military;
		_title.Text = Text.Tr("Чайка «{0}»", Battlefield.ShipTitle(_chaika));

		int used = Battlefield.UsedSeats(_chaika);
		int capacity = _chaika.Stats.Capacity;
		foreach (var child in _seatsBar.GetChildren())
			child.QueueFree();
		_seatsBar.AddChild(Widgets.Segments(used, capacity, SoldierColor, 160));
		_seatsLabel.Text = Text.Tr("Місць: {0} з {1}", used, capacity);

		var duty = battlefield.DutyOf(_chaika);
		int walking = _chaika.Passengers.Count(u => !u.IsAboard);
		_status.Text = duty switch
		{
			ChaikaDuty.Away => Text.Tr("У поході — десант не чіпаємо, поки чайка не повернеться"),
			ChaikaDuty.Moving => Text.Tr("Чайка пливе — посадите, коли стане біля берега"),
			_ when walking > 0 => Text.Tr("Ідуть до чайки й сідають: {0}", walking),
			_ when used == 0 => Text.Tr("Порожня. Посадіть воїнів — чайка повезе їх у напад і висадить біля цілі"),
			_ => Text.Tr("Стоїть біля берега. У напад піде з тими, хто на борту"),
		};

		bool docked = duty == ChaikaDuty.Docked;
		foreach (var (typeId, label, minus, plus) in _rows)
		{
			var def = military.Units[typeId];
			int seated = _chaika.Passengers.Count(u => u.Stats.TypeId == typeId);
			int free = battlefield.Available(Teams.Local, typeId).Count();
			label.Text = def.BoatSlots > 1
				? Text.Tr("{0} (з гарматою — {3} місця): на чайці {1} · вільних {2}", def.Name, seated, free, def.BoatSlots)
				: Text.Tr("{0}: на чайці {1} · вільних {2}", def.Name, seated, free);
			minus.Disabled = !docked || seated == 0;
			plus.Disabled = !docked || free == 0 || used + def.BoatSlots > capacity;
		}
		_unloadAll.Disabled = !docked || _chaika.Passengers.Count == 0;
	}
}
