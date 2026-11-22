using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace KingdomOfCossacks.Economy;

public enum Placement
{
	Grass,
	Rock,
	Shore,
	NearForest,
}

/// <summary>Звідки працівник бере продукт.</summary>
public enum ProductionSource
{
	/// <summary>Працює просто в будівлі.</summary>
	Site,
	/// <summary>Іде рубати найближчий ліс.</summary>
	Forest,
	/// <summary>Збирає з поля ферми, яке після спустошення відростає.</summary>
	Field,
	/// <summary>Іде в поле ловити диких (стайня): вдається з шансом chance.</summary>
	Wild,
}

/// <summary>Як працівники будівлі з кількома рецептами діляться між ними.</summary>
public enum ProductionMode
{
	/// <summary>Працівники діляться між рецептами (ферма: зерно й м'ясо).</summary>
	Split,
	/// <summary>Гравець обирає один рецепт для всіх (кузня: інструменти або зброя).</summary>
	Choice,
}

public sealed class ProductionDef
{
	public const string ResearchOutput = "research";

	public OrderedDictionary<string, int> Inputs { get; init; } = new();
	public bool NeedsWater { get; init; }
	/// <summary>Ресурс або "research" — тоді результат іде в науку, а не на склад.</summary>
	public string Output { get; init; } = "";
	/// <summary>Якщо задано — будівля навчає воїна цього типу (id з military.units), а не робить ресурс.</summary>
	public string? Unit { get; init; }
	/// <summary>Скільки таких воїнів може бути приписано до однієї будівлі (характерник — один на Курінь); 0 — без межі.</summary>
	public int MaxPerHome { get; init; }
	public int Amount { get; init; }
	public float WorkSeconds { get; init; }
	public ProductionSource Source { get; init; } = ProductionSource.Site;
	/// <summary>Шанс, що вихід у поле щось дасть; 1 — завжди. Для ловлі коней натомість задають <see cref="ChancePerDay"/>.</summary>
	public float Chance { get; init; } = 1f;
	/// <summary>
	/// Шанс за ігровий день на одного працівника (конюх ловить коня з шансом 10 % на день). Задано — шанс одного
	/// виходу рахується як частка дня, яку той триває (work_seconds / день), і <see cref="Chance"/> не діє.
	/// </summary>
	public float ChancePerDay { get; init; }

	/// <summary>Шанс одного виходу тривалістю workSeconds, якщо день триває daySeconds.</summary>
	public float ChancePerTrip(float daySeconds) =>
		ChancePerDay > 0f ? Math.Min(1f, ChancePerDay * WorkSeconds / Math.Max(daySeconds, 1f)) : Chance;

	[JsonIgnore] public ResourceType OutputType { get; private set; }
	[JsonIgnore] public OrderedDictionary<ResourceType, int> InputCosts { get; private set; } = new();
	[JsonIgnore] public bool IsResearch => Output == ResearchOutput;
	[JsonIgnore] public bool IsUnit => Unit is not null;
	[JsonIgnore] public bool FromForest => Source == ProductionSource.Forest;
	[JsonIgnore] public bool FromField => Source == ProductionSource.Field;
	[JsonIgnore] public bool FromWild => Source == ProductionSource.Wild;
	[JsonIgnore] public string OutputName { get; private set; } = "";

	internal void Resolve(MilitaryDef military)
	{
		if (IsUnit)
			OutputName = military.Units[Unit!].Name;
		else if (IsResearch)
			OutputName = Text.Tr("Наука");
		else
		{
			OutputType = EconomyBalance.ParseResource(Output);
			OutputName = ResourceInfo.DisplayName(OutputType);
		}
		InputCosts = EconomyBalance.ParseCosts(Inputs);
	}
}

public sealed class MealDef
{
	public string Food { get; init; } = "";
	public int Happiness { get; init; }

	[JsonIgnore] public ResourceType FoodType { get; private set; }

