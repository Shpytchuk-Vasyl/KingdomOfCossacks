using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Працівник: бере рецепт, носить сировину й воду, рубає, ловить, жне, виробляє й відносить товар на склад.
/// </summary>
public partial class Townie
{
	private void ThinkWorker(Building workplace)
	{
		if (_carry is { } goods && !_hasInputs && _inputs.Count == 0)
		{
			DeliverGoods(goods);
			return;
		}

		// Рецепт обирається на початку циклу: гравець міг перемкнути кузню між циклами.
		if (!_hasInputs && !_hasWater)
		{
			var next = workplace.ProductionFor(this);
			if (next != _production)
				ReturnInputs();
			_production = next;
		}
		if (_production is not { } production)
		{
			Wait(1f, null);
			return;
		}

		// Табір і корчма працюють, лише поки в гарнізоні є місце (як у референсі).
		// Характерник — не більше одного на Курінь (max_per_home): поки свій живий, нового не вчать.
		if (production.IsUnit && !_hasInputs && (!Colony.HasGarrisonRoom(workplace) || !Colony.HasRoomFor(workplace, production)))
		{
			Holdup = new Holdup(BuildingWarning.GarrisonFull);
			Wait(2f, null);
			return;
		}

		// Наука на межі: очки нікуди не підуть, тож школа не бере ні золота, ні меду, а вже взяте вертає на склад.
		if (production.IsResearch && Colony.ResearchCapped)
		{
			ReturnInputs();
			Colony.WarnResearchCapped();
			Wait(2f, null);
			return;
		}

		if (production.InputCosts.Count > 0 && !_hasInputs)
		{
			FetchInputs(production);
			return;
		}

		if (production.NeedsWater && !_hasWater)
		{
			FetchWater();
			return;
		}

		// Бунт — не щоразу: після бунту працює strike_rest_seconds без нового, а харчовики бунтують рідше.
		bool feeds = !production.IsResearch && !production.IsUnit && Colony.Balance.Foods.Contains(production.OutputType);
		if (_strikeRestLeft <= 0f && Colony.TryStrike(out float strikeSeconds, feeds))
		{
			SetStriking(true);
			_strikeRestLeft = strikeSeconds + Colony.Balance.Happiness.StrikeRestSeconds;
			Wait(strikeSeconds, () => SetStriking(false));
			return;
		}

		if (production.FromForest)
		{
			ChopWood(workplace, production);
			return;
		}

		if (production.FromWild)
		{
			CatchWild(workplace, production);
			return;
		}

		// Робочих місць надворі немає, а всередину заходять (корчма, школа) — працює всередині.
		if (workplace.WorkSpotCount == 0 && workplace.IsEnterable)
		{
			if (InsideOf != workplace)
				GoInto(workplace, null);
			else
				Wait(production.WorkSeconds, () => Produce(production, production.Amount));
			return;
		}

		// Працює на своєму місці біля будівлі (пекар біля печі, рибалка на помості), обличчям до роботи.
		var spot = workplace.WorkSpot(this);
		if (!IsAt(spot.Position))
			GoToSpot(workplace, spot, null);
		else
		{
			Face(spot.Yaw);
			if (production.FromField)
				HarvestField(workplace, production, spot.Clip);
			else
			{
				Pose(spot.Clip);
				Wait(production.WorkSeconds, () => Produce(production, production.Amount));
			}
		}
	}

	private void DeliverGoods(ResourceType goods)
	{
		// Найближчий склад, де є місце; ніде немає — до найближчого, чекати там (і вже дорогою над будівлею видно чому).
		var stock = Colony.Stock;
		var storage = stock.NearestWithSpace(GlobalPosition, goods);
		if (storage is null)
		{
			Holdup = new Holdup(BuildingWarning.StorageFull);
			storage = stock.Nearest(GlobalPosition);
		}
		if (storage is null)
		{
			Wait(1f, null);
			return;
		}

		GoToStore(storage, () =>
		{
			_carryAmount -= stock.Put(storage, goods, _carryAmount);
			if (_carryAmount <= 0)
			{
				SetCarry(null, 0);
				Holdup = default;
				return;
			}
			// Тут місце скінчилось, а на іншому складі є — решту понесе туди.
			if (!stock.IsFull(goods))
				return;
			// Склади повні — чекаємо, поки звільниться місце, і показуємо це над будівлею.
			Holdup = new Holdup(BuildingWarning.StorageFull);
			Wait(2f, null);
		});
	}

	/// <summary>Чого з рецепта ще бракує в руках — у порядку рецепта, у якому житель і бере зі складу.</summary>
	private OrderedDictionary<ResourceType, int> InputsLeft(ProductionDef production) =>
		new(production.InputCosts
			.Where(kv => kv.Value > _inputs.GetValueOrDefault(kv.Key))
			.Select(kv => KeyValuePair.Create(kv.Key, kv.Value - _inputs.GetValueOrDefault(kv.Key))));

