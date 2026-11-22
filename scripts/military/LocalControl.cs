using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Camera;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Net;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Режим Контроль на цьому пристрої: гравець бере свого воїна дотиком, кліком чи кнопкою «Керувати», веде його
/// клавіатурою, мишею чи джойстиками (<see cref="TouchControls"/>), дивиться згори чи очима воїна, висаджує десант з
/// чайки й кличе вміння. Це стан пристрою, а не гри: у мережевій грі в кожного свій <see cref="Controlled"/>, тож
/// симуляція на нього не дивиться — бій бере керованого зі своїх учасників (Fight.ControlledHere, за прапорцем
/// Unit.IsPlayerControlled, що приходить наказом).
/// <para>
/// Межа з симуляцією. Звідси в гру — лише накази (ControlCommand, ControlInputCommand, AbilityCommand, LandCommand)
/// або, без мережі, ті самі методи поля бою, що їх виконують (<see cref="Battlefield.ApplyControl"/>,
/// <see cref="Battlefield.LandFrom"/>, Unit.UseAbility). З гри сюди — лише події поля бою: воїна взяли під керування
/// (<see cref="OnControlTaken"/>), відпустили чи він загинув (<see cref="OnControlLost"/>), його бій скінчився
/// (<see cref="OnFightEnded"/>); і щотакту поле бою дає прочитати ввід (<see cref="SampleInput"/>).
/// </para>
/// </summary>
public partial class LocalControl : Node
{
	/// <summary>Дотик бере воїна, до якого на екрані не далі за стільки пікселів.</summary>
	internal const float PickRadiusPixels = 60f;
	/// <summary>Чайка довша за людину вдесятеро: камера за нею вища, і торкнутися її можна далі від середини.</summary>
	internal const float NavalFollowScale = 1.8f;

	private Battlefield _battlefield = null!;
	private Colony _colony = null!;
	private Unit? _controlled;

	/// <summary>Воїн гравця цього пристрою під керуванням; зміна — ще й темп гри (під Контролем бій повільніший, World.UpdateTimeScale).</summary>
	public Unit? Controlled
	{
		get => _controlled;
		private set
		{
			_controlled = value;
			_colony.World.UpdateTimeScale();
		}
	}

	private StrategyCamera Camera => _battlefield.Camera;
	/// <summary>Місто гравця на цьому пристрої — йому повідомлення.</summary>
	private Colony LocalCity => _colony.World.LocalColony;

	/// <summary>Намір керованого воїна для мережевої гри, сцени зброї в кадрі, кнопки й джойстики на екрані.</summary>
	public void Setup(Battlefield battlefield, Colony colony)
	{
		_battlefield = battlefield;
		_colony = colony;
		Lockstep.InputProvider = TakeSampledInput;
		PreloadViewModels();
		var touch = new TouchControls();
		touch.Setup(() => Controlled is not null, ReleaseControl, () => CanPlayerLand, LandFromControlled,
			ControlledAbility, UseControlledAbility, () => CanUseEyes, () => InEyes, ToggleEyes);
		AddChild(touch);
	}

	// ── Події поля бою ─────────────────────────────────────────────────────────

	/// <summary>Поле бою віддало воїна сторони цього пристрою під керування: камера за ним (згори чи очима).</summary>
	internal void OnControlTaken(Unit unit)
	{
		Controlled = unit;
		FollowControlled(unit);
	}

	/// <summary>Воїна відпустили чи він загинув: якщо це наш керований — з очей і камера знову згори.</summary>
	internal void OnControlLost(Unit unit)
	{
		if (unit != Controlled)
			return;
		LeaveEyes(unit);
		Controlled = null;
		Camera.ReturnToStrategy();
	}

	/// <summary>Бій воїна скінчився: наш керований повертається під ШІ (у мережевій грі — наказом).</summary>
	internal void OnFightEnded(Unit unit)
	{
		if (unit == Controlled)
			ReleaseControl();
	}

