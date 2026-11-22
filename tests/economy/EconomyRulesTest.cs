using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>Правила економіки й кампанії, які легко зламати непомітно.</summary>
[TestSuite]
[RequireGodotRuntime]
public class EconomyRulesTest
{
	/// <summary>Місто з одним складом (Ратушею) на cap кожного товару.</summary>
	private static Stockpile OneStore(int cap)
	{
		var stock = new Stockpile();
		stock.SetStores(new[] { new Store { Cap = cap } });
		return stock;
	}

	[TestCase]
	public void StockpileStopsAtCapButGoldDoesNot()
	{
		var stock = OneStore(10);
		AssertThat(stock.Add(ResourceType.Wood, 15)).IsEqual(10);
		AssertThat(stock.IsFull(ResourceType.Wood)).IsTrue();
		AssertThat(stock.Add(ResourceType.Gold, 500)).IsEqual(500);
	}

	[TestCase]
	public void PayingRequiresAffording()
	{
		var stock = OneStore(10);
		stock.Add(ResourceType.Wood, 3);
		var cost = new Dictionary<ResourceType, int> { [ResourceType.Wood] = 4 };
		AssertThat(stock.CanAfford(cost)).IsFalse();
		stock.Add(ResourceType.Wood, 1);
		AssertThat(stock.CanAfford(cost)).IsTrue();
		stock.Pay(cost);
		AssertThat(stock.Get(ResourceType.Wood)).IsEqual(0);
	}

	/// <summary>Гравець бачить, чого саме бракує, а не просто «не вистачає ресурсів».</summary>
	[TestCase]
	public void MissingNamesWhatAndHowMuch()
	{
		var stock = OneStore(10);
		stock.Add(ResourceType.Wood, 5);
		stock.Add(ResourceType.Stone, 1);
		var cost = new Dictionary<ResourceType, int> { [ResourceType.Wood] = 4, [ResourceType.Stone] = 3, [ResourceType.Steel] = 1 };
		AssertThat(stock.Missing(cost)).IsEqual("Камінь 2, Залізо 1");
	}

	/// <summary>
	/// Правило різної їжі (happiness.monotonous_meal; у балансі вимкнене): господиня несе найсмачнішу з наявних страв,
	/// але не ту, що їли минулого разу; якщо в місті лише одна страва — ту саму (і тоді трапеза засмучує).
	/// </summary>
	[TestCase]
	public void HouseholdWantsADifferentMealEachTime()
	{
		var meals = new List<MealDef> { Meal("fish", 1), Meal("meat", 2), Meal("bread", 3) };
		static bool All(ResourceType _) => true;
		static bool OnlyFish(ResourceType food) => food == ResourceType.Fish;

		AssertThat(Colony.PickMeal(meals, null, All)!.FoodType).IsEqual(ResourceType.Fish);
		AssertThat(Colony.PickMeal(meals, ResourceType.Fish, All)!.FoodType).IsEqual(ResourceType.Meat);
		AssertThat(Colony.PickMeal(meals, ResourceType.Meat, All)!.FoodType).IsEqual(ResourceType.Fish);
		AssertThat(Colony.PickMeal(meals, ResourceType.Fish, OnlyFish)!.FoodType).IsEqual(ResourceType.Fish);
		AssertThat(Colony.PickMeal(meals, ResourceType.Fish, _ => false)).IsNull();
	}

	private static MealDef Meal(string food, int happiness)
	{
		var meal = new MealDef { Food = food, Happiness = happiness };
		meal.Resolve();
		return meal;
	}

	/// <summary>Розклад настрою — сума змін за кожним джерелом лише за останню добу.</summary>
	[TestCase]
	public void HappinessLogSumsLastDayBySource()
	{
		var log = new HappinessLog();
		log.Add(1.0f, MoodSource.Hunger, -3);
		log.Add(2.2f, MoodSource.Hunger, -3);
		log.Add(2.5f, MoodSource.Hunger, -3);
		log.Add(2.6f, MoodSource.Meals, 2);
		log.Add(2.7f, MoodSource.Weather, 0);
		var lastDay = log.LastDay(3.0f);
		AssertThat(lastDay[MoodSource.Hunger]).IsEqual(-6f);
		AssertThat(lastDay[MoodSource.Meals]).IsEqual(2f);
		AssertThat(lastDay.ContainsKey(MoodSource.Weather)).IsFalse();
	}

