using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Camera;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Полігон (scenes/battle_prototype.tscn): бій без міста й економіки. Два режими:
/// «Загони» — усі види військ з балансу з обох боків, бій парами (Авто) і керування своїм (Контроль);
/// «Мішені» — наші воїни всіх видів проти солом'яних мішеней, що не відповідають і відновлюються:
/// видно дальність, шкоду, бонуси й розкид.
/// </summary>
public partial class BattleManager : Node3D, IBattlefield, UI.IBackHandler
{
	public enum Mode
	{
		Armies,
		Targets,
	}

	private const float PickRadiusPixels = 60f;
	private const float UnitSpacing = 2.5f;
	private const float TargetRespawnSeconds = 2f;
	private const string TargetId = UnitIds.Target;

	/// <summary>Наші й королівські загони полігона (чайки — лише на воді, кобзарі — у бою за будівлі, тут їх немає).</summary>
	private static readonly (string Id, int Count)[] Ours = { (UnitIds.Cossack, 2), (UnitIds.Gunner, 2), (UnitIds.Cavalry, 2) };
	private static readonly (string Id, int Count)[] Theirs = { (UnitIds.Royal, 2), (UnitIds.RoyalGunner, 2), (UnitIds.Hussar, 2) };

	/// <summary>Мішень: багато здоров'я, не рухається й не стріляє.</summary>
	private static readonly UnitStats Target = new(Text.Tr("Мішень"), 1000, 0, 0, 999, 0, 0, 0) { TypeId = TargetId };

	/// <summary>
	/// Режим переживає «Заново» (перезавантаження сцени). Статичне свідомо: це пам'ять полігона,
	/// у місії міста не потрапляє.
	/// </summary>
	public static Mode CurrentMode { get; private set; } = Mode.Armies;

	[Export] public StrategyCamera Camera { get; set; } = null!;
	[Export] public float LineDistance { get; set; } = 10f;

	private readonly List<Unit> _units = new();
	private Label _result = null!;
	private bool _over;

	public IReadOnlyList<Unit> Units => _units;
	public Unit? Controlled { get; private set; }

	public override void _Ready()
	{
		AddToGroup(UI.IBackHandler.Group);
		BuildHud();
		Visual.SceneEnvironment.AddTo(this);
		var touch = new TouchControls();
		touch.Setup(() => Controlled is not null, ReleaseControl);
		AddChild(touch);
		if (CommandLine.Has("--touch-test"))
		{
			var test = new Debug.TouchSelfTest();
			test.Setup(this, touch);
			AddChild(test);
		}
		var military = Economy.EconomyBalance.Load().Military;
		var ours = Ours.SelectMany(u => Enumerable.Repeat(military.Units[u.Id].ToStats(u.Id), u.Count)).ToList();
		SpawnLine(Team.Cossacks, ours, LineDistance);
		if (CurrentMode == Mode.Armies)
			SpawnLine(Team.Royals, Theirs.SelectMany(u => Enumerable.Repeat(military.Units[u.Id].ToStats(u.Id), u.Count)).ToList(), -LineDistance);
		else
			SpawnLine(Team.Royals, Enumerable.Repeat(Target, ours.Count).ToList(), -LineDistance);
	}

	/// <summary>Перемкнути режим полігона й почати заново.</summary>
	public void SwitchMode(Mode mode)
	{
		CurrentMode = mode;
		GetTree().ReloadCurrentScene();
	}

	private readonly List<Unit> _unitsNow = new();

	public override void _PhysicsProcess(double delta)
	{
		if (!_over)
		{
			AssignTargets();
			CheckBattleEnd();
		}
		// Воїнів рахує поле бою, а не рушій кожного окремо (Unit.Tick), — і після кінця бою.
		_unitsNow.Clear();
		_unitsNow.AddRange(_units);
		foreach (var unit in _unitsNow)
			unit.Tick(delta);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventKey { Pressed: true, Keycode: Key.R })
		{
			GetTree().ReloadCurrentScene();
			return;
		}

