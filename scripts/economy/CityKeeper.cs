using System.Collections.Generic;
using System.Linq;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Те, що робить за гравця будь-який автоматичний господар міста — штучний суперник (<see cref="AiPlayer"/>) і бот
/// автотесту (Debug.EconomyAutoTest): чи вистачить матеріалів з урахуванням початих майданчиків і як розставити
/// працівників. Лише через публічні методи міста — так само, як натискав би гравець (у мережевій грі це накази).
/// </summary>
public static class CityKeeper
{
	/// <summary>
	/// Чи вистачає на складах на cost і ще на все, чого чекають початі майданчики міста: інакше будови розтягуються без
	/// кінця, бо будівельники розносять матеріали по всіх.
	/// </summary>
	public static bool CanAffordWithSites(Colony colony, IReadOnlyDictionary<ResourceType, int> cost)
	{
		var reserved = new Dictionary<ResourceType, int>();
		foreach (var site in colony.Buildings.Where(b => b.Faction == colony.Team && b.State == BuildingState.Construction))
		{
			foreach (var (resource, amount) in site.PendingMaterials())
				reserved[resource] = reserved.GetValueOrDefault(resource) + amount;
		}
		return cost.All(kv => colony.Stock.Get(kv.Key) - reserved.GetValueOrDefault(kv.Key) >= kv.Value);
	}

	/// <summary>
	/// Як гравець: будівництво стоїть — знімає працівника з виробництва (лісоруба — останнім: без дерева стоїть усе);
	/// хліба менше за minBreadForTroops — не вчить воїнів (жителі важливіші); вільні жителі — на порожні робочі місця
	/// (accepts — куди можна: штучний суперник сам вирішує, скільки людей у школі й таборі).
	/// </summary>
	public static void BalanceWorkers(Colony colony, int minBreadForTroops, System.Func<Building, bool>? accepts = null)
	{
		var production = colony.Buildings
			.Where(b => b.Faction == colony.Team && b.State == BuildingState.Active && b.LevelDef.Productions.Count > 0)
			.ToList();
		if (colony.HasStalledSites)
		{
			var busy = production.Where(b => b.Assigned.Count > 0).OrderBy(b => b.LevelDef.Productions.Exists(p => p.FromForest) ? 1 : 0).FirstOrDefault();
			if (colony.Townies.All(t => !t.IsFree) && busy is not null)
				colony.RemoveWorker(busy);
			return;
		}

		bool breadLow = colony.Stock.Get(ResourceType.Bread) < minBreadForTroops;
		static bool TrainsTroops(Building b) => b.LevelDef.Productions.Any(p => p.IsUnit);
		if (breadLow && production.FirstOrDefault(b => TrainsTroops(b) && b.Assigned.Count > 0) is { } recruiting)
			colony.RemoveWorker(recruiting);
		if (colony.Townies.Any(t => t.IsFree)
			&& production.FirstOrDefault(b => b.Assigned.Count < b.MaxAssigned && !(breadLow && TrainsTroops(b)) && (accepts?.Invoke(b) ?? true)) is { } open)
			colony.AddWorker(open);
	}
}
