using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Жінка-господиня. Як у референсі, нею не керують: вона по черзі носить воду з криниці
/// і їжу зі складу для своєї хати. Кожна трапеза змінює щастя міста, порожній склад засмучує. Правило «різної
/// їжі» (happiness.monotonous_meal) вимкнене: мінімум — кількість, дві харчові будівлі на 4 хати.
/// </summary>
public partial class Townette : Walker
{
	private enum Errand
	{
		Water,
		Food,
		Rest,
	}

	public Building Home { get; set; } = null!;
	/// <summary>Що їли вдома минулого разу: наступного разу господиня понесе іншу страву, якщо вона є.</summary>
	public ResourceType? LastMeal { get; set; }

	private Errand _next = Errand.Water;
	// Страва, яку господиня вже взяла зі складу й несе додому.
	private MealDef? _meal;
	private Visual.CarryProp _carryProp = null!;
	// Модель з файлу; null — збирається кодом.
	private Visual.Actor? _actor;

	public override void _Ready()
	{
		_actor = Visual.ModelLibrary.Character("townette");
		if (_actor is not null)
			AddChild(_actor);
		else
		{
			AddChild(new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.3f, Height = 1f },
				Position = Vector3.Up * 0.5f,
				MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.25f, 0.3f) },
			});
			// Вишита сорочка над спідницею і голова в хустці.
			Visual.LowPoly.Cylinder(this, 0.14f, 0.16f, 0.3f, Vector3.Up * 1.05f, Visual.LowPoly.Whitewash);
			Visual.LowPoly.Head(this, 1.32f, "scarf");
		}

		_carryProp = AddCarry(_actor is not null);
	}

	protected override void Think()
	{
		switch (_next)
		{
			case Errand.Water:
				_next = Errand.Food;
				FetchWater();
				break;
			case Errand.Food:
				_next = Errand.Rest;
				FetchFood();
				break;
			case Errand.Rest:
				_next = Errand.Water;
				Wait(Colony.Balance.MealIntervalSeconds, null);
				break;
		}
	}

	private void FetchWater()
	{
		var well = Colony.NearestWell(Home.GlobalPosition, Colony.Balance.WellReach * Colony.Map.TileSize);
		if (well is null)
		{
			Colony.ChangeHappiness(Colony.Balance.Happiness.NoWell, MoodSource.NoWell);
			return;
		}

		var spot = well.VisitSpot(this);
		GoToSpot(well, spot, () =>
		{
			Pose(spot.Clip);
			Wait(well.LevelDef.PumpSeconds, () =>
			{
				Pose("idle");
				Carry("water");
				GoInto(Home, () =>
				{
					Carry(null);
					Colony.ChangeHappiness(well.LevelDef.Drink, MoodSource.Drink);
				});
			});
		});
	}

	/// <summary>
	/// Їжа для хати: найближчий склад зі стравою, дорогою назад — трапеза; на складі порожньо — голод (−3).
	/// </summary>
	/// <param name="retry">
	/// Чи можна ще раз піти на інший склад: поки господиня йшла, страву забрали, а на іншому складі їжа є —
	/// це не голод, і −3 за нього не ставимо.
	/// </param>
	private void FetchFood(bool retry = true)
	{
		// Без правила різноманітності — як у референсі: перша наявна страва за вподобаннями хати.
		var last = Colony.Balance.Happiness.MonotonousMeal is null ? null : LastMeal;
		var storage = Colony.MealStorage(Home, last);
		if (storage is null)
			return;

		GoToStore(storage, () =>
		{
			var meal = Colony.TakeMeal(Home.LevelDef.Meals, storage, last);
			if (meal is null)
			{
				if (retry && Colony.MealStorage(Home, last) is { } other && other != storage
					&& Home.LevelDef.Meals.Any(m => other.Get(m.FoodType) > 0))
				{
					FetchFood(retry: false);
					return;
				}
				Colony.ChangeHappiness(Colony.Balance.Happiness.NoFood, MoodSource.Hunger);
				GoInto(Home, null);
				return;
			}

			_meal = meal;
			Carry(UI.Icons.IdOf(meal.FoodType));
			GoInto(Home, () =>
			{
				_meal = null;
				Carry(null);
				Colony.EatMeal(meal, LastMeal);
				LastMeal = meal.FoodType;
			});
		});
	}

	/// <summary>Страва в руках повертається на склад (для збереження: справа в дорозі не зберігається).</summary>
	public void CollectHoldings(System.Action<ResourceType, int> toStock)
	{
		if (_meal is not null)
			toStock(_meal.FoodType, 1);
	}

	/// <summary>Кліп, поки стоїть (біля криниці — тягне відро).</summary>
	private void Pose(string clip)
	{
		if (_actor is not null)
			_actor.Still = clip;
	}

	/// <summary>Що несе: id значка чи вантажу (water, bread…); null — руки порожні.</summary>
	private void Carry(string? id)
	{
		_carryProp.Carry(id);
		if (_actor is not null)
			_actor.Moving = id is null ? "walk" : "carry";
	}
}