	internal void Resolve() => FoodType = EconomyBalance.ParseResource(Food);
}

/// <summary>Один рівень будівлі. Покращення до нього відкривається рівнем науки Research.</summary>
public sealed class BuildingLevelDef
{
	private readonly string _name = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Name { get => KingdomOfCossacks.Text.Tr(_name); init => _name = value; }
	public int Research { get; init; }
	public OrderedDictionary<string, int> Cost { get; init; } = new();
	public float BuildSeconds { get; init; }
	public int Workers { get; init; }
	public int Housing { get; init; }
	public int Townettes { get; init; }
	/// <summary>Порядок, у якому мешканці хати беруть їжу, і скільки щастя дає кожна страва.</summary>
	public List<MealDef> Meals { get; init; } = new();
	public int StorageBonus { get; init; }
	/// <summary>Обсяг торгівлі: у скільки разів більше купець привозить і купує, поки стоїть Ратуша цього рівня. 1 — як є.</summary>
	public float TradeVolume { get; init; } = 1f;
	/// <summary>Корчма: з таким шансом на день, коли всі кобзарі вдома й усі працівники на місці, варить <see cref="MeadAmount"/> меду.</summary>
	public float MeadChance { get; init; }
	public int MeadAmount { get; init; } = 1;
	/// <summary>Скільки воїнів може бути приписано до будівлі (табір, корчма, застава).</summary>
	public int Garrison { get; init; }
	/// <summary>
	/// Коронна застава: скільки воїнів наймає на сполох, коли збройний загін іде на неї чи на коронну будівлю
	/// поруч, а захисників немає (<see cref="Military.RoyalAi.CallToArms"/>).
	/// </summary>
	public int Emergency { get; init; }
	/// <summary>Міцність споруди (частокіл, брама, вежа). 0 — звичайна будівля, яку захоплюють, а не руйнують.</summary>
	public float StructureHp { get; init; }
	/// <summary>Перекриває прохід усім (частокіл, вежа).</summary>
	public bool Blocking { get; init; }
	/// <summary>Брама: пропускає своїх, зупиняє чужих.</summary>
	public bool Gate { get; init; }
	public TowerDef? Tower { get; init; }
	/// <summary>Криниця: щастя за кожне пиття і скільки секунд качати воду.</summary>
	public float Drink { get; init; }
	public float PumpSeconds { get; init; } = 3f;
	public int FieldCapacity { get; init; }
	public float FieldRegrowSeconds { get; init; }
	[JsonRequired] public float Height { get; init; }
	public List<ProductionDef> Productions { get; init; } = new();

	/// <summary>Ціна в порядку з JSON: у цьому порядку будівельники несуть матеріали.</summary>
	[JsonIgnore] public OrderedDictionary<ResourceType, int> Costs { get; private set; } = new();

	internal void Resolve(MilitaryDef military)
	{
		Costs = EconomyBalance.ParseCosts(Cost);
		foreach (var production in Productions)
			production.Resolve(military);
		foreach (var meal in Meals)
			meal.Resolve();
	}
}

public sealed class BuildingDef
{
	public string Id { get; init; } = "";
	/// <summary>Розділ меню будівництва (id з categories).</summary>
	public string Category { get; init; } = "";
	public Placement Placement { get; init; } = Placement.Grass;
	/// <summary>Скільки таких будівель можна мати при рівні Ратуші 1 / 2 / 3.</summary>
	[JsonRequired] public List<int> MaxCount { get; init; } = new();
	public bool IsStorage { get; init; }
	/// <summary>Склад лише для одного товару (стайня — коні): інші склади цей товар не беруть. Місткість — storage_bonus.</summary>
	public string? Keeps { get; init; }
	public bool IsWell { get; init; }
	public bool IsMarket { get; init; }
	/// <summary>Лише королівська: стоїть у королівському таборі, гравець збудувати не може.</summary>
	public bool RoyalOnly { get; init; }
	public ProductionMode ProductionMode { get; init; } = ProductionMode.Split;
	[JsonPropertyName("color")] public string ColorHex { get; init; } = "#ffffff";
	public List<BuildingLevelDef> Levels { get; init; } = new();

