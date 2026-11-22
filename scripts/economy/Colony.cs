using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Net;
using KingdomOfCossacks.Camera;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Military;

namespace KingdomOfCossacks.Economy;

public enum Weather
{
	Sunny,
	Rain,
	Storm,
}

/// <summary>
/// Місто однієї сторони: запаси, будівлі й жителі, щастя й наука; ставить і покращує будівлі, розподіляє будівельників
/// та працівників, веде торгівлю. Спільне для всіх сторін — карта, поле бою, Корона, день, погода, реєстр будівель —
/// у <see cref="World"/>, тут — переадресація. Міста всіх сторін однакові: гру збирає й міста створює
/// <see cref="GameLoader"/>, а стан цього пристрою (вікна, вибір, привид будівлі, дотики) — в інтерфейсі
/// <see cref="EconomyHud"/> і керуванні <see cref="ColonyControls"/>.
/// </summary>
public partial class Colony : Node3D
{
	/// <summary>Минула доба: ліс відростає, погода й настрій, автозбереження.</summary>
	[Signal] public delegate void DayPassedEventHandler(int day);


	private const ulong WallMessageCooldownMs = 5000;

	/// <summary>Камера й карта: у першого міста — зі сцени, у суперників — світу (<see cref="Join"/>).</summary>
	[Export] public StrategyCamera Camera { get; set; } = null!;
	[Export] public WorldMap Map { get; set; } = null!;

	/// <summary>Спільний світ: карта, поле бою, Корона, день, погода, усі будівлі.</summary>
	public World World { get; private set; } = null!;
	/// <summary>Чия це сторона: місто гравця — козаки (Team.Cossacks).</summary>
	public Team Team { get; private set; } = Team.Cossacks;

	public EconomyBalance Balance { get; private set; } = null!;
	public Stockpile Stock { get; } = new();
	public Merchant Merchant { get; private set; } = null!;
	public Battlefield Battlefield => World.Battlefield;
	public RoyalAi RoyalAi => World.RoyalAi;
	public Building? GuildHall { get; private set; }
	public int Day => World.Day;
	public float DayFraction => World.DayFraction;
	public int Speed => World.Speed;
	/// <summary>Одне значення на все місто, 0–100. Нижче 50 жителі починають страйкувати.</summary>
	public float Happiness { get; private set; }
	public Weather Weather => World.Weather;
	public int ResearchLevel { get; private set; }
	public int ResearchPoints { get; private set; }
	public int PointsForNextLevel => Balance.ResearchCost(ResearchLevel + 1);
	/// <summary>Найвищий рівень науки, доступний у цій грі (у кампанії — за кількістю звільнених регіонів).</summary>
	public int ResearchCap { get; private set; }
	public int GuildLevel => GuildHall?.Level ?? 1;
	/// <summary>Королівський табір і напади цієї гри; null — ворогів немає.</summary>
	public RoyalDef? Royal => World.Royal;
	/// <summary>Правила цієї гри (вільна гра — розмір карти, складність, ліміти, шкода своїм); див. GameSession.Rules.</summary>
	public GameRules Rules => World.Rules;
	/// <summary>Скільки воїнів можна послати в один напад (з великими боями — більше).</summary>
	public int MaxPerAttack => FreePlayDef.Loaded.MaxPerAttack(Balance.Military.MaxPerAttack, Rules);
	public bool HasEnemy => Royal is not null;
	/// <summary>Скільки королівських будівель захоплено (для цілей місії).</summary>
	public int Captures { get; private set; }
	public int PropagandaCaptures { get; private set; }
	/// <summary>Усі будівлі світу — і свої, і чужі (чия — Building.Faction).</summary>
	public IReadOnlyList<Building> Buildings => World.Buildings;
	public IReadOnlyList<Townie> Townies => _townies;
	public IReadOnlyList<Townette> Townettes => _townettes;

	/// <summary>Є майданчик без жодного будівельника — бо всі жителі зайняті.</summary>
	public bool HasStalledSites =>
		Own.Any(b => b.State == BuildingState.Construction && b.Assigned.Count == 0);

	public bool CanTrade => Merchant.IsPresent || Own.Any(b => b.Def.IsMarket && b.IsOperational);

