using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Штучний гравець: що й де будувати, що купувати й продавати, що покращувати.
/// Черга — <see cref="BuildOrder"/>, далі — кола росту (<see cref="GrowthOrder"/>). Що не дозволяють наука чи ліміти,
/// чекає наступного кола; чого вже досить (<see cref="SoftCap"/>) — викидається. Братська школа — віха: щойно стоять
/// табір і кузня, а жителів шестеро, суперник відкладає на неї ресурси й ставить її поза чергою
/// (<see cref="SchoolDue"/>).
/// </summary>
public partial class AiPlayer
{
	private const string School = "school";
	private const string StorageShed = "storage_shed";
	private const string Market = "market";

	/// <summary>
	/// Початок: житло, сировина, їжа, табір, хліб, комора й кузня (інструменти — на школу), а далі ринок: без нього
	/// суперник торгує лише тоді, як приїде купець, і місяцями чекає заліза й медовухи на науку.
	/// </summary>
	private static readonly string[] BuildOrder =
	{
		"settlement", "lumberman", "fishing_hut", "settlement", "quarry", "well", "farm", "settlement",
		"barracks", "fishing_hut", "settlement", "windmill", "bakery", StorageShed, "forge", "farm", "settlement",
		"tavern", Market, "lumberman", "settlement", "barracks", "settlement", "fishing_hut", "settlement",
	};

	/// <summary>
	/// Одне коло росту: на дві-три хати — їжа, табір, сировина й те, що відкрила наука (селітрярня, кінний завод,
	/// порохівня, ливарня, верф). Що ще недоступне — чекає наступного кола; у звичайній грі місто росте разом з рівнем Ратуші.
	/// </summary>
	private static readonly string[] GrowthOrder =
	{
		"settlement", "fishing_hut", "saltpeter_works", "settlement", "farm", "stud_farm", "barracks", "powder_mill",
		"settlement", "windmill", "bakery", "foundry", "lumberman", "shipyard", "settlement", "fishing_hut",
		"quarry", "well", "quarry", "forge", StorageShed, Market,
	};

	/// <summary>Скільки думок (по ThinkSeconds) чекати на матеріали для чергової будівлі, перш ніж узятися за іншу.</summary>
	private const int WaitThoughts = 20;
	/// <summary>Скільки разів пробувати поставити, якщо немає місця, перш ніж відкласти.</summary>
	private const int PlaceTries = 5;
	/// <summary>Більше в черзі не накопичуємо: коло росту додається, лише поки черга коротка.</summary>
	private const int MaxPending = 40;

	private readonly Queue<string> _pending = new(BuildOrder);
	/// <summary>Скільки разів поспіль не вдалося поставити чергову будівлю (нема місця).</summary>
	private int _stuck;
	private int _waiting;
	/// <summary>Скільки разів чергу прокручено без жодної нової будівлі: обійшли всю — додаємо коло росту.</summary>
	private int _rotations;

	private int Townies => _colony.Townies.Count;

	/// <summary>
	/// Скільки таких будівель досить: з необмеженим будівництвом суперник інакше ставив би десятки ливарень і корчем.
	/// Житло, їжа й сировина — без меж (їх стримують ліміти Ратуші й місце).
	/// </summary>
	private int SoftCap(string id) => id switch
	{
		"saltpeter_works" => 1 + Townies / 16,
		"powder_mill" => 1 + Townies / 24,
		"foundry" => 1 + Townies / 24,
		"stud_farm" => 1 + Townies / 16,
		// Верф — коли є рибальня (берег під боком), а суперник за річкою — завжди й більше: інакше до нього не дістатись.
		"shipyard" => RivalsOverseas ? 1 + Townies / 20 : HasActive(BuildingIds.FishingHut) ? 1 : 0,
		"tavern" => 1,
		Market => 1,
		"barracks" => 2 + Townies / 8,
		"well" => 1 + Townies / 12,
		StorageShed => 1 + Townies / 10,
		"forge" => 1 + Townies / 16,
		// Вітряк їсть камінь — на дві ферми один, інакше каменю не лишається ні на що.
		"windmill" => 1 + CountOwn(BuildingIds.Farm) / 2,
		_ => int.MaxValue,
	};

	/// <summary>
	/// Школи ще немає, а табір і кузня вже стоять і жителів шестеро — час збирати на школу (без неї ні науки, ні кращої
	/// Ратуші). Кузня — бо школі треба 5 інструментів: без кузні запас на школу не пускав би й саму кузню.
	/// </summary>
	private bool SchoolDue => CountOwn(School) == 0 && HasActive("barracks") && CountOwn("forge") > 0 && Townies >= 6;

