using System;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Будівельник: носить матеріали на майданчик (і рубає дерево, коли його немає), будує.
/// </summary>
public partial class Townie
{
	private void ThinkBuilder(Building site)
	{
		// Майданчик чекав матеріалів: щойно все є на складах (купили, привезли), знак знімається одразу, а не коли
		// хтось дійде до складу; бракує й далі — напис каже, чого саме тепер.
		if (site.Warning == BuildingWarning.Missing)
			CheckSiteMaterials(site);

		if (_deliveryItem is { } item)
		{
			if (_carry is null)
				FetchMaterial(site, item);
			else
			{
				// Матеріал кладе там, де потім будуватиме сам, — біля майданчика, а не посеред нього.
				GoToSpot(site, site.BuildSpot(this), () =>
				{
					site.Deliver();
					_deliveryItem = null;
					SetCarry(null, 0);
				});
			}
			return;
		}

		if (site.TryTakeDeliveryItem(out var next))
		{
			_deliveryItem = next;
			return;
		}

		var spot = site.BuildSpot(this);
		if (!IsAt(spot.Position))
			GoToSpot(site, spot, null);
		else if (site.AllDelivered)
		{
			Face(spot.Yaw);
			Pose(spot.Clip);
			Wait(BuildTick, () =>
			{
				// Не кожен удар молотка — інакше будова звучить як кулемет. Кидок — з генератора симуляції, тож робиться
				// на кожному пристрої: умова від пристрою (звук вимкнено, будову не видно) зсунула б усі наступні кидки.
				if (GD.Randf() < 0.3f)
					Audio.AudioManager.Play(Audio.Sound.Hammer, site.GlobalPosition);
				site.AddBuildWork(BuildTick);
			});
		}
		else
			Wait(BuildTick, null); // інші будівельники ще несуть матеріали
	}

	/// <summary>
	/// Матеріал для майданчика — з найближчого складу, де він є (золото — зі скарбниці, тож з найближчого будь-якого).
	/// Ніде немає — матеріал повертається в чергу (інший будівельник візьметься за те, що є), над майданчиком «бракує».
	/// </summary>
	private void FetchMaterial(Building site, ResourceType item)
	{
		if (item == ResourceType.Wood && TryChopForSite(site))
			return;

		var stock = Colony.Stock;
		var storage = item == ResourceType.Gold
			? (stock.Get(ResourceType.Gold) > 0 ? stock.Nearest(GlobalPosition) : null)
			: stock.NearestWith(GlobalPosition, item);
		if (storage is null)
		{
			site.ReturnDeliveryItem(item);
			_deliveryItem = null;
			CheckSiteMaterials(site);
			Wait(2f, null);
			return;
		}

		GoToStore(storage, () =>
		{
			// Поки йшов, хтось забрав — наступний Think шукатиме деінде.
			if (stock.Take(storage, item, 1) == 0)
				return;
			SetCarry(item, 1);
			if (site.Warning == BuildingWarning.Missing)
				CheckSiteMaterials(site);
		});
	}

	/// <summary>Чи вистачає на складах того, що майданчику ще несуть: так — знак знято, ні — чого саме бракує.</summary>
	private void CheckSiteMaterials(Building site)
	{
		var stock = Colony.Stock;
		var pending = site.PendingMaterials();
		if (stock.CanAfford(pending))
			site.ClearSiteMissing();
		else
			site.SetSiteMissing(stock.Missing(pending), stock.FirstMissing(pending));
	}

	/// <summary>
	/// Лісоруба (будівлю, що рубає ліс) будують з дерева, зрубаного поруч, а не з комори: будівельник іде
	/// до найближчого лісу в межах досяжності майданчика й рубає одну колоду (час — як у лісоруба на одиницю).
	/// Лісу поруч немає — false, дерево береться зі складу.
	/// </summary>
	private bool TryChopForSite(Building site)
	{
		var chop = site.Def.Levels[0].Productions.FirstOrDefault(p => p.FromForest);
		if (chop is null || Colony.Map.FindNearestForest(site.Tile, Colony.Balance.ForestRadius) is not { } tile)
			return false;

		float seconds = chop.WorkSeconds / Math.Max(1, chop.Amount);
		GoToTree(tile, () =>
		{
			Pose("chop");
			Wait(seconds, () =>
			{
				// Поки рубав, дерево міг дорубати інший — тоді наступний Think шукатиме знову.
				if (Colony.Map.TakeWood(tile, 1) > 0)
					SetCarry(ResourceType.Wood, 1);
			});
		});
		return true;
	}
}
