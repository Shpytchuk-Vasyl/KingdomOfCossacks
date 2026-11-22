using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Military;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Підтримка кобзаря: свій воїн у колі пісні (не далі за дальність кобзаря) б'є сильніше й тримає більше,
/// поза колом — як завжди; два кобзарі не складаються; поза боєм підтримка знімається; Ганна про це каже.
/// Переконаний ворог радує місто кобзаря.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class KobzarTest
{
	private const float Hit = 30f;

	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	[TestCase(Timeout = 120000)]
	public async Task SupportOnlyInsideSongRadius()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("kharakternyk"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var battlefield = colony.Battlefield;
		var rules = FightRules.From(colony.Balance.Military);
		AssertThat(rules.KobzarDamageBonus).IsGreater(0f);
		AssertThat(rules.KobzarHealthBonus).IsGreater(0f);

		var cossacks = battlefield.Units.Where(u => u.Team == colony.Team && u.Stats.TypeId == UnitIds.Cossack).ToList();
		AssertThat(cossacks.Count).IsEqual(2);
		var (near, far) = (cossacks[0], cossacks[1]);
		var home = (Building)near.Home!;
		var kobzar = battlefield.SpawnUnit(colony.Team, UnitIds.Kobzar, home);
		var second = battlefield.SpawnUnit(colony.Team, UnitIds.Kobzar, home);
		float reach = kobzar.Stats.Range;
		var center = kobzar.GlobalPosition;
		second.GlobalPosition = center;
		near.GlobalPosition = center + new Vector3(reach - 0.5f, 0f, 0f);
		far.GlobalPosition = center + new Vector3(0f, 0f, reach + 1f);
		AssertThat(Advisor.Conditions["kobzar_support"](colony)).IsFalse();

		// У колі — бонус, поза колом — нічого; сам кобзар не воїн, але знає, що грає своїм.
		Fight.ApplySupport(new List<Unit> { kobzar, near, far }, rules);
		AssertThat(near.Inspired).IsTrue();
		AssertThat(near.DamageMultiplier).IsEqualApprox(1f + rules.KobzarDamageBonus, 0.0001f);
		AssertThat(near.EffectiveDamage).IsEqualApprox(near.Stats.Damage * (1f + rules.KobzarDamageBonus), 0.001f);
		AssertThat(far.Inspired).IsFalse();
		AssertThat(far.DamageMultiplier).IsEqual(1f);
		AssertThat(kobzar.Inspired).IsFalse();
		AssertThat(kobzar.Inspiring).IsTrue();
		AssertThat(Advisor.Conditions["kobzar_support"](colony)).IsTrue();

		// Здоров'я: влучання по воїну в колі ділиться на 1 + бонус, поза колом — повне.
		float nearHp = near.Hp, farHp = far.Hp;
		near.TakeDamage(Hit);
		far.TakeDamage(Hit);
		AssertThat(nearHp - near.Hp).IsEqualApprox(Hit / (1f + rules.KobzarHealthBonus), 0.001f);
		AssertThat(farHp - far.Hp).IsEqualApprox(Hit, 0.001f);

		// Два кобзарі поруч — бонус той самий, не подвійний.
		Fight.ApplySupport(new List<Unit> { kobzar, second, near, far }, rules);
		AssertThat(near.DamageMultiplier).IsEqualApprox(1f + rules.KobzarDamageBonus, 0.0001f);
		AssertThat(far.Inspired).IsFalse();

		// Кобзар відійшов — підтримки немає, влучання знову повне.
		kobzar.GlobalPosition = center + new Vector3(-reach - 1f, 0f, 0f);
		Fight.ApplySupport(new List<Unit> { kobzar, near, far }, rules);
		AssertThat(near.Inspired).IsFalse();
		AssertThat(near.DamageMultiplier).IsEqual(1f);
		AssertThat(kobzar.Inspiring).IsFalse();
		nearHp = near.Hp;
		near.TakeDamage(Hit);
		AssertThat(nearHp - near.Hp).IsEqualApprox(Hit, 0.001f);

		// Вийшов з бою — підтримка знімається, хоч кобзар і поруч.
		kobzar.GlobalPosition = center;
		Fight.ApplySupport(new List<Unit> { kobzar, near }, rules);
		AssertThat(near.Inspired).IsTrue();
		AssertThat(kobzar.Inspiring).IsTrue();
		var fight = new Fight(home, colony.Team);
		fight.Leave(near);
		fight.Leave(kobzar);
		AssertThat(near.Inspired).IsFalse();
		AssertThat(near.DamageMultiplier).IsEqual(1f);
		// І кобзар удома вже не грає.
		AssertThat(kobzar.Inspiring).IsFalse();
	}

	/// <summary>Поле бою лише повідомляє, що кобзар переконав ворога (сигнал Persuaded); радіє місто кобзаря, а не чуже.</summary>
	[TestCase(Timeout = 120000)]
	public async Task PersuasionCheersOnlyTheKobzarsCity()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("kharakternyk"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		float converted = colony.Balance.Military.Happiness.Converted;
		AssertThat(converted).IsGreater(0f);

		// Переконала Корона (міста не має) — настрій міста гравця не змінюється.
		colony.Battlefield.EmitSignal(Battlefield.SignalName.Persuaded, (int)Team.Royals);
		AssertThat(colony.Mood.Entries.Any(e => e.Source == MoodSource.Propaganda)).IsFalse();

		colony.Battlefield.EmitSignal(Battlefield.SignalName.Persuaded, (int)colony.Team);
		AssertThat(colony.Mood.Entries.Where(e => e.Source == MoodSource.Propaganda).Select(e => e.Amount).ToList())
			.ContainsExactly(converted);
	}
}
