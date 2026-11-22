using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Audio;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Net;

namespace KingdomOfCossacks.Economy;

/// <summary>Жителі й господарство: працівники, житло, будівельники, настрій, їжа, страйки, наука, торгівля.</summary>
public partial class Colony
{
	public bool AddWorker(Building building)
	{
		if (building.Faction != Team)
		{
			_hud?.ShowMessage(Text.Tr("Це не наша будівля"));
			return false;
		}
		if (Lockstep.ShouldSend(Team))
		{
			Lockstep.Send(new WorkerCommand(Team, building.Tile, Add: true));
			return true;
		}

		if (building.Assigned.Count >= building.MaxAssigned)
		{
			_hud?.ShowMessage(Text.Tr("Усі місця зайняті"));
			return false;
		}

		var townie = NearestFree(building.GlobalPosition);
		if (townie is null)
		{
			_hud?.ShowMessage(Text.Tr("Немає вільних жителів"));
			return false;
		}

		Assign(building, townie);
		return true;
	}

	/// <summary>Скільки секунд знятий з будівництва житель чекає на рішення гравця, перш ніж майданчик забере його знову.</summary>
	private const float BuilderHoldSeconds = 30f;

	public void RemoveWorker(Building building)
	{
		if (building.Assigned.Count == 0)
			return;
		if (Lockstep.ShouldSend(Team))
		{
			Lockstep.Send(new WorkerCommand(Team, building.Tile, Add: false));
			return;
		}
		var townie = building.Assigned[^1];
		// Знятого з будівництва, коли інших вільних рук немає, майданчик забрав би назад тієї ж миті — хай почекає гравця.
		bool othersFree = _townies.Any(t => t.IsFree);
		Unassign(townie);
		if (building.State == BuildingState.Construction && !othersFree)
			townie.HoldFromBuilding(BuilderHoldSeconds);
	}

	/// <summary>
	/// Куди господині йти по їжу: найближчий до хати склад, де є страва, яку вона понесе (див. <see cref="PickMeal"/>).
	/// Їжі немає ніде — до найближчого складу (там вона й дізнається, що їсти нічого).
	/// </summary>
	public Store? MealStorage(Building home, ResourceType? lastMeal = null)
	{
		var position = home.GlobalPosition;
		// Лише страви, що лежать на якомусь складі. Stock.Get рахує й товар, що чекає місця (pending), — за ним
		// господиня йшла б на найближчий склад без цієї страви й верталась би голодна, хоч м'ясо лежить в іншій коморі.
		var meal = PickMeal(home.LevelDef.Meals, lastMeal, food => Stock.NearestWith(position, food) is not null);
		return (meal is null ? null : Stock.NearestWith(position, meal.FoodType)) ?? Stock.Nearest(position);
	}

	/// <summary>
	/// Яку страву нести: найсмачнішу з наявних. З правилом різноманітності (<see cref="HappinessDef.MonotonousMeal"/>,
	/// у балансі вимкнене) — не ту, що їли минулого разу (lastMeal); іншої немає — ту саму, і трапеза засмучує.
	/// Без правила lastMeal = null — як у референсі.
	/// </summary>
	public static MealDef? PickMeal(IEnumerable<MealDef> meals, ResourceType? lastMeal, System.Func<ResourceType, bool> available)
	{
		var present = meals.Where(m => available(m.FoodType)).ToList();
		return present.FirstOrDefault(m => m.FoodType != lastMeal) ?? present.FirstOrDefault();
	}

	/// <summary>За останню добу якась хата їла одне й те саме (у місті одна страва) — для порадниці й книги.</summary>
	public bool HasMonotonousMeals => Mood.LastDay(DayFraction).GetValueOrDefault(MoodSource.Monotony) < 0;

	/// <summary>
	/// За останню добу господині приходили на склад, а їжі не було: харчових будівель замало (одна на 4 хати
	/// не встигає) — для порадниці.
	/// </summary>
	public bool IsHungry => Mood.LastDay(DayFraction).GetValueOrDefault(MoodSource.Hunger) < 0;

