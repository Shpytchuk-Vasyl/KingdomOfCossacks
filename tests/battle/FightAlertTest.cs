using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Бій своїх: смужка знає, де він; «Керувати» бере найближчого до будівлі свого воїна (не треба влучати
/// в цятку); під Контролем гра повільніша за звичайну навіть на 3×, а коли воїна відпустили, — знову як була.
/// На майданчик, що ще будується, теж нападають — його панель показує й захист, а не лише будівництво.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class FightAlertTest
{
	[After]
	public void Cleanup()
	{
		Engine.TimeScale = 1;
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 120000)]
	public async Task ControlButtonTakesNearestFighterAndSlowsTheGame()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("field_battle"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var battlefield = colony.Battlefield;
		AssertThat(battlefield.FightOf(colony.Team)).IsNull();

		var camp = colony.Buildings.First(b => b.Faction == Team.Royals && b.Def.Id == BuildingIds.RoyalBarracks);
		var cossacks = battlefield.Units.Where(u => u.Team == colony.Team && u.IsWarrior && !u.IsNaval).ToList();
		battlefield.Attack(camp, colony.Team, cossacks);
		var fight = battlefield.FightOf(colony.Team);
		AssertThat(fight).IsNotNull();
		AssertThat(fight!.Site).IsEqual(camp);

		colony.SetSpeed(3);
		AssertThat(Engine.TimeScale).IsEqual(3.0);
		var nearest = fight.All.Where(u => u.Team == colony.Team && u.IsWarrior && !u.IsNaval)
			.MinBy(u => u.GlobalPosition.DistanceSquaredTo(camp.GlobalPosition));
		AssertThat(battlefield.LocalControl.TakeControlInFight(fight)).IsTrue();
		AssertThat(battlefield.LocalControl.Controlled).IsEqual(nearest);
		AssertThat(Engine.TimeScale).IsEqualApprox(World.ControlTimeScale, 0.001);

		battlefield.LocalControl.ReleaseControl();
		AssertThat(battlefield.LocalControl.Controlled).IsNull();
		AssertThat(Engine.TimeScale).IsEqual(3.0);
	}

	[TestCase(Timeout = 120000)]
	public async Task SiteUnderConstructionShowsDefense()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("field_battle"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var battlefield = colony.Battlefield;

		var hut = colony.Balance.Get("settlement");
		var hall = colony.GuildHall!.Tile;
		var spot = Enumerable.Range(2, 8)
			.SelectMany(r => new[] { new Vector2I(r, 0), new Vector2I(0, r), new Vector2I(-r, 0), new Vector2I(0, -r) })
			.Select(o => hall + o).First(t => colony.Validate(hut, t, out _));
		AssertThat(colony.TryPlace(hut, spot)).IsTrue();
		var site = colony.World.ByTile[spot];
		AssertThat(site.State).IsEqual(BuildingState.Construction);
		battlefield.Attack(site, Team.Royals, battlefield.Units.Where(u => u.Team == Team.Royals).ToList());
		AssertThat(battlefield.FightAt(site)).IsNotNull();

		colony.Controls!.Select(site);
		await runner.Seconds(0.2);
		var panel = runner.Scene().FindChildren("*", "", true, false).OfType<BuildingPanel>().Single();
		AssertThat(panel.Building).IsEqual(site);
		AssertThat(panel.SectionNames.ToArray()).IsEqual(new[] { Text.Tr("Захист"), Text.Tr("Будівництво") });
	}
}
