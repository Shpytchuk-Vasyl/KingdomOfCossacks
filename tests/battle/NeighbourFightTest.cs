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
/// Радіус сутички: поруч б'ються за дві будівлі — жовнір, що облягає хату без захисників, кидається на нашого
/// козака, який поруч боронить ринок, хоч той і з іншого бою. Тест-карта «Пісочниця»: Ратуша, комора, хата, криниця, ринок.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class NeighbourFightTest
{
	[After]
	public void Cleanup()
	{
		Engine.TimeScale = 1;
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 120000)]
	public async Task BesiegerAttacksDefenderOfTheNeighbouringFight()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("sandbox"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		var battlefield = colony.Battlefield;
		var market = colony.Buildings.First(b => b.Def.Id == "market");
		var hut = colony.Buildings.First(b => b.Def.Id == "settlement");

		// Бій за ринок: наш козак (приписаний до ринку) стає на захист сам.
		var cossack = battlefield.SpawnUnit(colony.Team, UnitIds.Cossack, market);
		var royal = battlefield.SpawnAt(Team.Royals, UnitIds.Royal, market.GlobalPosition + new Vector3(2, 0, 0));
		battlefield.Attack(market, Team.Royals, new[] { royal });
		AssertThat(cossack.Fight).IsEqual(battlefield.FightAt(market));

		// Бій за хату: захисників немає (козак уже в іншому бою) — облога.
		var besieger = battlefield.SpawnAt(Team.Royals, UnitIds.Royal, hut.GlobalPosition + new Vector3(1, 0, 1));
		battlefield.Attack(hut, Team.Royals, new[] { besieger });
		var hutFight = battlefield.FightAt(hut)!;
		AssertThat(hutFight.Defenders.Count).IsEqual(0);

		// Козак — за 3 м від облягача: той кидається на нього.
		cossack.GlobalPosition = besieger.GlobalPosition + new Vector3(3, 0, 0);
		await runner.Seconds(0.5);
		AssertThat(besieger.Target).IsEqual(cossack);
	}
}