	public Building? NearestWell(Vector3 position, float maxDistance = float.MaxValue) =>
		Own
			.Where(b => b.IsOperational && b.Def.IsWell && b.GlobalPosition.DistanceTo(position) <= maxDistance)
			.MinBy(b => b.GlobalPosition.DistanceSquaredTo(position));

	/// <summary>Що змінювало настрій за останню добу — для пояснення гравцеві.</summary>
	public HappinessLog Mood { get; } = new();

	public void ChangeHappiness(float amount, MoodSource source)
	{
		Mood.Add(DayFraction, source, amount);
		Happiness = Mathf.Clamp(Happiness + amount, 0f, 100f);
	}

	/// <summary>Бере з цього складу страву за <see cref="PickMeal"/> серед наявних тут.</summary>
	public MealDef? TakeMeal(IEnumerable<MealDef> meals, Store storage, ResourceType? lastMeal = null)
	{
		var meal = Stock.IsActive(storage) ? PickMeal(meals, lastMeal, food => storage.Get(food) > 0) : null;
		if (meal is not null)
			Stock.Take(storage, meal.FoodType, 1);
		return meal;
	}

	/// <summary>Трапеза вдома: різна їжа радує за таблицею хати, та сама, що й минулого разу, — засмучує.</summary>
	public void EatMeal(MealDef meal, ResourceType? lastMeal)
	{
		if (meal.FoodType == lastMeal && Balance.Happiness.MonotonousMeal is { } penalty)
			ChangeHappiness(penalty, MoodSource.Monotony);
		else
			ChangeHappiness(meal.Happiness, MoodSource.Meals);
	}

	/// <summary>
	/// Як у референсі: беручись за нову роботу, житель страйкує, якщо щастя ≤ випадкового
	/// числа від 0 до порогу. Тож при щасті від 50 страйків немає, нижче — дедалі частіше.
	/// </summary>
	public bool TryStrike(out float seconds, bool feeds = false)
	{
		var rules = Balance.Happiness;
		seconds = (100f - Happiness) * rules.StrikeSecondsPerPoint;
		// Хто робить їжу, бунтує рідше: інакше з бунту немає виходу — без їжі настрій падає далі.
		float threshold = rules.StrikeThreshold * (feeds ? rules.StrikeFoodFactor : 1f);
		return Happiness <= GD.RandRange(0.0, threshold - 1);
	}

	/// <summary>
	/// Наука на межі: як у референсі, далі в цій місії вона не піде — межа росте з кожним звільненим регіоном.
	/// Тоді школа й не починає нового циклу (Townie.ThinkWorker), щоб не палити золото й мед без жодної користі.
	/// </summary>
	public bool ResearchCapped => ResearchLevel >= ResearchCap;

	/// <summary>Раз за місію каже гравцеві, що науки більше не відкрити.</summary>
	public void WarnResearchCapped()
	{
		if (_researchCapWarned)
			return;
		_researchCapWarned = true;
		_hud?.ShowMessage(Text.Tr("Більше науки в цій місії не відкрити — межу досягнуто"), 5f);
	}

	public void AddResearch(int points)
	{
		// Цикл, початий до межі, не зараховується; нового школа вже не почне.
		if (ResearchCapped)
		{
			WarnResearchCapped();
			return;
		}

		ResearchPoints += points;
		while (ResearchLevel < ResearchCap && ResearchPoints >= PointsForNextLevel)
		{
			ResearchPoints -= PointsForNextLevel;
			ResearchLevel++;
			var unlocked = Balance.Buildings
				.SelectMany(b => b.Levels)
				.Where(l => l.Research == ResearchLevel)
				.Select(l => l.Name);
			_hud?.ShowMessage(Text.Tr("Наука: рівень {0}. Відкрито: {1}", ResearchLevel, string.Join(", ", unlocked)), 6f);
		}
	}

	public void Buy(ResourceType resource)
	{
		if (!CanTrade)
			_hud?.ShowMessage(Text.Tr("Купця немає, і ринку теж"));
		else if (Lockstep.ShouldSend(Team))
			Lockstep.Send(new TradeCommand(Team, resource, Buy: true));
		else if (!Merchant.TryBuy(Stock, resource, out string reason))
			_hud?.ShowMessage(reason);
		else if (Team == Teams.Local)
			AudioManager.Play(Sound.Coin);
	}

