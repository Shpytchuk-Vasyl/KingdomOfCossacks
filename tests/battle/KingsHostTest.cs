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
/// Похід короля: на 60-й день — коронне військо в 1,5 раза більше за наших воїнів, одразу на три будівлі
/// різних видів з найважливіших (ринок, кузня, ферма…), не на Ратушу; військо — без дому, у збереженні — з позначкою.
/// Тест-карта «Тісно»: у нас 3 козаки, 2 гармаші, 2 вершники (7 воїнів), чайка й 2 кобзарі.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class KingsHostTest
{
	/// <summary>Цілі походу на тест-карті — за чергою king.targets.</summary>
	private static readonly string[] ExpectedTargets = { "market", "forge", "farm" };

	[After]
	public void Cleanup()
	{
		Engine.TimeScale = 1;
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 120000)]
	public async Task KingMarchesOnKeyBuildingsWithHalfAgainOurArmy()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("crowded"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		var battlefield = colony.Battlefield;
		int ours = battlefield.AllUnits.Count(u => u.Team == colony.Team && u.IsWarrior);
		AssertThat(ours).IsEqual(7);
		var def = colony.Balance.King;
		AssertThat(def.EveryDays).IsEqual(60);

		colony.World.King!.March(60);
		var host = battlefield.Units.Where(u => u.KingsHost).ToList();
		AssertThat(host.Count).IsEqual(11);
		AssertThat(host.All(u => u.Team == Team.Royals && u.Home is null && u.Fight is not null)).IsTrue();

		var sites = battlefield.Fights.Where(f => f.Attackers.Any(u => u.KingsHost)).Select(f => (Building)f.Site).ToList();
		AssertThat(sites.Count).IsEqual(3);
		AssertThat(sites.Select(s => s.Def.Id).ToArray()).IsEqual(ExpectedTargets);
		AssertThat(sites.All(s => s.Faction == colony.Team)).IsTrue();

		// Збереження пам'ятає, хто з походу.
		var save = colony.CaptureSave();
		AssertThat(save.Units.Count(u => u.King)).IsEqual(11);
	}
}