	[JsonIgnore] public string Name => Levels[0].Name;
	[JsonIgnore] public bool IsChoice => ProductionMode == ProductionMode.Choice;
	[JsonIgnore] public ResourceType? KeptResource { get; private set; }
	/// <summary>Котрийсь рецепт на якомусь рівні потребує води з криниці.</summary>
	[JsonIgnore] public bool NeedsWater => Levels.Exists(l => l.Productions.Exists(p => p.NeedsWater));
	/// <summary>Для криниці: будівлі гравця, яким потрібна вода (рядок довідника) — з даних, щоб не розійтися з рецептами.</summary>
	[JsonIgnore] public IReadOnlyList<BuildingDef> WaterUsers { get; internal set; } = Array.Empty<BuildingDef>();

	public int MaxCountAt(int guildLevel) => MaxCount[Math.Clamp(guildLevel, 1, MaxCount.Count) - 1];

	internal void Resolve(MilitaryDef military)
	{
		if (Levels.Count == 0)
			throw new InvalidOperationException($"Будівля '{Id}' не має жодного рівня");
		foreach (var level in Levels)
			level.Resolve(military);
		KeptResource = Keeps is null ? null : EconomyBalance.ParseResource(Keeps);
	}
}

/// <summary>
/// Похід короля: у дні, кратні EveryDays, на кожне місто — коронне військо в ArmyFactor раза більше за його
/// воїнів (від MinArmy до MaxArmy), одразу на кілька (до MaxTargets) найважливіших будівель — Targets, за чергою.
/// </summary>
public sealed class KingDef
{
	[JsonRequired] public int EveryDays { get; init; }
	[JsonRequired] public float ArmyFactor { get; init; }
	[JsonRequired] public int MinArmy { get; init; }
	[JsonRequired] public int MaxArmy { get; init; }
	[JsonRequired] public int MaxTargets { get; init; }
	[JsonRequired] public List<string> Targets { get; init; } = new();
}

/// <summary>Утримання коней у стайні: зерно щодня й криниця поруч, інакше кінь може втекти.</summary>
public sealed class HorsesDef
{
	[JsonRequired] public int GrainPerHorse { get; init; }
	[JsonRequired] public float RunawayChance { get; init; }
}

public sealed class UnitDef
{
	private readonly string _name = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	[JsonRequired] public string Name { get => KingdomOfCossacks.Text.Tr(_name); init => _name = value; }
	[JsonRequired] public Battle.UnitRole Role { get; init; }
	[JsonRequired] public float MaxHp { get; init; }
	[JsonRequired] public float Damage { get; init; }
	[JsonRequired] public float Range { get; init; }
	[JsonRequired] public float ReloadTime { get; init; }
	[JsonRequired] public float MoveSpeed { get; init; }
	[JsonRequired] public float BulletSpeed { get; init; }
	[JsonRequired] public float AiSpreadDegrees { get; init; }
	/// <summary>Б'є впритул (кіннота).</summary>
	public bool Melee { get; init; }
	/// <summary>Стріляє ядрами по дузі (гармаші).</summary>
	public bool Artillery { get; init; }
	public float SplashRadius { get; init; }
	/// <summary>Множник шкоди по стінах і вежах.</summary>
	public float StructureMultiplier { get; init; } = 0.25f;
	/// <summary>Множник шкоди проти типів юнітів: { "gunner": 2.5 }.</summary>
	public Dictionary<string, float> BonusVs { get; init; } = new();
	/// <summary>Water — пливе лише водою (чайка).</summary>
	public Battle.UnitDomain Domain { get; init; } = Battle.UnitDomain.Land;
	public int Volley { get; init; } = 1;
	/// <summary>Скільки місць для десанту (чайка).</summary>
	public int Capacity { get; init; }
	/// <summary>Скільки місць у чайці займає цей воїн; 0 — не сідає (кіннота).</summary>
	public int BoatSlots { get; init; }
	/// <summary>Дивиться лише за рухом, а не за прицілом (кінні, чайка).</summary>
	public bool SteerByMovement { get; init; }
	/// <summary>Швидкість повороту, °/с; 0 — миттєво (гармаш — повільно).</summary>
	public float TurnSpeed { get; init; }
	/// <summary>Стріляє лише в межах ± стільки градусів від напрямку погляду; 0 — куди завгодно.</summary>
	public float AimArc { get; init; }
	/// <summary>Частка куль, що не беруть (характерник).</summary>
	public float BulletWard { get; init; }
	/// <summary>Відстань, з якої стрілець рубає шаблею замість пострілу (характерник); 0 — ні.</summary>
	public float MeleeRange { get; init; }
	public float MeleeDamage { get; init; }
	/// <summary>Особливе вміння: "morok"; null — немає.</summary>
	public string? Ability { get; init; }
	public float AbilitySeconds { get; init; }
	public float AbilityCooldown { get; init; }

