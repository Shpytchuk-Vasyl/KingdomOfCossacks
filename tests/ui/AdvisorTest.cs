using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Навчання Ганни (Чигирин): крок з after мовчить, доки умову не виконано; ціль build з level — будівля
/// щонайменше цього рівня; «Показати» кроку з select веде до нашої будівлі й відкриває її панель.
/// Підказка до ситуації чекає свої hold ігрових секунд і на ×3 не вискакує втричі раніше.
/// Тест-карта «Ланцюжки»: наука 4, Рудня (Каменоломня 2-го рівня) уже стоїть.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class AdvisorTest
{
	[After]
	public void Cleanup()
	{
		Engine.TimeScale = 1;
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 120000)]
	public async Task StepWaitsForAfterThenSelectsBuilding()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("chains"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		var quarry = colony.Buildings.First(b => b.Faction == colony.Team && b.Def.Id == "quarry");
		AssertThat(quarry.Level).IsEqual(2);
		AssertThat(Built("quarry", 2).Evaluate(colony).Done).IsTrue();
		AssertThat(Built("quarry", 3).Evaluate(colony).Done).IsFalse();

		int gold = colony.Stock.Get(ResourceType.Gold);
		var steps = new List<AdvisorStepDef>
		{
			// Чекає, доки золота стане вдвічі більше, — тоді «Далі».
			new() { Text = "Крок після умови", After = new GoalDef { Type = GoalType.Resource, Resource = "gold", Amount = gold * 2 + 1 } },
			// Ще не виконано (3-й рівень) — «Показати» веде до Рудні.
			new() { Text = "Крок із вибором", Done = Built("quarry", 3), Select = "quarry" },
		};
		var advisor = new Advisor(colony, _ => { }, steps);
		runner.Scene().AddChild(advisor);
		await runner.Seconds(0.15);

		advisor.Tick();
		AssertThat(advisor.ShownText).IsEmpty();

		colony.Stock.Add(ResourceType.Gold, gold + 1);
		advisor.Tick();
		AssertThat(advisor.ShownText).IsEqual("Крок після умови");

		advisor.Next();
		AssertThat(advisor.ShownText).IsEqual("Крок із вибором");
		advisor.ShowBuilding();
		AssertThat(colony.Controls!.Selected).IsEqual(quarry);
		AssertThat(colony.Camera.Target).IsEqual(quarry.GlobalPosition);
		advisor.Tick();
		AssertThat(advisor.ShownText).IsEqual("Крок із вибором");
	}

	[TestCase(Timeout = 120000)]
	public async Task TipHoldCountsGameSecondsOnceAtTripleSpeed()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("chains"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		var tip = new AdvisorTipDef { When = "merchant", Text = "Купець у місті" };
		// Перевірки тут кличе тест, а не _Process: так видно, скільки ігрового часу додає кожна.
		var advisor = new Advisor(colony, _ => { }, new List<AdvisorStepDef>(), new List<AdvisorTipDef> { tip })
		{
			ProcessMode = Node.ProcessModeEnum.Disabled,
		};
		runner.Scene().AddChild(advisor);
		await runner.Seconds(0.15);
		colony.Merchant.Restore(new MerchantSave { IsPresent = true, LeaveDay = colony.Day + 99 });

		try
		{
			// На ×3 перевірки йдуть утричі частіше, але кожна — ті самі CheckInterval ігрових секунд: hold 15 с —
			// це 60 перевірок, а не 20.
			Engine.TimeScale = 3;
			int checks = Mathf.RoundToInt(Advisor.TipHoldSeconds / Advisor.CheckInterval);
			for (int i = 1; i < checks; i++)
				advisor.Tick();
			AssertThat(advisor.ShownText).IsEmpty();
			advisor.Tick();
			AssertThat(advisor.ShownText).IsEqual("Купець у місті");
		}
		finally
		{
			Engine.TimeScale = 1;
		}
	}

	private static GoalDef Built(string building, int level) =>
		new() { Type = GoalType.Build, Building = building, Level = level, Amount = 1 };
}