	[TestCase]
	public void MerchantTradesOneUnitAtFixedPrice()
	{
		var balance = EconomyBalance.Load();
		var merchant = new Merchant(balance.Merchant);
		merchant.Update(balance.Merchant.FirstDay);
		AssertThat(merchant.IsPresent).IsTrue();

		var stock = OneStore(10);
		stock.Add(ResourceType.Gold, 100);
		int price = merchant.Price(ResourceType.Stone);
		AssertThat(merchant.TryBuy(stock, ResourceType.Stone, out _)).IsTrue();
		AssertThat(stock.Get(ResourceType.Stone)).IsEqual(1);
		AssertThat(stock.Get(ResourceType.Gold)).IsEqual(100 - price);

		AssertThat(merchant.TrySell(stock, ResourceType.Stone, out _)).IsTrue();
		AssertThat(stock.Get(ResourceType.Gold)).IsEqual(100);
	}

	[TestCase]
	public void MerchantExplainsWhyNot()
	{
		var balance = EconomyBalance.Load();
		var merchant = new Merchant(balance.Merchant);
		merchant.Update(balance.Merchant.FirstDay);
		var stock = OneStore(10);
		AssertThat(merchant.TryBuy(stock, ResourceType.Stone, out string reason)).IsFalse();
		AssertThat(reason).IsEqual("Не вистачає золота");
	}

	[TestCase]
	public void RegionsOpenOnlyNextToConquered()
	{
		var campaign = CampaignDef.Load();
		var state = new CampaignState { Persistent = false };
		var start = campaign.Regions.Find(r => r.Start)!;
		var neighbor = campaign.Regions.Find(r => campaign.AreNeighbors(start, r))!;

		AssertThat(state.IsAvailable(start, campaign)).IsTrue();
		AssertThat(state.IsAvailable(neighbor, campaign)).IsFalse();
		state.Conquered.Add(start.Id);
		AssertThat(state.IsAvailable(neighbor, campaign)).IsTrue();
		AssertThat(state.ResearchCap).IsEqual(1);
	}

	/// <summary>Наука на межі (тут — найвищий рівень): школа не бере ні золота, ні меду, бо очки вже нікуди не підуть.</summary>
	[TestCase(Timeout = 120000)]
	public async Task SchoolSpendsNothingAtResearchCap()
	{
		try
		{
			GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("crowded"));
			using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
			var colony = runner.Scene().GetNode<Colony>("Colony");
			colony.AutosaveEnabled = false;
			await runner.Seconds(0.5);
			AssertThat(colony.ResearchCapped).IsTrue();

			var school = colony.Buildings.First(b => b.Faction == colony.Team && b.Def.Id == "school");
			if (school.Assigned.Count == 0)
			{
				colony.RemoveWorker(colony.Buildings.First(b => b.Faction == colony.Team && b != school && b.Assigned.Count > 0));
				AssertThat(colony.AddWorker(school)).IsTrue();
			}

			// Півхвилини гри: досить, щоб працівник школи сходив на склад по 5 золота й мед і сів з ними за науку.
			int held = 0;
			for (int i = 0; i < 60; i++)
			{
				await runner.Seconds(0.5);
				foreach (var worker in school.Assigned)
					worker.CollectHoldings((resource, amount) => held += resource is ResourceType.Gold or ResourceType.Mead ? amount : 0, (_, _) => { });
			}
			AssertThat(school.Assigned.Count).IsGreater(0);
			AssertThat(held).IsEqual(0);
		}
		finally
		{
			GameSession.Instance.EndMission();
		}
	}
}
