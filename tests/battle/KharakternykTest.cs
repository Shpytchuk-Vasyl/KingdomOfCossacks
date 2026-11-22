using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Характерник: морок ховає його від ворогів і спадає сам, половина куль його не бере, у Курені — не більше одного.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class KharakternykTest
{
	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	[TestCase(Timeout = 120000)]
	public async Task MorokHidesWardTurnsBulletsAndOnePerBarracks()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("kharakternyk"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var battlefield = colony.Battlefield;
		var kharakternyk = battlefield.Units.Single(u => u.Stats.TypeId == UnitIds.Kharakternyk);
		var royal = battlefield.Units.First(u => u.Team == Team.Royals);
		AssertThat(kharakternyk.Stats.Ability).IsEqual("morok");
		AssertThat(kharakternyk.Stats.BulletWard).IsEqual(0.5f);

		// Морок: хто цілився — губить ціль; удруге одразу не вмикається; за ability_seconds спадає сам.
		royal.Target = kharakternyk;
		AssertThat(kharakternyk.UseAbility()).IsTrue();
		AssertThat(kharakternyk.IsHidden).IsTrue();
		AssertThat(royal.Target).IsNull();
		AssertThat(kharakternyk.UseAbility()).IsFalse();
		AssertThat(kharakternyk.AbilityCooldownLeft).IsGreater(0f);
		// Свій бачить його напівпрозорим.
		var meshes = kharakternyk.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.Visible).ToList();
		AssertThat(meshes.Count).IsGreater(0);
		AssertThat(meshes.Any(m => m.Transparency > 0.5f)).IsTrue();
		await runner.Seconds(kharakternyk.Stats.AbilitySeconds + 0.5);
		AssertThat(kharakternyk.IsHidden).IsFalse();
		AssertThat(meshes.All(m => m.Transparency == 0f)).IsTrue();

		// Заговорений: зі 200 куль по пів одиниці шкоди влучає приблизно половина.
		float before = kharakternyk.Hp;
		var at = kharakternyk.GlobalPosition + new Vector3(0.3f, 0.5f, 0f);
		for (int i = 0; i < 200; i++)
		{
			var bullet = new Bullet();
			bullet.Setup(battlefield, Team.Royals, 0.5f, Vector3.Left * 18f, 9f);
			battlefield.AddChild(bullet);
			bullet.GlobalPosition = at;
		}
		await runner.Seconds(0.35);
		float lost = before - kharakternyk.Hp;
		AssertThat(lost).IsBetween(25f, 75f);

		// Один на будівлю: поки свій живий, ще одного там не вчать; козаків — вчать.
		var home = (Building)kharakternyk.Home!;
		var productions = colony.Balance.Get("barracks").Levels[1].Productions;
		AssertThat(colony.HasRoomFor(home, productions.Single(p => p.Unit == UnitIds.Kharakternyk))).IsFalse();
		AssertThat(colony.HasRoomFor(home, productions.First(p => p.Unit == UnitIds.Cossack))).IsTrue();
	}
}
