using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Кобзар у бою: підсилює своїх у колі пісні, тримається біля своїх воїнів, а без них — переконує ворогів скласти зброю.
/// </summary>
public sealed partial class Fight
{
	/// <summary>Кобзар, що підтримує своїх, раз на стільки секунд дивиться, де найближчий свій воїн (<see cref="KeepNearTroops"/>).</summary>
	private const float FollowSeconds = 1f;
	/// <summary>Ближче за цю частку кола пісні до свого воїна кобзар стоїть і грає, далі — підходить.</summary>
	private const float KeepFraction = 0.6f;

	private float _persuade;

	/// <summary>
	/// Підтримка кобзаря: свій воїн у колі пісні — не далі за дальність кобзаря (Stats.Range, те саме коло, що видно
	/// довкола керованого кобзаря) — б'є сильніше й тримає більше (kobzar_damage_bonus / kobzar_health_bonus).
	/// Кілька кобзарів поруч не складаються: бонус один. Кобзар і воїн на борту чайки — не на полі, тож ні те, ні те.
	/// Так само для нападників і захисників, гравця й суперників ШІ. Щотику фізики, тому простим циклом:
	/// кобзарів у бою одиниці, тож це лише кілька порівнянь відстані на воїна.
	/// </summary>
	internal static void ApplySupport(List<Unit> side, FightRules rules)
	{
		foreach (var kobzar in side)
		{
			if (kobzar.Role == UnitRole.Kobzar)
				kobzar.Inspiring = false;
		}
		foreach (var warrior in side)
		{
			if (!warrior.IsWarrior)
				continue;
			bool inspired = false;
			if (!warrior.IsAboard)
			{
				foreach (var kobzar in side)
				{
					if (kobzar.Role == UnitRole.Kobzar && kobzar.IsAlive && !kobzar.IsAboard
						&& FlatDistance(kobzar.GlobalPosition, warrior.GlobalPosition) <= kobzar.Stats.Range)
					{
						inspired = true;
						kobzar.Inspiring = true;
					}
				}
			}
			warrior.SetSupport(inspired, rules.KobzarDamageBonus, rules.KobzarHealthBonus);
		}
	}

	private static bool HasWarrior(List<Unit> side) => side.Exists(u => u.IsWarrior);

	/// <summary>Кобзар, поруч з яким є свої воїни (sideArmed), не б'ється, а підтримує їх здалеку.</summary>
	private static bool IsSupporting(Unit unit, bool sideArmed) => unit.Role == UnitRole.Kobzar && sideArmed;

	/// <summary>
	/// Кобзар, що підтримує своїх, не йде під саму будівлю (туди б'ють вежі, і в колі пісні нікого), а тримається біля
	/// найближчого свого воїна — за пів кола пісні від нього, зі свого боку. Раз на ~1 с (шлях щотику шукати дорого),
	/// без випадковості — однаково в кожній копії мережевої гри.
	/// </summary>
	private static void KeepNearTroops(Unit kobzar, List<Unit> friends, float dt)
	{
		if (kobzar.TargetSearchWait > 0)
		{
			kobzar.TargetSearchWait -= dt;
			return;
		}
		kobzar.TargetSearchWait = FollowSeconds + kobzar.SimId % 5 * RetryStagger;
		var position = kobzar.GlobalPosition;
		Unit? nearest = null;
		float nearestDistance = float.MaxValue;
		foreach (var friend in friends)
		{
			if (!friend.IsWarrior || friend.IsAboard)
				continue;
			float distance = FlatDistance(friend.GlobalPosition, position);
			if (distance < nearestDistance)
			{
				nearest = friend;
				nearestDistance = distance;
			}
		}
		if (nearest is null)
			return;
		float reach = kobzar.Stats.Range;
		if (nearestDistance <= reach * KeepFraction)
		{
			kobzar.StopMarching();
			return;
		}
		var away = new Vector3(position.X - nearest.GlobalPosition.X, 0f, position.Z - nearest.GlobalPosition.Z) / nearestDistance;
		kobzar.MarchTo(nearest.GlobalPosition + away * (reach * 0.5f));
	}

	/// <summary>Раз на persuade_interval кобзарі без своїх воїнів пробують переконати ворога — спершу нападників, потім захисників.</summary>
	private void PersuadeInTurn(List<Unit> attackers, List<Unit> defenders, FightRules rules, List<Unit> converted, float dt)
	{
		_persuade += dt;
		if (_persuade < rules.PersuadeInterval)
			return;
		_persuade = 0;
		Persuade(attackers, defenders, rules, converted);
		Persuade(defenders, attackers, rules, converted);
	}

	/// <summary>Кобзар без своїх воїнів переконує свого суперника скласти зброю.</summary>
	private static void Persuade(List<Unit> side, List<Unit> enemies, FightRules rules, List<Unit> converted)
	{
		bool armed = HasWarrior(side);
		foreach (var kobzar in side)
		{
			if (kobzar.Role != UnitRole.Kobzar || IsSupporting(kobzar, armed))
				continue;
			if (kobzar.Target is { IsAlive: true } target && enemies.Contains(target)
				&& target.IsWarrior && GD.Randf() < rules.PersuadeChance)
				converted.Add(target);
		}
	}
}