	private void BuildNext()
	{
		IReadOnlyDictionary<ResourceType, int>? reserve = null;
		if (SchoolDue)
		{
			var school = _colony.Balance.Get(School);
			var cost = school.Levels[0].Costs;
			// Склад має вміщати ціну школи із запасом: каменю їй треба стільки, скільки ледь вміщає Ратуша з однією
			// коморою, і він упирається в стелю складу — тож спершу ще комора.
			if (cost.Any(kv => _colony.Stock.Cap(kv.Key) < kv.Value + 2) && CountOwn(StorageShed) < 4)
			{
				var shed = _colony.Balance.Get(StorageShed);
				if (_colony.IsAvailable(shed, out _) && CityKeeper.CanAffordWithSites(_colony, shed.Levels[0].Costs))
					PlaceNearHall(shed);
				return;
			}
			if (_colony.IsAvailable(school, out _))
			{
				if (CityKeeper.CanAffordWithSites(_colony, cost) && PlaceNearHall(school))
					return;
				reserve = cost;
			}
		}

		if (NextPending() is not { } next)
			return;
		var def = _colony.Balance.Get(next);
		if (!CityKeeper.CanAffordWithSites(_colony, Plus(def.Levels[0].Costs, reserve)))
		{
			// Довго не вистачає — далі в чергу, а поки будуємо інше.
			if (++_waiting >= WaitThoughts)
			{
				_waiting = 0;
				Rotate();
			}
			return;
		}
		_waiting = 0;
		if (PlaceNearHall(def))
		{
			_pending.Dequeue();
			_stuck = 0;
			_rotations = 0;
			return;
		}
		if (++_stuck >= PlaceTries)
		{
			_stuck = 0;
			Rotate();
		}
	}

	/// <summary>
	/// Перша будівля черги, яку можна ставити: чого вже досить — викидає, що ще не відкрила наука чи не дозволяє ліміт —
	/// відкладає в кінець. Уся черга стоїть (чи скінчилась) — додає коло росту.
	/// </summary>
	private string? NextPending()
	{
		if (_pending.Count == 0 || (_rotations >= _pending.Count && _pending.Count < MaxPending))
			AddGrowth();
		for (int i = _pending.Count; i > 0 && _pending.TryPeek(out var id); i--)
		{
			if (CountOwn(id) >= SoftCap(id))
				_pending.Dequeue();
			else if (!_colony.IsAvailable(_colony.Balance.Get(id), out _))
				Rotate();
			else
				return id;
		}
		if (_pending.Count < MaxPending)
			AddGrowth();
		return null;
	}

	private void AddGrowth()
	{
		_rotations = 0;
		foreach (var id in GrowthOrder)
			_pending.Enqueue(id);
	}

	private void Rotate()
	{
		_rotations++;
		_pending.Enqueue(_pending.Dequeue());
	}

	/// <summary>Ставить будівлю якнайближче до Ратуші. false — немає місця поблизу.</summary>
	private bool PlaceNearHall(BuildingDef def)
	{
		var hall = _colony.GuildHall!.Tile;
		var map = _colony.Map;
		// Рибальня — лише на березі, каменоломня — на скелі: їм шукаємо далі. Без лімітів місто більше — і місця треба більше.
		int reach = def.Placement == Placement.Grass ? (_colony.Rules.UnlimitedBuilding ? 14 : 9) : 16;
		for (int radius = 2; radius <= reach; radius++)
		{
			for (int x = hall.X - radius; x <= hall.X + radius; x++)
				for (int y = hall.Y - radius; y <= hall.Y + radius; y++)
				{
					var tile = new Vector2I(x, y);
					if (Mathf.Max(Mathf.Abs(x - hall.X), Mathf.Abs(y - hall.Y)) != radius || !map.InBounds(tile))
						continue;
					if (_colony.Validate(def, tile, out _) && _colony.TryPlace(def, tile))
						return true;
				}
		}
		return false;
	}

	private static IReadOnlyDictionary<ResourceType, int> Plus(IReadOnlyDictionary<ResourceType, int> cost, IReadOnlyDictionary<ResourceType, int>? reserve)
	{
		if (reserve is null)
			return cost;
		var sum = new Dictionary<ResourceType, int>(reserve);
		foreach (var (resource, amount) in cost)
			sum[resource] = sum.GetValueOrDefault(resource) + amount;
		return sum;
	}