	public void Sell(ResourceType resource)
	{
		if (!CanTrade)
			_hud?.ShowMessage(Text.Tr("Купця немає, і ринку теж"));
		else if (Lockstep.ShouldSend(Team))
			Lockstep.Send(new TradeCommand(Team, resource, Buy: false));
		else if (!Merchant.TrySell(Stock, resource, out string reason))
			_hud?.ShowMessage(reason);
		else if (Team == Teams.Local)
			AudioManager.Play(Sound.Coin);
	}

	/// <summary>Що робить будівля з вибором (кузня, табір): у мережевій грі — наказом.</summary>
	public void SetChoice(Building building, int index)
	{
		if (building.Faction != Team)
			return;
		if (Lockstep.ShouldSend(Team))
			Lockstep.Send(new ChoiceCommand(Team, building.Tile, index));
		else
			building.SetChoice(index);
	}

	/// <summary>
	/// Як у референсі: нова (або покращена) хата спершу забирає безхатніх, а вільні місця
	/// одразу заповнюються новими жителями. Інакше населення не росте.
	/// </summary>
	private void House(Building house)
	{
		var level = house.LevelDef;
		int freeSlots = level.Housing - house.Residents.Count;
		foreach (var homeless in _townies.Where(t => t.Home is null).Take(freeSlots).ToList())
		{
			homeless.Home = house;
			house.Residents.Add(homeless);
		}

		while (house.Residents.Count < level.Housing)
			house.Residents.Add(SpawnTownie(house.GlobalPosition, house));

		while (house.Townettes.Count < level.Townettes)
		{
			var townette = new Townette { Home = house };
			townette.Setup(this);
			townette.Position = house.GlobalPosition;
			AddChild(townette);
			house.Townettes.Add(townette);
			_townettes.Add(townette);
		}
	}

	private void DailyHappiness()
	{
		// Погоду на добу вже кинув світ (одна на всю карту).
		var rules = Balance.Happiness;
		ChangeHappiness(Weather switch
		{
			Weather.Rain => rules.Rain,
			Weather.Storm => rules.Storm,
			_ => rules.Sunny,
		}, MoodSource.Weather);
		ChangeHappiness(HomelessPerDay * _townies.Count(t => t.Home is null), MoodSource.Homeless);
	}

	/// <summary>Скільки щодня забирає настрою кожен безхатній: у дні пільги місії (Січ) — нічого.</summary>
	public float HomelessPerDay => World.IsGentleDay ? 0f : Balance.Happiness.HomelessPerDay;

	private Townie SpawnTownie(Vector3 near, Building? home)
	{
		var townie = new Townie { Home = home };
		townie.Setup(this);
		townie.Position = near + new Vector3((float)GD.RandRange(-1.0, 1.0), 0, (float)GD.RandRange(-1.0, 1.0));
		AddChild(townie);
		_townies.Add(townie);
		return townie;
	}

	private void AssignBuilders()
	{
		// Як у референсі: на кожен майданчик автоматично йде хоча б один будівельник.
		foreach (var site in Own.Where(b => b.State == BuildingState.Construction && b.Assigned.Count == 0).ToList())
		{
			// Знятого з будівництва гравцем (BuildHoldLeft) майданчик пів хвилини не чіпає.
			if (_townies.Where(t => t.IsFreeForBuilding).MinBy(t => t.GlobalPosition.DistanceSquaredTo(site.GlobalPosition)) is { } builder)
				Assign(site, builder);
		}
	}

	private Townie? NearestFree(Vector3 position) =>
		_townies.Where(t => t.IsFree).MinBy(t => t.GlobalPosition.DistanceSquaredTo(position));

	private static void Assign(Building building, Townie townie)
	{
		townie.AssignJob(building);
		building.Assigned.Add(townie);
	}

	private static void Unassign(Townie townie)
	{
		if (townie.Job is { } job)
		{
			job.Assigned.Remove(townie);
			job.Release(townie);
		}
		townie.AssignJob(null);
	}
}