	public Battle.UnitStats ToStats(string typeId, float strength = 100f) => new(
		Name, MaxHp * strength / 100f, Damage, Range, ReloadTime, MoveSpeed, BulletSpeed, AiSpreadDegrees,
		Role)
	{
		TypeId = typeId,
		Melee = Melee,
		Artillery = Artillery,
		SplashRadius = SplashRadius,
		StructureMultiplier = StructureMultiplier,
		BonusVs = BonusVs,
		Domain = Domain,
		Volley = Volley,
		Capacity = Capacity,
		BoatSlots = BoatSlots,
		SteerByMovement = SteerByMovement,
		TurnSpeed = TurnSpeed,
		AimArc = AimArc,
		BulletWard = BulletWard,
		MeleeRange = MeleeRange,
		MeleeDamage = MeleeDamage,
		Ability = Ability,
		AbilitySeconds = AbilitySeconds,
		AbilityCooldown = AbilityCooldown,
	};
}

/// <summary>Розділ меню будівництва.</summary>
public sealed class CategoryDef
{
	public string Id { get; init; } = "";
	private readonly string _name = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Name { get => KingdomOfCossacks.Text.Tr(_name); init => _name = value; }
	/// <summary>Файл значка з assets/icons без розширення.</summary>
	public string Icon { get; init; } = "";
}

/// <summary>Вежа сама стріляє по найближчому ворогу в межах дальності.</summary>
public sealed class TowerDef
{
	[JsonRequired] public float Range { get; init; }
	[JsonRequired] public float Damage { get; init; }
	[JsonRequired] public float ReloadTime { get; init; }
}

public sealed class MilitaryHappinessDef
{
	[JsonRequired] public float RoyalKilled { get; init; }
	[JsonRequired] public float CossackDied { get; init; }
	[JsonRequired] public float KobzarDied { get; init; }
	[JsonRequired] public float Converted { get; init; }
	[JsonRequired] public float PropagandaCapture { get; init; }
}

