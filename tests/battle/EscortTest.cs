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
/// Супровід гармашів: ціль за частоколом, у загоні гармаш — вершники йдуть з ним, а не мчать рубати стіну
/// під вежами; стіну проломили — біжать на штурм. Тест-карта «Облога»: табір Корони за частоколом з вежами.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class EscortTest
{
	[After]
	public void Cleanup()
	{
		Engine.TimeScale = 1;
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 180000)]
	public async Task CavalryWaitsWithGunnersUntilTheWallIsBreached()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("siege"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		var battlefield = colony.Battlefield;
		var outpost = colony.Buildings.First(b => b.Faction == Team.Royals && b.Def.Id == BuildingIds.RoyalBarracks);
		AssertThat(battlefield.Dispatch(outpost, colony.Team, new[] { (UnitIds.Cavalry, 2), (UnitIds.Gunner, 1) })).IsTrue();
		var fight = battlefield.FightAt(outpost)!;
		var gunner = fight.Attackers.Single(u => u.Stats.Artillery);
		var riders = fight.Attackers.Where(u => u.Stats.TypeId == UnitIds.Cavalry).ToList();
		AssertThat(gunner.PathBlocked).IsTrue();

		// Кілька секунд: вершники вже давно домчали б до частоколу, а вони — біля гармаша й стіни не рубають.
		await runner.Seconds(4);
		foreach (var rider in riders.Where(r => r.IsAlive))
		{
			AssertThat(rider.Escorting).IsTrue();
			AssertThat(rider.StructureTarget).IsNull();
			AssertThat(rider.GlobalPosition.DistanceTo(gunner.GlobalPosition)).IsLess(6f);
		}

		// Частокіл і вежі впали — дорога відкрита: гармаш це бачить (шукає шлях раз на 3 с), супровід іде на штурм.
		foreach (var wall in colony.World.Buildings.Where(b => b.Faction == Team.Royals && b.IsStructure).ToList())
			wall.TakeStructureDamage(1_000_000f);
		// Чекаємо до результату, а не фіксований час; межа — з запасом: гармаш шукає шлях раз на 3 с.
		AssertThat(await runner.Until(() => riders.Where(r => r.IsAlive).All(r => !r.Escorting), 36)).IsTrue();
	}
}
