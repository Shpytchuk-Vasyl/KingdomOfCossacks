using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Попередження над будівлею не застаріває: причину тримає працівник, що стоїть, і вона триває, лише поки умова є
/// і поки він на цій роботі.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class WorkWarningTest
{
	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	/// <summary>
	/// Обійстя: «Склад повний» знімається, щойно на складі є місце; «Поле відростає» йде разом із польовиком, а новий
	/// працівник (м'ясник) його не успадковує.
	/// </summary>
	[TestCase(Timeout = 180000)]
	public async Task WarningLastsOnlyWhileItsWorkerIsStuck()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("one_farm"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var farm = colony.Buildings.First(b => b.Faction == colony.Team && b.Def.Id == BuildingIds.Farm);
		for (int i = farm.Assigned.Count; i < 2; i++)
			AssertThat(colony.AddWorker(farm)).IsTrue();
		AssertThat(farm.Assigned.Count).IsEqual(2);

		// Зерна на складах по край: польовик жне, а класти нікуди.
		colony.Stock.Add(ResourceType.Grain, 1000);
		AssertThat(await runner.Until(() => farm.Warning == BuildingWarning.StorageFull, 60)).IsTrue();
		colony.Stock.Pay(new Dictionary<ResourceType, int> { [ResourceType.Grain] = 10 });
		AssertThat(await runner.Until(() => farm.Warning == BuildingWarning.None, 10)).IsTrue();

		farm.TakeFieldGrain(farm.FieldGrain);
		AssertThat(await runner.Until(() => farm.Warning == BuildingWarning.FieldRegrowing, 30)).IsTrue();
		colony.RemoveWorker(farm);
		colony.RemoveWorker(farm);
		AssertThat(farm.Warning).IsEqual(BuildingWarning.None);
		AssertThat(colony.AddWorker(farm)).IsTrue();
		await runner.Seconds(3);
		AssertThat(farm.Warning).IsEqual(BuildingWarning.None);
	}
}