		if (_over)
			return;

		switch (@event)
		{
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click when Controlled is null:
				TryTakeControl(click.Position);
				break;
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
			case InputEventKey { Pressed: true, Keycode: Key.Escape }:
				ReleaseControl();
				break;
		}
	}

	public void SpawnBullet(Unit shooter, Vector3 position, Vector3 direction) => Bullet.Fire(this, shooter, position, direction);

	public void SpawnShell(Unit shooter, Vector3 target) => Shell.Fire(this, shooter, target);

	// Пласке поле без перешкод і споруд: іти можна просто по прямій.
	public IReadOnlyList<IStructure> Structures => Array.Empty<IStructure>();

	public List<Vector3> FindPath(Unit walker, Vector3 to, out bool complete)
	{
		complete = true;
		return new List<Vector3> { to };
	}

	public bool CanStand(Unit unit, Vector3 position) => true;

	public void OnUnitDied(Unit unit, bool killed)
	{
		_units.Remove(unit);
		foreach (var other in _units.Where(u => u.Target == unit))
			other.Target = null;
		if (unit.Stats.TypeId == TargetId)
			RespawnTarget(unit.GlobalPosition);

		if (unit == Controlled)
		{
			Controlled = null;
			Camera.ReturnToStrategy();
		}
	}

	public bool TryGetMouseGroundPoint(out Vector3 point)
	{
		var mouse = GetViewport().GetMousePosition();
		var origin = Camera.ProjectRayOrigin(mouse);
		var direction = Camera.ProjectRayNormal(mouse);
		point = default;
		if (direction.Y > -0.001f)
			return false;

		point = origin + direction * (-origin.Y / direction.Y);
		return true;
	}

	private void SpawnLine(Team team, List<UnitStats> line, float z)
	{
		for (int i = 0; i < line.Count; i++)
			Spawn(team, line[i], new Vector3((i - (line.Count - 1) / 2f) * UnitSpacing, 0, z));
	}

	private Unit Spawn(Team team, UnitStats stats, Vector3 position)
	{
		var unit = new Unit();
		unit.Setup(this, team, stats);
		unit.Position = position;
		AddChild(unit);
		_units.Add(unit);
		return unit;
	}

	/// <summary>Збита мішень за мить стає знову — стріляй скільки завгодно.</summary>
	private async void RespawnTarget(Vector3 position)
	{
		await ToSignal(GetTree().CreateTimer(TargetRespawnSeconds), SceneTreeTimer.SignalName.Timeout);
		if (IsInsideTree())
			Spawn(Team.Royals, Target, position);
	}

	private void AssignTargets()
	{
		// Спершу ходять вороги керованого юніта, щоб вільні з них кинулися саме на нього (без сортування й нових списків).
		int passes = Controlled is null ? 1 : 2;
		for (int pass = 0; pass < passes; pass++)
		{
			foreach (var unit in _units)
			{
				int order = Controlled is not null && unit.Team == Controlled.Team ? 1 : 0;
				if (order == pass && !unit.IsPlayerControlled && unit.Target is null)
					FindTarget(unit);
			}
		}
	}

	private void FindTarget(Unit unit)
	{
		if (Controlled is not null && Controlled.Team != unit.Team)
		{
			unit.Target = Controlled;
			return;
		}

		var free = Nearest(unit, e => e.Target is null && !e.IsPlayerControlled);
		if (free is not null)
		{
			unit.Target = free;
			free.Target = unit;
			return;
		}

		// Вільних пар немає: допомагаємо своєму керованому юніту, інакше чекаємо в резерві.
		unit.Target = Nearest(unit, e => Controlled is not null && e.Target == Controlled);
	}

	private Unit? Nearest(Unit unit, Func<Unit, bool> predicate)
	{
		Unit? best = null;
		float bestDistance = float.MaxValue;
		var position = unit.GlobalPosition;
		foreach (var enemy in _units)
		{
			if (enemy.Team == unit.Team || !enemy.IsAlive || !predicate(enemy))
				continue;
			float distance = enemy.GlobalPosition.DistanceSquaredTo(position);
			if (distance < bestDistance)
			{
				best = enemy;
				bestDistance = distance;
			}
		}
		return best;
	}

	private void TryTakeControl(Vector2 screenPosition)
	{
		if (Unit.PickOnScreen(Camera, _units.Where(u => u.Team == Team.Cossacks), screenPosition, PickRadiusPixels) is { } unit)
			TakeControl(unit);
	}

	public void TakeControl(Unit unit)
	{
		// Юніт виходить зі своєї дуелі; його колишній суперник стає вільним і шукає нову ціль.
		if (unit.Target is { } partner && partner.Target == unit)
			partner.Target = null;

		unit.Target = null;
		unit.SetPlayerControlled(true);
		Controlled = unit;
		Camera.Follow(unit);
	}

	public void ReleaseControl()
	{
		if (Controlled is null)
			return;

		Controlled.SetPlayerControlled(false);
		Controlled = null;
		Camera.ReturnToStrategy();
	}

	private void CheckBattleEnd()
	{
		// Мішені відновлюються — на полігоні бій не закінчується.
		if (CurrentMode == Mode.Targets)
			return;
		int cossacks = _units.Count(u => u.Team == Team.Cossacks);
		int royals = _units.Count(u => u.Team == Team.Royals);
		if (cossacks > 0 && royals > 0)
			return;

		_over = true;
		ReleaseControl();
		_result.Text = cossacks > 0 ? Text.Tr("Перемога!") : Text.Tr("Поразка");
		GD.Print($"Бій завершено: козаків {cossacks}, коронних {royals}");
	}

	private void BuildHud()
	{
		var layer = new CanvasLayer();
		AddChild(layer);
		var hud = new UI.SafeAreaRoot();
		layer.AddChild(hud);

		_result = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			ThemeTypeVariation = "Title",
		};
		_result.AddThemeConstantOverride("outline_size", 12);
		hud.AddChild(_result);
		_result.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		// Кнопки замість клавіш: на телефоні немає R і Esc.
		var buttons = new HBoxContainer();
		buttons.AddThemeConstantOverride("separation", 8);
		hud.AddChild(buttons);
		buttons.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
		buttons.GrowHorizontal = Control.GrowDirection.Begin;
		var mode = new Button
		{
			Text = CurrentMode == Mode.Armies ? Text.Tr("Мішені") : Text.Tr("Загони"),
			CustomMinimumSize = new Vector2(130, UI.Widgets.ButtonSize),
			FocusMode = Control.FocusModeEnum.None,
		};
		mode.Pressed += () => SwitchMode(CurrentMode == Mode.Armies ? Mode.Targets : Mode.Armies);
		buttons.AddChild(mode);
		var restart = new Button { Text = Text.Tr("Заново (R)"), CustomMinimumSize = new Vector2(150, UI.Widgets.ButtonSize), FocusMode = Control.FocusModeEnum.None };
		restart.Pressed += () => GetTree().ReloadCurrentScene();
		buttons.AddChild(restart);
		var menu = new Button { Text = Text.Tr("Меню"), CustomMinimumSize = new Vector2(110, UI.Widgets.ButtonSize), FocusMode = Control.FocusModeEnum.None };
		menu.Pressed += () => GetTree().ChangeSceneToFile(Campaign.GameSession.MainMenuScene);
		buttons.AddChild(menu);
	}

	public void GoBack()
	{
		if (Controlled is not null)
			ReleaseControl();
		else
			GetTree().ChangeSceneToFile(Campaign.GameSession.MainMenuScene);
	}
}