	/// <summary>
	/// Скільки кожного товару треба на чергову будівлю, на школу, коли вона на черзі, і на кращу Ратушу — це
	/// докуповуємо й не продаємо (інакше суперник продає все понад <see cref="Keep"/>, а школі каменю треба більше, — і
	/// школи не буде ніколи).
	/// </summary>
	private OrderedDictionary<ResourceType, int> Needed()
	{
		// Порядок — у якому докуповує (Trade): перший товар, якого бракує, забирає золото першим.
		var needed = new OrderedDictionary<ResourceType, int>();
		void Add(OrderedDictionary<ResourceType, int> cost)
		{
			foreach (var (resource, amount) in cost)
				needed[resource] = Mathf.Max(needed.GetValueOrDefault(resource), amount);
		}
		if (_pending.TryPeek(out var next))
			Add(_colony.Balance.Get(next).Levels[0].Costs);
		if (SchoolDue)
			Add(_colony.Balance.Get(School).Levels[0].Costs);
		// Ратуша — лише коли вже вистачає науки: раніше золото потрібніше на воїнів і науку.
		if (_colony.GuildHall is { NextLevel: { } hallNext } hall && _colony.CanUpgrade(hall, out _))
			Add(hallNext.Costs);
		return needed;
	}

	private void Trade()
	{
		if (!_colony.CanTrade)
			return;
		var stock = _colony.Stock;
		var merchant = _colony.Merchant;
		// Лише те, що купець справді має й бере: марна спроба — це повідомлення гравцеві (бот мережевої перевірки грає
		// своїм містом) і наказ мережею щодві секунди.
		var goods = merchant.Goods.Where(r => merchant.Supply(r) > 0 && !stock.IsFull(r)).ToList();
		var wanted = merchant.Goods.Where(r => merchant.Demand(r) > 0).ToList();
		// Докуповує на чергову будівлю, школу й кращу Ратушу (сталь для Магістрату — від купця чи з каменоломні 2-го рівня).
		var needed = Needed();
		foreach (var (resource, amount) in needed)
		{
			if (stock.Get(resource) < amount && goods.Contains(resource))
				_colony.Buy(resource);
		}
		if (stock.Get(ResourceType.Weapons) < 2 && HasActive("barracks") && goods.Contains(ResourceType.Weapons))
			_colony.Buy(ResourceType.Weapons);
		// Золота вдосталь (скарбниця, продаж) — на військо: сталь кузні, хліб і зброя таборам, коні, порох і селітра.
		// Запас на науку лишається (очко — 5 золота).
		if (stock.Get(ResourceType.Gold) >= ArmyBudgetFloor)
		{
			foreach (var (resource, upTo) in ArmyShopping())
			{
				if (stock.Get(resource) < upTo && goods.Contains(resource))
					_colony.Buy(resource);
			}
		}
		// Наука: школа вчить за золото й медовуху, а медовуха — лише від купця. Запас — на кілька очок.
		if (stock.Get(ResourceType.Mead) < 4 && HasActive(School) && goods.Contains(ResourceType.Mead))
			_colony.Buy(ResourceType.Mead);
		foreach (var resource in wanted.Where(r => r != ResourceType.Gold && r != ResourceType.Mead
			&& stock.Get(r) > Mathf.Max(Keep, needed.GetValueOrDefault(r)) && !IsMilitaryInput(r)).ToList())
			_colony.Sell(resource);
	}

	/// <summary>Понад стільки золота суперник купує на військо (<see cref="ArmyShopping"/>).</summary>
	private const int ArmyBudgetFloor = 40;

	/// <summary>Що й до скількох докуповувати на військо, коли золота вдосталь.</summary>
	private IEnumerable<(ResourceType Resource, int UpTo)> ArmyShopping()
	{
		yield return (ResourceType.Steel, 8);
		yield return (ResourceType.Bread, 6);
		yield return (ResourceType.Weapons, 4);
		if (HasActive("barracks"))
			yield return (ResourceType.Horse, 2);
		if (HasActive("barracks") || HasActive("shipyard"))
			yield return (ResourceType.Gunpowder, 4);
		if (HasActive("powder_mill"))
			yield return (ResourceType.Saltpeter, 4);
	}

	/// <summary>Порох, гармати, коні, селітра — на військо: не продаємо, хоч би скільки було.</summary>
	private static bool IsMilitaryInput(ResourceType resource) =>
		resource is ResourceType.Gunpowder or ResourceType.Cannon or ResourceType.Horse or ResourceType.Saltpeter;

	/// <summary>Ратуша — першою: вона піднімає ліміти будівель. Можна її покращити, та бракує — інше не покращуємо, збираємо.</summary>
	private void TryUpgrade()
	{
		if (_colony.GuildHall is { } hall && _colony.CanUpgrade(hall, out _))
		{
			if (CityKeeper.CanAffordWithSites(_colony, hall.NextLevel!.Costs))
				_colony.Upgrade(hall);
			return;
		}
		var candidate = Own.FirstOrDefault(b => _colony.CanUpgrade(b, out _) && CityKeeper.CanAffordWithSites(_colony, b.NextLevel!.Costs));
		if (candidate is not null)
			_colony.Upgrade(candidate);
	}
}