	/// <summary>
	/// Обсяг торгівлі: у скільки разів більше купець привозить і купує. За рівнем Ратуші (Магістрат ×1,5,
	/// Гетьманський двір ×2) плюс за місткість складів понад базову (кожна комора — більше торгівлі).
	/// Діє з наступного приїзду купця.
	/// </summary>
	public float TradeVolume =>
		(GuildHall?.LevelDef.TradeVolume ?? 1f) + Balance.Merchant.VolumePerStorage * Mathf.Max(0, Stock.StorageCap - Balance.BaseStorageCap);

	/// <summary>Чи місто ще в грі: його Ратуша стоїть і досі його (у протистоянні Ратуша — серце міста).</summary>
	public bool IsAlive => GuildHall is { } hall && IsInstanceValid(hall) && hall.Faction == Team;

	/// <summary>Будівлі цієї сторони.</summary>
	private IEnumerable<Building> Own => World.Buildings.Where(b => b.Faction == Team);

	private readonly List<Townie> _townies = new();
	private readonly List<Townette> _townettes = new();
	private ulong _lastWallMessageMs;
	private readonly HashSet<string> _disabled = new();
	private bool _researchCapWarned;

	// ── Цей пристрій ─────────────────────────────────────────────────────────────

	/// <summary>
	/// Інтерфейс — лише в міста своєї сторони на цьому пристрої (<see cref="AttachUi"/>); в інших міст null, і їхні
	/// повідомлення через <c>_hud?.ShowMessage</c> просто мовчать. Місто лише повідомляє інтерфейсу й керуванню про
	/// своє і не бере з них нічого для рішень: місто рахує кожен пристрій мережевої гри, а інтерфейс є лише на одному.
	/// </summary>
	private EconomyHud? _hud;

	/// <summary>Керування містом на цьому пристрої: вибрана будівля, привид будівлі, дотики; null — як і <see cref="_hud"/>.</summary>
	public ColonyControls? Controls { get; private set; }

	/// <summary>Інтерфейс цього пристрою — для налагоджувальних прапорців (відкрити панель чи меню на старті).</summary>
	internal EconomyHud? Hud => _hud;

	/// <summary>Своя сторона цього пристрою: інтерфейс уже готовий (його _Ready пройшов) — тепер місто може до нього писати.</summary>
	internal void AttachUi(EconomyHud hud, ColonyControls controls)
	{
		_hud = hud;
		Controls = controls;
	}

	// ── Старт ────────────────────────────────────────────────────────────────────

	/// <summary>
	/// Місто стає стороною team у світі world: карта, камера й баланс — світу, купець — свій. Ще до дерева й до карти;
	/// що з ним далі (старт чи збереження), вирішує <see cref="GameLoader"/>.
	/// </summary>
	internal void Join(World world, Team team)
	{
		World = world;
		Team = team;
		Map = world.Map;
		Camera = world.Camera;
		Balance = world.Balance;
		Merchant = new Merchant(Balance.Merchant);
		world.AddColony(this);
	}

	/// <summary>
	/// Місто слухає світ і поле бою: минула доба (настрій, корчми, автозбереження), загиблі (настрій), відбиті напади
	/// (повідомлення). Кожне місто — по черзі створення: від цього залежить порядок обробки доби, а з ним і кидків.
	/// </summary>
	internal void ListenToWorld()
	{
		World.DayPassed += OnDayPassed;
		Battlefield.UnitDied += OnUnitDied;
		Battlefield.AttackRepelled += OnAttackRepelled;
	}