	/// <summary>
	/// Сировина: найближчий склад, де є все потрібне, а якщо такого немає — де є хоч щось (решту — з наступного).
	/// Береться, лише коли в місті вистачає на весь рецепт; інакше взяте повертається на склад, щоб не застрягло в руках.
	/// </summary>
	private void FetchInputs(ProductionDef production)
	{
		var stock = Colony.Stock;
		var left = InputsLeft(production);
		if (!stock.CanAfford(left))
		{
			ReturnInputs();
			Holdup = new Holdup(BuildingWarning.Missing, stock.Missing(production.InputCosts), stock.FirstMissing(production.InputCosts));
			Wait(2f, null);
			return;
		}

		var storage = stock.NearestFor(GlobalPosition, left);
		if (storage is null)
		{
			Wait(1f, null);
			return;
		}

		GoToStore(storage, () =>
		{
			var still = InputsLeft(production);
			if (!stock.CanAfford(still))
				return; // поки йшов, хтось забрав — наступний Think поверне взяте й покаже, чого бракує
			foreach (var (resource, amount) in still)
			{
				int taken = stock.Take(storage, resource, amount);
				if (taken > 0)
					_inputs[resource] = _inputs.GetValueOrDefault(resource) + taken;
			}
			if (_inputs.Count > 0)
				SetCarry(_inputs.Keys.First(), 0);
			if (InputsLeft(production).Count > 0)
				return; // решта — на іншому складі
			_hasInputs = true;
		});
	}

	/// <summary>Взята сировина повертається на найближчий склад (рецепт змінився або в місті бракує решти).</summary>
	private void ReturnInputs()
	{
		if (_inputs.Count == 0)
			return;
		foreach (var (resource, amount) in _inputs)
			Colony.Stock.Return(GlobalPosition, resource, amount);
		_inputs.Clear();
		_hasInputs = false;
		SetCarry(null, 0);
	}

	private void FetchWater()
	{
		var well = Colony.NearestWell(GlobalPosition);
		if (well is null)
		{
			Holdup = new Holdup(BuildingWarning.NoWell);
			Wait(2f, null);
			return;
		}

		var spot = well.VisitSpot(this);
		GoToSpot(well, spot, () =>
		{
			Pose(spot.Clip);
			Wait(well.LevelDef.PumpSeconds, () => _hasWater = true);
		});
	}

	private void ChopWood(Building workplace, ProductionDef production)
	{
		var forest = Colony.Map.FindNearestForest(workplace.Tile, Colony.Balance.ForestRadius);
		if (forest is not { } tile)
		{
			Holdup = new Holdup(BuildingWarning.ForestCut);
			Wait(2f, null);
			return;
		}

		GoToTree(tile, () =>
		{
			Pose("chop");
			Wait(production.WorkSeconds, () =>
			{
				int wood = Colony.Map.TakeWood(tile, production.Amount);
				if (wood > 0)
					Produce(production, wood);
			});
		});
	}

	/// <summary>Конюх іде в поле за кілька клітинок від стайні й ловить дикого коня — вдається з шансом chance.</summary>
	private void CatchWild(Building workplace, ProductionDef production)
	{
		// Стайні повні — ловити нікуди.
		if (Colony.Stock.IsFull(production.OutputType))
		{
			Holdup = new Holdup(BuildingWarning.StorageFull);
			Wait(2f, null);
			return;
		}

		const int Near = 4, Far = 9;
		float angle = (float)GD.RandRange(0, Mathf.Tau);
		float distance = (float)GD.RandRange(Near, Far) * Colony.Map.TileSize;
		var destination = Colony.Map.Ground(workplace.GlobalPosition + new Vector3(DetMath.Cos(angle), 0, DetMath.Sin(angle)) * distance);
		var tile = Colony.Map.WorldToTile(destination);
		if (!Colony.Map.IsWalkable(tile) || Colony.Map.IsOccupied(tile))
		{
			Wait(0.5f, null);
			return;
		}

		GoTo(destination, () =>
		{
			Pose("lift_heavy");
			Wait(production.WorkSeconds, () =>
			{
				// Шанс — за день на конюха, на один вихід — його частка дня.
				if (GD.Randf() < production.ChancePerTrip(Colony.Balance.DaySeconds))
					Produce(production, production.Amount);
			});
		});
	}

	private void HarvestField(Building workplace, ProductionDef production, string clip)
	{
		if (workplace.FieldGrain <= 0)
		{
			Holdup = new Holdup(BuildingWarning.FieldRegrowing);
			Wait(2f, null);
			return;
		}

		Pose(clip);
		Wait(production.WorkSeconds, () =>
		{
			int grain = workplace.TakeFieldGrain(production.Amount);
			if (grain > 0)
				Produce(production, grain);
		});
	}

	private void Produce(ProductionDef production, int amount)
	{
		_hasInputs = false;
		_hasWater = false;
		_inputs.Clear();
		if (production.IsResearch)
		{
			// Наука нікуди не несеться: очко зараховується одразу в школі.
			SetCarry(null, 0);
			Colony.AddResearch(amount);
		}
		else if (production.IsUnit)
		{
			// Воїн з'являється біля будівлі й лишається в її гарнізоні.
			SetCarry(null, 0);
			if (Job is { } home)
				Colony.SpawnMilitary(home, production.Unit!);
		}
		else
			SetCarry(production.OutputType, amount);
	}
}