public sealed class MilitaryDef
{
	/// <summary>У метрах: вільні воїни, приписані ближче до будівлі під атакою, стають на захист.</summary>
	[JsonRequired] public float DefenseRadius { get; init; }
	[JsonRequired] public float ArriveRadius { get; init; }
	/// <summary>Радіус сутички, м: вороги з інших боїв ближче за це — теж ціль.</summary>
	[JsonRequired] public float EngageRadius { get; init; }
	[JsonRequired] public float SiegeSeconds { get; init; }
	[JsonRequired] public float PropagandaSiegeSeconds { get; init; }
	/// <summary>Підтримка кобзаря: свій воїн у колі його пісні (дальність кобзаря) б'є на стільки сильніше (0,15 — +15 %).</summary>
	[JsonRequired] public float KobzarDamageBonus { get; init; }
	/// <summary>Підтримка кобзаря: і тримає на стільки більше — шкода по ньому ділиться на 1 + це (див. <see cref="Battle.Unit.TakeDamage"/>).</summary>
	[JsonRequired] public float KobzarHealthBonus { get; init; }
	[JsonRequired] public float PersuadeChance { get; init; }
	[JsonRequired] public float PersuadeInterval { get; init; }
	[JsonRequired] public int MaxPerAttack { get; init; }
	/// <summary>У метрах: чайка з десантом пливе до цілі, якщо вода є не далі за це від неї.</summary>
	[JsonRequired] public float LandingReach { get; init; }
	/// <summary>Скільки секунд чайка після бою чекає, поки десант дійде до неї й сяде (решта йде додому пішки).</summary>
	[JsonRequired] public float BoardingSeconds { get; init; }
	/// <summary>Імена чайок: кожна нова бере вільне ім'я звідси (вигадані, чому саме такі — опис chaika_names в economy.schema.json).</summary>
	[JsonRequired] public List<string> ChaikaNames { get; init; } = new();
	/// <summary>Сила (у % від базового здоров'я) за рівнем табору / королівської застави.</summary>
	[JsonRequired] public List<float> CossackStrength { get; init; } = new();
	[JsonRequired] public List<float> RoyalStrength { get; init; } = new();
	[JsonRequired] public Dictionary<string, UnitDef> Units { get; init; } = new();
	[JsonRequired] public MilitaryHappinessDef Happiness { get; init; } = new();
}

/// <summary>
/// Корона гри: табір і напади. Запис (record), щоб складність, випадкова карта й підкріплення кампанії міняли лише
/// своє (<c>royal with { … }</c>), а решта полів, і нові теж, переходила сама.
/// </summary>
public sealed record RoyalDef
{
	[JsonRequired] public float FirstAttackDay { get; init; }
	[JsonRequired] public float AttackIntervalDays { get; init; }
	[JsonRequired] public int AttackersPerWave { get; init; }
	[JsonRequired] public int WaveGrowth { get; init; }
	[JsonRequired] public int TroopLimit { get; init; }
	[JsonRequired] public float SpawnIntervalDays { get; init; }
	[JsonRequired] public int StartTroops { get; init; }
	/// <summary>Скільки жовнірів король завжди лишає вдома.</summary>
	[JsonRequired] public int KeepHome { get; init; }
	/// <summary>Будівлі королівського табору (id з buildings).</summary>
	[JsonRequired] public List<string> Camp { get; init; } = new();
	/// <summary>Обнести табір частоколом із брамою в бік міста гравця.</summary>
	public bool Palisade { get; init; }
	/// <summary>
	/// Разом із <see cref="Palisade"/>: не прямокутник частоколу, а бастіонна фортеця — вал із частоколом,
	/// бастіони, над рікою «кліщі» (<see cref="FortPlan"/>, Кодак).
	/// </summary>
	public bool Bastions { get; init; }
	/// <summary>
	/// Кого набирають застави й похід короля і з якою вагою: { "royal": 4, "hussar": 1 }. Порядок — як у JSON: за ним
	/// кидок обирає тип (<see cref="Military.RoyalAi.PickRecruit"/>).
	/// </summary>
	[JsonRequired] public OrderedDictionary<string, int> Recruit { get; init; } = new();
	/// <summary>У скільки разів більша залога кожної застави, ніж у її рівні (вільна гра, «Великі бої»).</summary>
	public float GarrisonScale { get; init; } = 1f;
	/// <summary>Рівні коронних застав табору по черзі: [2, 1] — перша застава 2-го рівня, решта 1-го. Бракує — як останній.</summary>
	public List<int> OutpostLevels { get; init; } = new() { 1 };

