using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Хто з ким б'ється: пари 1 на 1 серед тих, хто дійшов, резерв, що шукає ціль не щотику, радіус сутички з ворогами
/// сусідніх боїв (<see cref="IsNearbyStranger"/>) і облягачі, що кидаються на них.
/// </summary>
public sealed partial class Fight
{
	// Резерв без пари шукає ціль знову за RetrySeconds + до 4 × RetryStagger (зсув, щоб не всі в один тик).
	private const float RetrySeconds = 0.2f;
	private const float RetryStagger = 0.05f;

	/// <summary>Усі воїни поля (для радіуса сутички) і сам радіус — з поточного Update.</summary>
	private IReadOnlyList<Unit> _field = System.Array.Empty<Unit>();
	private float _engageRadius;

	/// <summary>Ті, хто дійшов з обох боків, і чи є серед них воїни (тоді кобзарі лише підтримують).</summary>
	private readonly record struct Sides(List<Unit> Attackers, List<Unit> Defenders, bool AttackersArmed, bool DefendersArmed);

	private static bool HasLiveTarget(Unit u) => u.Target is { IsAlive: true } target && GodotObject.IsInstanceValid(target);

	/// <summary>Вершник під стіною не дотягнеться шаблею — він не бере пару, а рубає стіну.</summary>
	private static bool CannotReach(Unit unit) => unit.Stats.Melee && unit.PathBlocked;

	/// <summary>
	/// Радіус сутички: ворог з іншого бою ближче за engage_radius, якого цей воїн може бити, — теж ціль. Інакше, коли
	/// б'ються за кілька будівель поруч (похід короля), захисники ринку стоять біля тих, хто бере кузню, і не чіпають їх,
	/// а ті облягають кузню й не чіпають захисників ринку.
	/// Кобзарі з інших боїв — не ціль (вони не б'ються).
	/// </summary>
	private bool IsNearbyStranger(Unit unit, Unit enemy) =>
		enemy.Fight is { } fight && fight != this && enemy.Team != unit.Team && enemy.IsAlive && !enemy.IsAboard
		&& (enemy.IsWarrior || enemy.IsNaval)
		&& FlatDistance(enemy.GlobalPosition, unit.GlobalPosition) <= _engageRadius
		&& !CannotReach(enemy) && CanAttack(unit, enemy);

	/// <summary>
	/// Облога без захисників, а поруч б'ються за іншу будівлю: облягач (не кобзар) раз на 0,2–0,4 с дивиться, чи немає
	/// ворога з того бою в радіусі сутички, — і кидається на нього (пара взаємна, якщо той вільний).
	/// </summary>
	private void EngageNeighboursWhileBesieging(List<Unit> attackers, float dt)
	{
		foreach (var unit in attackers)
		{
			if (unit.IsPlayerControlled || unit.Role == UnitRole.Kobzar || HasLiveTarget(unit))
				continue;
			if (unit.TargetSearchWait > 0)
			{
				unit.TargetSearchWait -= dt;
				continue;
			}
			unit.TargetSearchWait = RetrySeconds + unit.SimId % 5 * RetryStagger;
			Unit? nearest = null;
			float best = float.MaxValue;
			for (int i = 0; i < _field.Count; i++)
			{
				var enemy = _field[i];
				if (!IsNearbyStranger(unit, enemy))
					continue;
				float distance = enemy.GlobalPosition.DistanceSquaredTo(unit.GlobalPosition);
				if (distance < best)
				{
					nearest = enemy;
					best = distance;
				}
			}
			if (nearest is null)
				continue;
			unit.Target = nearest;
			if (nearest.Target is null && !nearest.IsPlayerControlled && CanAttack(nearest, unit))
				nearest.Target = unit;
		}
	}

	/// <summary>
	/// Пари для тих, у кого цілі немає. Спершу ходять вороги керованого юніта, щоб вільні з них кинулися саме на нього
	/// (далі — нападники, потім захисники, як і стояли в бою).
	/// </summary>
	private void AssignTargets(List<Unit> attackers, List<Unit> defenders, Unit? controlled, float dt)
	{
		var sides = new Sides(attackers, defenders, HasWarrior(attackers), HasWarrior(defenders));
		int passes = controlled is null ? 1 : 2;
		for (int pass = 0; pass < passes; pass++)
		{
			SeekAll(attackers, pass, sides, controlled, dt);
			SeekAll(defenders, pass, sides, controlled, dt);
		}
	}

