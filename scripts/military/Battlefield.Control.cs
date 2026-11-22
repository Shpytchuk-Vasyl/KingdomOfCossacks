using KingdomOfCossacks.Battle;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Режим Контроль у симуляції: воїн під керуванням гравця чи знову під ШІ. Це те, що однакове на всіх пристроях
/// (наказ ControlCommand); ввід, камера, перша особа й кнопки — стан цього пристрою, вони в <see cref="LocalControl"/>.
/// </summary>
public partial class Battlefield
{
	/// <summary>Керування воїном на цьому пристрої (ввід, камера, кнопки); у симуляцію його стан не йде.</summary>
	public LocalControl LocalControl { get; private set; } = null!;

	/// <summary>
	/// Воїн під керуванням гравця чи знову під ШІ. Свій гравець цього пристрою — ще й камера (згори чи очима,
	/// <see cref="LocalControl"/>); воїн гравця з іншого пристрою — лише сам стан (його рухатимуть накази ControlInputCommand).
	/// </summary>
	public void ApplyControl(Unit unit, bool take)
	{
		if (take)
		{
			if (unit.IsPlayerControlled || !unit.IsAlive)
				return;
			// Воїн виходить зі своєї дуелі; його колишній суперник стає вільним і шукає нову ціль.
			if (unit.Target is { } partner && partner.Target == unit)
				partner.Target = null;
			unit.Target = null;
			unit.StructureTarget = null;
			unit.SetPlayerControlled(true);
			if (unit.Team == Teams.Local)
				LocalControl.OnControlTaken(unit);
			return;
		}

		if (!unit.IsPlayerControlled)
			return;
		LocalControl.OnControlLost(unit);
		unit.SetPlayerControlled(false);
	}
}