	/// <summary>Рівень застави з таким номером у таборі (з нуля).</summary>
	public int OutpostLevel(int index) => OutpostLevels.Count == 0 ? 1 : OutpostLevels[Math.Clamp(index, 0, OutpostLevels.Count - 1)];
}

public sealed class StartDef
{
	[JsonRequired] public OrderedDictionary<string, int> Resources { get; init; } = new();
	[JsonRequired] public int Townies { get; init; }
}

public sealed class HappinessDef
{
	[JsonRequired] public float Start { get; init; }
	[JsonRequired] public float HomelessPerDay { get; init; }
	[JsonRequired] public float NoFood { get; init; }
	/// <summary>
	/// Трапеза тією самою стравою, що й минулого разу, бо іншої в місті немає: замість радості — ця зміна.
	/// Тож мінімум для спокійного міста — дві страви (риба й м'ясо або хліб): рибалка й ферма.
	/// null — правила немає: будь-яка страва радує за таблицею хати.
	/// </summary>
	[JsonRequired] public float? MonotonousMeal { get; init; }
	[JsonRequired] public float NoWell { get; init; }
	[JsonRequired] public float Sunny { get; init; }
	[JsonRequired] public float Rain { get; init; }
	[JsonRequired] public float Storm { get; init; }
	/// <summary>Житель страйкує, якщо щастя ≤ випадкового числа від 0 до StrikeThreshold.</summary>
	[JsonRequired] public float StrikeThreshold { get; init; }
	[JsonRequired] public float StrikeSecondsPerPoint { get; init; }
	/// <summary>Множник порогу для тих, хто робить їжу (рибалка, обійстя, пекар): бунтують рідше, щоб з бунту був вихід.</summary>
	[JsonRequired] public float StrikeFoodFactor { get; init; }
	/// <summary>Після бунту житель стільки секунд працює без нового бунту — проміжки, коли їжа таки носиться.</summary>
	[JsonRequired] public float StrikeRestSeconds { get; init; }
}

public sealed class WeatherDef
{
	[JsonRequired] public float RainChance { get; init; }
	[JsonRequired] public float StormChance { get; init; }
}

public sealed class TradeGoodDef
{
	[JsonRequired] public int Price { get; init; }
	/// <summary>Найбільше, що купець привозить на продаж за один візит; −1 — без обмежень (<see cref="Merchant.Unlimited"/>).</summary>
	[JsonRequired] public int Supply { get; init; }
	/// <summary>Найбільше, що купець готовий купити за один візит; −1 — без обмежень (питний мед).</summary>
	[JsonRequired] public int Demand { get; init; }
}

public sealed class MerchantDef
{
	[JsonRequired] public float FirstDay { get; init; }
	[JsonRequired] public float IntervalMin { get; init; }
	[JsonRequired] public float IntervalMax { get; init; }
	[JsonRequired] public float StayDays { get; init; }
	/// <summary>Прогрес торгівлі: + стільки до обсягу за кожну одиницю місткості складів понад базову (комори — більше торгівлі).</summary>
	[JsonRequired] public float VolumePerStorage { get; init; }
	[JsonRequired] public OrderedDictionary<string, TradeGoodDef> Goods { get; init; } = new();

	/// <summary>Товари в порядку з JSON: у цьому порядку купець щоразу кидає, скільки чого привіз.</summary>
	[JsonIgnore] public OrderedDictionary<ResourceType, TradeGoodDef> ParsedGoods { get; private set; } = new();

	internal void Resolve() =>
		ParsedGoods = new(Goods.Select(kv => KeyValuePair.Create(EconomyBalance.ParseResource(kv.Key), kv.Value)));
}

