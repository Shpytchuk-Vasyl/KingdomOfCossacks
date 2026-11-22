using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Склади окремо: кожен тримає свої товари; жителі беруть там, де товар є, кладуть туди, де є місце;
/// гравець бачить суми; знесений склад втрачає товари; старе збереження лягає в Ратушу.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class StorageTest
{
	private static readonly Vector3 HallAt = Vector3.Zero;
	private static readonly Vector3 ShedAt = new(20, 0, 0);

	/// <summary>Ратуша (10 на товар) у нулі й комора (5 на товар) за 20 м.</summary>
	private static (Stockpile Stock, Store Hall, Store Shed) Town()
	{
		var hall = new Store { Cap = 10, Position = HallAt };
		var shed = new Store { Cap = 5, Position = ShedAt };
		var stock = new Stockpile();
		stock.SetStores(new[] { hall, shed });
		return (stock, hall, shed);
	}

	/// <summary>Зерно лише в коморі: мірошник біля Ратуші йде по нього в комору, а не в Ратушу.</summary>
	[TestCase]
	public void TakesFromStorageThatHasIt()
	{
		var (stock, hall, shed) = Town();
		shed.Add(ResourceType.Grain, 3);
		hall.Add(ResourceType.Stone, 2);
		var nearHall = new Vector3(1, 0, 0);

		AssertThat(stock.NearestWith(nearHall, ResourceType.Grain)).IsSame(shed);
		AssertThat(stock.Nearest(nearHall)).IsSame(hall);
		// Рецепт «2 зерна + 1 камінь»: усього разом немає ніде — спершу найближчий, де є хоч щось.
		var recipe = new Dictionary<ResourceType, int> { [ResourceType.Grain] = 2, [ResourceType.Stone] = 1 };
		AssertThat(stock.NearestFor(nearHall, recipe)).IsSame(hall);
		// Каменю довезли в комору — тепер усе є в одному місці.
		shed.Add(ResourceType.Stone, 1);
		AssertThat(stock.NearestFor(nearHall, recipe)).IsSame(shed);

		AssertThat(stock.Take(shed, ResourceType.Grain, 5)).IsEqual(3);
		AssertThat(stock.Get(ResourceType.Grain)).IsEqual(0);
		AssertThat(stock.NearestWith(nearHall, ResourceType.Grain)).IsNull();
	}

	/// <summary>Ратуша повна дерева — дроворуб несе в комору; усе повне — нікуди.</summary>
	[TestCase]
	public void DeliversToStorageWithSpace()
	{
		var (stock, hall, shed) = Town();
		hall.Add(ResourceType.Wood, 10);
		var nearHall = new Vector3(1, 0, 0);

		AssertThat(stock.NearestWithSpace(nearHall, ResourceType.Wood)).IsSame(shed);
		AssertThat(stock.Put(shed, ResourceType.Wood, 7)).IsEqual(5);
		AssertThat(stock.IsFull(ResourceType.Wood)).IsTrue();
		AssertThat(stock.NearestWithSpace(nearHall, ResourceType.Wood)).IsNull();
		AssertThat(stock.Get(ResourceType.Wood)).IsEqual(15);
		AssertThat(stock.StorageCap).IsEqual(15);
	}

	/// <summary>
	/// Стайня: коні — лише в ній; звичайні склади коней не беруть. Без стайні коні чекають (стартові),
	/// купити нікуди; місткість коней — місткість стаєнь, а «до N кожного товару» стайні не рахує.
	/// </summary>
	[TestCase]
	public void HorsesLiveOnlyInStable()
	{
		var kept = new HashSet<ResourceType> { ResourceType.Horse };
		var hall = new Store { Cap = 10, Position = HallAt, Kept = kept };
		var stock = new Stockpile();
		stock.SetStores(new[] { hall });

		AssertThat(stock.HasStoreFor(ResourceType.Horse)).IsFalse();
		AssertThat(stock.Add(ResourceType.Horse, 2)).IsEqual(2);
		AssertThat(hall.Get(ResourceType.Horse)).IsEqual(0);
		AssertThat(stock.Get(ResourceType.Horse)).IsEqual(2);
		AssertThat(stock.Cap(ResourceType.Horse)).IsEqual(0);
		// Табір бере такого коня на будь-якому складі.
		var recipe = new Dictionary<ResourceType, int> { [ResourceType.Horse] = 1 };
		AssertThat(stock.NearestFor(ShedAt, recipe)).IsSame(hall);
		AssertThat(stock.Take(hall, ResourceType.Horse, 1)).IsEqual(1);
		stock.Add(ResourceType.Horse, 1);

		var stable = new Store { Cap = 4, Position = ShedAt, Only = ResourceType.Horse, Kept = kept };
		stock.SetStores(new[] { hall, stable });
		AssertThat(stable.Get(ResourceType.Horse)).IsEqual(2);
		AssertThat(stock.Cap(ResourceType.Horse)).IsEqual(4);
		AssertThat(stock.StorageCap).IsEqual(10);
		AssertThat(stock.GeneralStoreCount).IsEqual(1);
		AssertThat(stable.Free(ResourceType.Wood)).IsEqual(0);
		AssertThat(stock.NearestWithSpace(HallAt, ResourceType.Horse)).IsSame(stable);
		AssertThat(stock.NearestWithSpace(ShedAt, ResourceType.Wood)).IsSame(hall);
		AssertThat(stock.TakeUpTo(ResourceType.Horse, 5)).IsEqual(2);
		AssertThat(stock.Get(ResourceType.Horse)).IsEqual(0);
	}

	/// <summary>Миттєві оплати не губять і не подвоюють товарів: суми ті самі, що й до розкладу по складах.</summary>
	[TestCase]
	public void TotalsStayTheSame()
	{
		var (stock, hall, shed) = Town();
		AssertThat(stock.Add(ResourceType.Stone, 12)).IsEqual(12);
		AssertThat(hall.Get(ResourceType.Stone)).IsEqual(10);
		AssertThat(shed.Get(ResourceType.Stone)).IsEqual(2);
		stock.Add(ResourceType.Gold, 30);

		// Купець і ринок: Ратуша першою.
		var cost = new Dictionary<ResourceType, int> { [ResourceType.Stone] = 11, [ResourceType.Gold] = 4 };
		AssertThat(stock.CanAfford(cost)).IsTrue();
		stock.Pay(cost);
		AssertThat(hall.Get(ResourceType.Stone)).IsEqual(0);
		AssertThat(shed.Get(ResourceType.Stone)).IsEqual(1);
		AssertThat(stock.Get(ResourceType.Stone)).IsEqual(1);
		AssertThat(stock.Get(ResourceType.Gold)).IsEqual(26);

		// Житель бере з конкретного складу, повертає на найближчий з місцем — суми сходяться.
		AssertThat(stock.Take(shed, ResourceType.Stone, 1)).IsEqual(1);
		stock.Return(ShedAt, ResourceType.Stone, 1);
		AssertThat(shed.Get(ResourceType.Stone)).IsEqual(1);
		AssertThat(stock.Get(ResourceType.Stone)).IsEqual(1);
	}

	/// <summary>Комору знесено — її товари пропали; поки складу немає, товари чекають і лягають у Ратушу.</summary>
	[TestCase]
	public void LostStorageLosesItsGoods()
	{
		var (stock, hall, shed) = Town();
		hall.Add(ResourceType.Fish, 4);
		shed.Add(ResourceType.Fish, 3);
		stock.SetStores(new[] { hall });
		AssertThat(stock.Get(ResourceType.Fish)).IsEqual(4);
		AssertThat(shed.IsEmpty).IsTrue();
		AssertThat(stock.Take(shed, ResourceType.Fish, 1)).IsEqual(0);

		var early = new Stockpile();
		early.Add(ResourceType.Wood, 5);
		AssertThat(early.Get(ResourceType.Wood)).IsEqual(5);
		var newHall = new Store { Cap = 10 };
		early.SetStores(new[] { newHall });
		AssertThat(newHall.Get(ResourceType.Wood)).IsEqual(5);
		AssertThat(early.Get(ResourceType.Wood)).IsEqual(5);
	}

	/// <summary>Збереження версії 1 (один спільний склад): усе лягає в Ратушу, навіть понад місткість.</summary>
	[TestCase]
	public void OldSaveGoesIntoGuildHall()
	{
		var save = MissionSave.FromJson("{ \"version\": 1, \"stock\": { \"wood\": 14, \"bread\": 2, \"gold\": 30 } }");
		var (stock, hall, shed) = Town();
		stock.Restore(save.Stock);
		AssertThat(hall.Get(ResourceType.Wood)).IsEqual(14);
		AssertThat(hall.Get(ResourceType.Bread)).IsEqual(2);
		AssertThat(shed.IsEmpty).IsTrue();
		AssertThat(stock.Get(ResourceType.Gold)).IsEqual(30);
		AssertThat(stock.Treasury().Keys.ToList()).ContainsExactly(ResourceType.Gold);
	}
}