	// ── Ввід ───────────────────────────────────────────────────────────────────

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_colony.Controls?.Placing is not null || @event is not InputEventMouseButton { Pressed: true } click)
			return;

		if (Controlled is not null)
		{
			// Поки гравець керує воїном, клацання мишею — це атаки, а не вибір будівель.
			if (click.ButtonIndex == MouseButton.Right)
				ReleaseControl();
			GetViewport().SetInputAsHandled();
			return;
		}

		if (click.ButtonIndex == MouseButton.Left && PickFighter(click.Position) is { } unit)
		{
			TakeControl(unit);
			GetViewport().SetInputAsHandled();
		}
	}

	// Мережева гра: що робить гравець з керованим воїном — щотакту з пристроїв, раз на хід — наказом.
	private Unit.ControlIntent? _sampled;
	private bool _sampledFire;

	/// <summary>
	/// Щотакту на пристрої власника: прочитати джойстики, мишу, камеру (і намалювати приціл). Поле бою кличе це на
	/// початку свого такту, навіть коли симуляція чекає ходу.
	/// </summary>
	internal void SampleInput()
	{
		if (Lockstep.Current is null || Controlled is not { IsPlayerControlled: true } unit)
			return;
		var intent = unit.ReadDevices();
		_sampledFire |= intent.Fire;
		_sampled = intent;
		unit.RememberSampledMove(intent.Move);
	}

	/// <summary>
	/// Намір за хід — наказом (постріл, якщо був хоч раз за хід). Lockstep кличе це, відсилаючи накази на хід
	/// Turn + Delay: на цей хід воїн і запам'ятовує рух, щоб показувати себе там, де буде (Unit.Predict.cs).
	/// </summary>
	private ControlInputCommand? TakeSampledInput()
	{
		if (Controlled is not { IsPlayerControlled: true } unit || _sampled is not { } intent || Lockstep.Current is not { } lockstep)
			return null;
		var move = new Vector2(intent.Move.X, intent.Move.Z);
		var command = new ControlInputCommand(unit.Team, unit.SimId, move,
			new Vector2(intent.Aim.X, intent.Aim.Z) * intent.AimDistance, _sampledFire, intent.Face == Unit.FaceMode.Hold);
		_sampledFire = false;
		// Так само, як рух відновить наказ (ControlInputCommand.Execute), — до біта.
		unit.RememberSentMove(lockstep.Turn + lockstep.Delay, new Vector3(move.X, 0, move.Y));
		return command;
	}

	public override void _Input(InputEvent @event)
	{
		if (Controlled is not null && @event is InputEventKey { Pressed: true, Keycode: Key.Escape })
		{
			ReleaseControl();
			GetViewport().SetInputAsHandled();
		}
		// E — «Висадка» з керованої чайки (на ПК; на телефоні — кнопка).
		else if (Controlled is { IsNaval: true } && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.E })
		{
			LandFromControlled();
			GetViewport().SetInputAsHandled();
		}
		// V — очима воїна ↔ згори (на телефоні — кнопка «Очі»).
		else if (CanUseEyes && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.V })
		{
			ToggleEyes();
			GetViewport().SetInputAsHandled();
		}
		// Q — вміння керованого воїна (морок характерника; на телефоні — кнопка).
		else if (Controlled is { HasAbility: true } && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Q })
		{
			UseControlledAbility();
			GetViewport().SetInputAsHandled();
		}
	}

	// ── Узяти й відпустити ─────────────────────────────────────────────────────

	private Unit? PickFighter(Vector2 screenPosition) =>
		Unit.PickOnScreen(Camera, _battlefield.Units.Where(u => u.Team == Teams.Local && u.Fight is not null), screenPosition, PickRadiusPixels);

	/// <summary>
	/// Кнопка «Керувати» на смужці бою: свій воїн цього бою, найближчий до будівлі, за яку б'ються, — не треба влучати
	/// пальцем у крихітну рухливу цятку. Спершу воїни на суходолі, далі кобзарі й чайки. false — своїх у бою вже немає.
	/// </summary>
	public bool TakeControlInFight(Fight fight)
	{
		var site = fight.Site.GlobalPosition;
		var unit = fight.All
			.Where(u => IsInstanceValid(u) && u.IsAlive && u.Team == Teams.Local && u.Fight == fight && !u.IsPlayerControlled)
			.OrderByDescending(u => u.IsWarrior && !u.IsNaval)
			.ThenBy(u => u.GlobalPosition.DistanceSquaredTo(site))
			.FirstOrDefault();
		if (unit is null)
			return false;
		TakeControl(unit);
		return true;
	}

	/// <summary>Гравець узяв воїна (у мережевій грі — наказом: керувати почнуть усі пристрої разом).</summary>
	private void TakeControl(Unit unit)
	{
		if (Lockstep.ShouldSend(unit.Team))
			Lockstep.Send(new ControlCommand(unit.Team, unit.SimId, Take: true));
		else
			_battlefield.ApplyControl(unit, take: true);
	}

	/// <summary>Гравець відпускає воїна (кнопка, Esc, кінець бою; у мережевій грі — наказом).</summary>
	public void ReleaseControl()
	{
		if (Controlled is not { } unit)
			return;
		if (Lockstep.ShouldSend(unit.Team))
			Lockstep.Send(new ControlCommand(unit.Team, unit.SimId, Take: false));
		else
			_battlefield.ApplyControl(unit, take: false);
	}

	// ── Вміння й висадка ───────────────────────────────────────────────────────

	/// <summary>Вміння керованого воїна для кнопки дії: значок, назва, перезарядка; немає — null.</summary>
	private TouchControls.Ability? ControlledAbility() =>
		Controlled is { HasAbility: true } unit
			? new TouchControls.Ability(unit.Stats.Ability!, AbilityName(unit.Stats.Ability!), unit.AbilityCooldownLeft)
			: null;

	/// <summary>Назва вміння для кнопки (значок — файл з тією самою назвою в assets/icons).</summary>
	private static string AbilityName(string ability) => ability switch
	{
		"morok" => Text.Tr("Морок"),
		_ => ability,
	};

	/// <summary>Вміння керованого воїна (кнопка, Q; у мережевій грі — наказом).</summary>
	private void UseControlledAbility()
	{
		if (Controlled is not { HasAbility: true } unit)
			return;
		if (Lockstep.ShouldSend(unit.Team))
			Lockstep.Send(new AbilityCommand(unit.Team, unit.SimId));
		else
			unit.UseAbility();
	}

	/// <summary>Чи може гравець зараз висадити десант з керованої чайки (кнопка «Висадка»).</summary>
	private bool CanPlayerLand =>
		Controlled is { IsNaval: true } chaika && !chaika.Berthing && chaika.Passengers.Exists(u => u.IsAboard && !u.Disembarking);

	/// <summary>Кнопка «Висадка» чи клавіша E: не вийшло — гравцеві підказка чому.</summary>
	private void LandFromControlled()
	{
		if (PlayerLand() is { } why)
			LocalCity.ShowMessage(why);
	}

	/// <summary>
	/// Гравець керує чайкою й тисне «Висадка»: чайка стає носом до найближчого берега (першим ділом — того, що перед
	/// носом), і десант по одному сходить у бій. null — висаджує; інакше — чому ні (для підказки).
	/// </summary>
	private string? PlayerLand()
	{
		if (Controlled is not { IsNaval: true } chaika)
			return null;
		if (!chaika.Passengers.Exists(u => u.IsAboard && !u.Disembarking))
			return Text.Tr("На чайці немає десанту");
		// Мережева гра: висаджують усі пристрої разом — наказом.
		if (Lockstep.ShouldSend(chaika.Team))
		{
			Lockstep.Send(new LandCommand(chaika.Team, chaika.SimId));
			return null;
		}
		return _battlefield.LandFrom(chaika);
	}
}