/// <summary>
/// Таблиці балансу економіки, завантажені з data/balance/economy.json.
/// </summary>
public sealed class EconomyBalance : DataFile
{
	[JsonRequired] public float DaySeconds { get; init; }
	[JsonRequired] public int BaseStorageCap { get; init; }
	[JsonRequired] public int ForestRadius { get; init; }
	[JsonRequired] public int MaxBuilders { get; init; }
	[JsonRequired] public float MealIntervalSeconds { get; init; }
	/// <summary>У клітинках: далі цього криниця для хати «не поруч».</summary>
	[JsonRequired] public int WellReach { get; init; }
	[JsonRequired] public HorsesDef Horses { get; init; } = new();
	[JsonRequired] public int MaxResearchLevel { get; init; }
	/// <summary>Рівень науки n коштує n × ResearchPointsPerLevel очок (але не більше, ніж рівень <see cref="ResearchCostMaxLevel"/>).</summary>
	[JsonRequired] public int ResearchPointsPerLevel { get; init; }
	/// <summary>Вище цього рівня наука не дорожчає: кожен наступний коштує, як він (6: з 7-го — як 6-й).</summary>
	[JsonRequired] public int ResearchCostMaxLevel { get; init; }

	/// <summary>Скільки очок коштує рівень науки level.</summary>
	public int ResearchCost(int level) => ResearchPointsPerLevel * Math.Min(level, ResearchCostMaxLevel);
	[JsonRequired] public StartDef Start { get; init; } = new();
	[JsonRequired] public HappinessDef Happiness { get; init; } = new();
	[JsonRequired] public WeatherDef Weather { get; init; } = new();
	[JsonRequired] public MerchantDef Merchant { get; init; } = new();
	[JsonRequired] public MilitaryDef Military { get; init; } = new();
	[JsonRequired] public RoyalDef Royal { get; init; } = new();
	[JsonRequired] public KingDef King { get; init; } = new();
	[JsonRequired] public List<CategoryDef> Categories { get; init; } = new();
	/// <summary>Базові будівлі (порядок навчання Ганни) — першими в смузі будівництва; решта — за розділами.</summary>
	[JsonRequired] public List<string> BuildFirst { get; init; } = new();
	[JsonRequired] public List<BuildingDef> Buildings { get; init; } = new();

	public BuildingDef Get(string id) => Buildings.First(b => b.Id == id);

	/// <summary>Усі страви, які їдять у хатах гравця (meals), без повторів, у порядку з даних.</summary>
	[JsonIgnore] public IReadOnlyList<ResourceType> Foods { get; private set; } = Array.Empty<ResourceType>();

	public const string DefaultPath = "res://data/balance/economy.json";

	public static EconomyBalance Load(string path = DefaultPath) => Parse(DataJson.ReadText(path));

	public static EconomyBalance Parse(string json)
	{
		var balance = DataJson.Parse<EconomyBalance>(json, "баланс економіки");
		foreach (var building in balance.Buildings)
			building.Resolve(balance.Military);
		balance.Foods = balance.Buildings.Where(b => !b.RoyalOnly).SelectMany(b => b.Levels).Where(l => l.Housing > 0)
			.SelectMany(l => l.Meals.Select(m => m.FoodType)).Distinct().ToList();
		var waterUsers = balance.Buildings.Where(b => b.NeedsWater && !b.RoyalOnly).ToList();
		foreach (var well in balance.Buildings.Where(b => b.IsWell))
			well.WaterUsers = waterUsers;
		balance.Merchant.Resolve();
		return balance;
	}

	public static ResourceType ParseResource(string name) => Enum.Parse<ResourceType>(name, ignoreCase: true);

	public static OrderedDictionary<ResourceType, int> ParseCosts(IEnumerable<KeyValuePair<string, int>> costs) =>
		new(costs.Select(kv => KeyValuePair.Create(ParseResource(kv.Key), kv.Value)));

	public static string CostText(IReadOnlyDictionary<ResourceType, int> costs) =>
		string.Join(", ", costs.Select(kv => $"{ResourceInfo.DisplayName(kv.Key)} {kv.Value}"));
}