	/// <summary>
	/// Стартові умови: настрій зі старту; у вільній грі (і в суперників) — уся наука з балансу; у місії — її заборони,
	/// наука і все, що накопичила кампанія (наука, бонуси звільнених регіонів, монета долі).
	/// </summary>
	internal void ApplyStart(MissionDef? mission)
	{
		Happiness = Balance.Happiness.Start;
		if (mission is null)
		{
			ResearchCap = Balance.MaxResearchLevel;
			return;
		}

		foreach (string id in mission.Disabled)
			_disabled.Add(id);

		if (GameSession.Instance.IsCampaignMission)
			ApplyCampaignProgress();
		else
			ResearchCap = Balance.MaxResearchLevel;

		// research_level — наука щонайменше такого рівня (Кодакові потрібна верф); хто в кампанії вже знає більше — не втрачає.
		if (mission.ResearchLevel is { } research && research > ResearchLevel)
		{
			ResearchLevel = Mathf.Min(research, Balance.MaxResearchLevel);
			ResearchPoints = 0;
		}
		if (mission.ResearchLevel is not null)
			ResearchCap = Mathf.Max(ResearchCap, ResearchLevel);
	}

	private void ApplyCampaignProgress()
	{
		var state = GameSession.Instance.State!;
		var campaign = GameSession.Instance.Campaign!;
		ResearchCap = Mathf.Min(state.ResearchCap, Balance.MaxResearchLevel);
		ResearchLevel = Mathf.Min(state.ResearchLevel, ResearchCap);
		ResearchPoints = ResearchLevel == state.ResearchLevel ? state.ResearchPoints : 0;
		Stock.Add(ResourceType.Gold, state.BonusGold);
		foreach (var conquered in campaign.Regions.Where(r => state.IsConquered(r.Id)))
		{
			foreach (var (name, amount) in conquered.Bonus)
				Stock.Add(EconomyBalance.ParseResource(name), amount);
		}
	}

	/// <summary>Стартові запаси (місії чи балансу) — після готових будівель: їхні склади вже додали місткості.</summary>
	internal void AddResources(IEnumerable<KeyValuePair<string, int>> resources)
	{
		foreach (var (name, amount) in resources)
			Stock.Add(EconomyBalance.ParseResource(name), amount);
	}

	// ── Вихід і кінець місії ─────────────────────────────────────────────────────

	/// <summary>
	/// Вийти з гри: з місії — на карту України, з вільної гри — в головне меню. Незакінчена місія зберігається —
	/// її продовжують кнопкою «Продовжити» (у меню) чи «Продовжити місію» (на карті).
	/// </summary>
	public void LeaveToMenu()
	{
		GetTree().Paused = false;
		Engine.TimeScale = 1;
		string scene = GameSession.Instance.IsCampaignMission ? GameSession.CampaignMapScene : GameSession.MainMenuScene;
		// Мережева гра: вийти — закрити з'єднання (інші продовжать без цього гравця).
		Net.NetSession.Instance?.Leave();
		LeaveMission();
		GetTree().ChangeSceneToFile(scene);
	}

	/// <summary>Місію виграно чи програно: гра на паузі під підсумком, тож закриваємо вікна й відпускаємо воїна.</summary>
	internal void FinishMission()
	{
		CloseSave();
		_hud?.ClosePopups();
		Battlefield.LocalControl.ReleaseControl();
		SetSpeed(1);
	}

	// ── Такт ─────────────────────────────────────────────────────────────────────

	/// <summary>Минула доба у світі: настрій міста (погода вже нова), корчми варять мед, автозбереження.</summary>
	private void OnDayPassed(int day)
	{
		DailyHappiness();
		BrewMead();
		Autosave();
		EmitSignal(SignalName.DayPassed, day);
	}

	public override void _PhysicsProcess(double delta)
	{
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled)
			return;
		if (GuildHall is not null && Merchant.Update(DayFraction, TradeVolume))
			_hud?.ShowMessage(Merchant.IsPresent ? Text.Tr("Приїхав купець! Відкрийте «Торгівлю»") : Text.Tr("Купець поїхав"), 4f);

		AssignBuilders();
	}

	/// <summary>Швидкість гри — одна на всіх; у мережевій грі — наказом.</summary>
	public void SetSpeed(int speed)
	{
		if (Lockstep.ShouldSend(Team))
			Lockstep.Send(new SpeedCommand(Team, speed));
		else
			World.SetSpeed(speed);
	}

	public void ShowMessage(string text, float seconds = 3f) => _hud?.ShowMessage(text, seconds);

	/// <summary>Цілі місії чи тестової карти (null — вільна гра); їх показує книга.</summary>
	public IGoalTracker? Goals { get; set; }
}