	private void SeekAll(List<Unit> side, int pass, Sides sides, Unit? controlled, float dt)
	{
		foreach (var unit in side)
		{
			int order = controlled is not null && unit.Team == controlled.Team ? 1 : 0;
			if (order == pass)
				Seek(unit, sides, controlled, dt);
		}
	}

	/// <summary>
	/// Ціль для одного воїна. Хто не знайшов нікого (резерв), шукає знову за 0,2–0,4 с, а не щотику: так великий бій
	/// не перебирає всіх ворогів для кожного кожен тик. Той, у кого ціль щойно загинула, шукає одразу,
	/// а звільнений ворог сам бере вільного з резерву.
	/// </summary>
	private void Seek(Unit unit, Sides sides, Unit? controlled, float dt)
	{
		if (unit.IsPlayerControlled || unit.Target is { IsAlive: true } && GodotObject.IsInstanceValid(unit.Target))
		{
			unit.TargetSearchWait = 0;
			return;
		}
		// Супровід гармашів б'ється лише з тими, хто підійшов до гармашів чи до нього самого (Escort).
		if (unit.Escorting)
			return;

		unit.Target = null;
		bool attacking = unit.Team == AttackerTeam;
		var enemies = attacking ? sides.Defenders : sides.Attackers;
		bool friendsArmed = attacking ? sides.AttackersArmed : sides.DefendersArmed;
		bool enemiesArmed = attacking ? sides.DefendersArmed : sides.AttackersArmed;
		if (IsSupporting(unit, friendsArmed))
		{
			KeepNearTroops(unit, attacking ? sides.Attackers : sides.Defenders, dt);
			return;
		}
		if (CannotReach(unit))
			return;

		if (controlled is not null && controlled.Team != unit.Team && enemies.Contains(controlled) && CanAttack(unit, controlled))
		{
			unit.Target = controlled;
			return;
		}

		if (unit.TargetSearchWait > 0)
		{
			unit.TargetSearchWait -= dt;
			return;
		}
		PickTarget(unit, enemies, enemiesArmed, controlled);
	}

	/// <summary>
	/// Найближчий вільний ворог, а якщо таких немає — найближчий з тих, хто б'є нашого керованого,
	/// а як і таких немає — просто найближчий: двоє на одного, а не стояти осторонь. Кандидати — вороги цього бою, що
	/// дійшли, і вороги з інших боїв у радіусі сутички. Нікого — наступний пошук за 0,2–0,4 с.
	/// </summary>
	private void PickTarget(Unit unit, List<Unit> enemies, bool enemiesArmed, Unit? controlled)
	{
		var position = unit.GlobalPosition;
		Unit? free = null, helping = null, nearest = null;
		float freeDistance = float.MaxValue, helpingDistance = float.MaxValue, nearestDistance = float.MaxValue;
		foreach (var enemy in enemies)
		{
			if (!IsSupporting(enemy, enemiesArmed) && !CannotReach(enemy) && CanAttack(unit, enemy))
				Consider(enemy);
		}
		// Радіус сутички: вороги з інших боїв поруч — теж кандидати (вільні — так само першими).
		for (int i = 0; i < _field.Count; i++)
		{
			if (IsNearbyStranger(unit, _field[i]))
				Consider(_field[i]);
		}

		void Consider(Unit enemy)
		{
			bool isFree = enemy.Target is null && !enemy.IsPlayerControlled;
			bool isHelping = controlled is not null && enemy.Target == controlled;
			float distance = enemy.GlobalPosition.DistanceSquaredTo(position);
			if (distance < nearestDistance && !enemy.IsPlayerControlled)
			{
				nearest = enemy;
				nearestDistance = distance;
			}
			if (isFree && distance < freeDistance)
			{
				free = enemy;
				freeDistance = distance;
			}
			if (isHelping && distance < helpingDistance)
			{
				helping = enemy;
				helpingDistance = distance;
			}
		}

		if (free is not null)
		{
			// Пара взаємна, лише якщо суперник теж може відповісти (гусар не дістане чайку).
			unit.Target = free;
			if (CanAttack(free, unit))
				free.Target = unit;
			return;
		}

		// Вільних пар немає: допомагаємо своєму керованому юніту, інакше — на найближчого.
		if (controlled is not null && controlled.Team == unit.Team)
			unit.Target = helping;
		unit.Target ??= nearest;
		if (unit.Target is null)
			unit.TargetSearchWait = RetrySeconds + unit.SimId % 5 * RetryStagger;
	}
}
