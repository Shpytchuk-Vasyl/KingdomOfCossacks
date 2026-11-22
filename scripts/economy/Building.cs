using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.Economy;

public enum BuildingState
{
	Construction,
	Active,
}

/// <summary>Чому виробництво стоїть (значок над будівлею й рядок у панелі).</summary>
public enum BuildingWarning
{
	None,
	/// <summary>Склад повний — готове нікуди класти.</summary>
	StorageFull,
	/// <summary>Бракує сировини; що саме й скільки — у WarningDetail.</summary>
	Missing,
	NoWell,
	ForestCut,
	FieldRegrowing,
	GarrisonFull,
}

/// <summary>Чому стоїть працівник чи майданчик; для Missing — чого бракує словами (Detail) і чого найбільше (Missing).</summary>
public readonly record struct Holdup(BuildingWarning Kind, string Detail = "", ResourceType? Missing = null);

/// <summary>
/// Будівля на карті. Під час будівництва (або покращення до наступного рівня) чекає,
/// поки будівельники принесуть усі матеріали і відпрацюють BuildSeconds.
/// </summary>
public partial class Building : Node3D, IStructure, ITickedNode
{
	public BuildingDef Def { get; private set; } = null!;
	public Vector2I Tile { get; private set; }
	public int Level { get; private set; } = 1;
	public BuildingState State { get; private set; } = BuildingState.Construction;
	/// <summary>Чия будівля. Коронні стоять у таборі Корони; їх можна захопити.</summary>
	public Team Faction { get; private set; } = Team.Cossacks;
	/// <summary>Іде покращення: будівля тим часом лишається складом / криницею / житлом.</summary>
	public bool IsUpgrading { get; private set; }
	public List<Townie> Assigned { get; } = new();
	public List<Townie> Residents { get; } = new();
	public List<Townette> Townettes { get; } = new();
	/// <summary>
	/// Чому виробництво стоїть (немає сировини, криниці, лісу...). None — усе гаразд. Майданчик — чого бракує
	/// будівельникам; діюча будівля — причина першого з її працівників, що стоїть (<see cref="Townie.Holdup"/>).
	/// Причину тримає сам працівник і скидає на кожному кроці, тож вона не переживає ні умову (на складі звільнилось
	/// місце, товар куплено), ні самого працівника на цій роботі.
	/// </summary>
	public BuildingWarning Warning => Current.Kind;
	/// <summary>Для Missing: чого бракує («Камінь 2, Сталь 1»).</summary>
	public string WarningDetail => Current.Detail ?? "";
	/// <summary>Для Missing: чого бракує найбільше — його значок над будівлею червоним; null — знак питання.</summary>
	public ResourceType? MissingResource => Current.Missing;

	// Чого бракує майданчику: ставлять і знімають будівельники (Townie.Builder).
	private Holdup _site;

	private Holdup Current
	{
		get
		{
			if (State == BuildingState.Construction)
				return _site;
			foreach (var worker in Assigned)
			{
				if (worker.Holdup.Kind != BuildingWarning.None)
					return worker.Holdup;
			}
			return default;
		}
	}

	/// <summary>Біля будівлі йде бій (ставить <c>World.MarkFights</c> щотакту) — над нею схрещені шаблі.</summary>
	public bool InFight { get; set; }
	/// <summary>Облога: 0–1, скільки лишилося до захоплення; ставить <c>World.MarkFights</c> щотакту. Над дахом — смужка «Облога N%».</summary>
	public float SiegeProgress { get; set; }
	/// <summary>Облогу ведуть самі кобзарі — смужка підписана «Словом».</summary>
	public bool SiegeByWord { get; set; }

	public int FieldGrain { get; private set; }
	/// <summary>Для кузні: який рецепт обрав гравець.</summary>
	public int ChoiceIndex { get; private set; }

	/// <summary>Поточна міцність споруди (частокіл, брама, вежа).</summary>
	public float StructureHp { get; private set; }
	public bool IsStructure => LevelDef.StructureHp > 0;
	public bool IsStanding => IsStructure && State == BuildingState.Active && StructureHp > 0;
	public float StructureRadius => _tileSize * 0.5f;
	public bool IsThreat => LevelDef.Tower is not null;
	public float ThreatRange => LevelDef.Tower?.Range ?? 0f;

	/// <summary>Будівництво чи покращення завершено (або будівля одразу готова).</summary>
	[Signal] public delegate void CompletedEventHandler(Building building);
	/// <summary>Споруду зруйновано — її треба прибрати з карти.</summary>
	[Signal] public delegate void DestroyedEventHandler(Building building);

	/// <summary>Товари цього складу (Ратуші, комори); в інших будівель порожньо. Діючі склади веде Colony.Stock.</summary>
	public Store Goods { get; } = new();

	private readonly Queue<ResourceType> _toDeliver = new();
	private readonly Dictionary<Townie, ProductionDef> _split = new();
	private int _maxBuilders;
	private int _delivered;
	private int _total;
	private float _buildWork;
	private float _fieldRegrow;
	private float _tileSize;

	public BuildingLevelDef LevelDef => Def.Levels[Level - 1];
	public BuildingLevelDef? NextLevel => Level < Def.Levels.Count ? Def.Levels[Level] : null;
	public bool IsOperational => State == BuildingState.Active || IsUpgrading;
	public int MaxAssigned => State == BuildingState.Construction ? _maxBuilders : LevelDef.Workers;
	public bool AllDelivered => _delivered >= _total;
	public int DeliveredMaterials => _delivered;
	public int TotalMaterials => _total;

	private BuildingLevelDef TargetLevel => IsUpgrading ? NextLevel! : LevelDef;

	/// <summary>Половина прогресу — доставка матеріалів, половина — робота на майданчику.</summary>
	public float Progress
	{
		get
		{
			if (State == BuildingState.Active)
				return 1f;

			float delivery = _total == 0 ? 1f : (float)_delivered / _total;
			float work = TargetLevel.BuildSeconds <= 0 ? 1f : _buildWork / TargetLevel.BuildSeconds;
			return 0.5f * delivery + 0.5f * Mathf.Min(work, 1f);
		}
	}

	public void Setup(BuildingDef def, Vector2I tile, float tileSize, int maxBuilders)
	{
		Def = def;
		Tile = tile;
		_tileSize = tileSize;
		_maxBuilders = maxBuilders;
		BeginConstruction(LevelDef.Costs);
	}

	public override void _Ready()
	{
		if (GetParent() is Colony colony)
		{
			if (Def.Placement == Placement.Shore)
				_facing = colony.Map.WaterYaw(Tile);
			// Люди обходять будівлі вулицями (стіни блокують шлях окремо).
			if (!IsWall)
				colony.Map.SetOccupied(Tile, true);
			// На схилі під будівлею — тераса: земля клітинки рівна, модель не висить і не тоне.
			colony.Map.SetTerrace(Tile, true);
		}
		_viewReady = true;
		UpdateVisual();
	}

	/// <summary>Частокіл, брама й вежа — стіна, з якою змикаються сусідні частоколи.</summary>
	public bool IsWall => Def.Levels[0].Blocking || Def.Levels[0].Gate;

	/// <summary>З якими сусідами-стінами змикається модель (частокіл, брама).</summary>
	public WallLinks Links { get; private set; }

	/// <summary>
	/// Частокіл на валу бастіонної фортеці: відрізки обрису в цій клітинці (пари точок, метри від середини; x — X, y — Z),
	/// <see cref="FortPlan.TraceAt"/>. Тоді модель іде точно по обрису, а не до сусідніх клітинок (<see cref="Links"/>).
	/// </summary>
	public Vector2[]? Trace { get; init; }

	public void SetLinks(WallLinks links)
	{
		if (Links == links)
			return;
		Links = links;
		UpdateVisual();
	}

	public void SetFaction(Team owner)
	{
		Faction = owner;
		ClearSiteMissing();
		_split.Clear();
		UpdateVisual();
	}

	public bool Removed { get; set; }

	// Що вже показано над будівлею: ставимо в рушій лише зміну — щотакту для сотні будівель це сотні зайвих викликів.
	private string _shownLabel = "";
	private (string Icon, Color Color)? _shownStatus;

	/// <summary>Такт будівлі: кличе світ одним циклом (<see cref="World"/>), а не рушій для кожної окремо.</summary>
	public void Tick(double delta)
	{
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled || Removed)
			return;
		// Лопаті вітряка крутяться, поки млин працює.
		if (_spinner is { } spinner && State == BuildingState.Active && Assigned.Count > 0)
			spinner.Node.RotateObjectLocal(spinner.Axis, (float)delta * 1.2f);

		if (_fieldRegrow > 0)
		{
			_fieldRegrow -= Sim.Delta(delta);
			if (_fieldRegrow <= 0)
				FieldGrain = LevelDef.FieldCapacity;
		}

		string label = IsStanding && StructureHp < LevelDef.StructureHp ? Mathf.CeilToInt(StructureHp).ToString()
			: Faction == Teams.Local && State == BuildingState.Construction ? $"{Mathf.RoundToInt(Progress * 100)}%"
			: "";
		if (label != _shownLabel)
		{
			_shownLabel = label;
			ShowLabel(label);
		}

		var status = StatusIcon();
		if (status != _shownStatus)
		{
			_shownStatus = status;
			ShowStatus(status);
		}
		UpdateSiegeBar();
	}

	/// <summary>
	/// Значок над будівлею, як у референсі: бій; чужа — корона Корони чи прапорець суперника; немає працівників («Zzz»);
	/// склад повний («!»); бракує сировини — значок того, чого бракує («?», коли невідомо чого); немає криниці чи лісу;
	/// поле відростає (жовтий «?»). Null — усе гаразд.
	/// </summary>
	public (string Icon, Color Color)? StatusIcon()
	{
		var red = new Color(1f, 0.35f, 0.25f);
		if (InFight)
			return ("battle", red);
		if (Faction != Teams.Local)
			return IsStructure ? null : Faction == Team.Royals ? ("crown", new Color(1f, 0.82f, 0.3f)) : ("flag", Faction.Color());
		// Майданчик чекає матеріалів, яких немає на складах: значок саме того, чого бракує, червоним.
		string missing = MissingResource is { } resource ? UI.Icons.IdOf(resource) : "missing";
		if (State == BuildingState.Construction)
			return Warning == BuildingWarning.Missing ? (missing, red) : null;
		if (LevelDef.Workers > 0 && Assigned.Count == 0)
			return ("sleep", Colors.White);
		return Warning switch
		{
			BuildingWarning.StorageFull => ("warning", red),
			BuildingWarning.NoWell => ("water", red),
			BuildingWarning.ForestCut => ("wood", red),
			BuildingWarning.FieldRegrowing => ("missing", new Color(1f, 0.85f, 0.3f)),
			BuildingWarning.Missing => (missing, red),
			_ => null,
		};
	}

	/// <summary>Майданчику бракує матеріалів: detail — чого й скільки, first — чого найбільше.</summary>
	public void SetSiteMissing(string detail, ResourceType? first) => _site = new Holdup(BuildingWarning.Missing, detail, first);

	public void ClearSiteMissing() => _site = default;

	/// <summary>Попередження словами для панелі; null — усе гаразд.</summary>
	public string? WarningText => Warning switch
	{
		BuildingWarning.StorageFull => Text.Tr("Склад повний — готове нікуди класти"),
		BuildingWarning.Missing => Text.Tr("Бракує: {0}", WarningDetail),
		BuildingWarning.NoWell => Text.Tr("Немає криниці"),
		BuildingWarning.ForestCut => Text.Tr("Ліс вирубано"),
		BuildingWarning.FieldRegrowing => Text.Tr("Поле відростає"),
		BuildingWarning.GarrisonFull => Text.Tr("Залога повна"),
		_ => null,
	};

	/// <summary>
	/// Стан будівлі для збереження; returned — матеріали, які несли будівельники (вони повертаються в чергу),
	/// goods — товари складу разом з тим, що несли жителі (null — порожньо).
	/// </summary>
	public Campaign.BuildingSave Save(IEnumerable<ResourceType>? returned, IReadOnlyDictionary<ResourceType, int>? goods) => new()
	{
		Def = Def.Id,
		X = Tile.X,
		Y = Tile.Y,
		Level = Level,
		State = State,
		IsUpgrading = IsUpgrading,
		Faction = Faction,
		ToDeliver = _toDeliver.Concat(returned ?? Enumerable.Empty<ResourceType>()).ToList(),
		Delivered = _delivered,
		Total = _total,
		BuildWork = _buildWork,
		FieldGrain = FieldGrain,
		FieldRegrow = _fieldRegrow,
		ChoiceIndex = ChoiceIndex,
		StructureHp = StructureHp,
		// Лише майданчика: причину працівника той знову знайде за кілька секунд після завантаження.
		Warning = _site.Kind,
		WarningDetail = _site.Detail ?? "",
		Stock = new(goods?.Where(kv => kv.Value != 0).ToDictionary(kv => kv.Key, kv => kv.Value) ?? new Dictionary<ResourceType, int>()),
	};

	/// <summary>Стан зі збереження; кличеться після Setup, до додавання в дерево (модель одразу будується правильна).</summary>
	public void Restore(Campaign.BuildingSave save)
	{
		Level = save.Level;
		State = save.State;
		IsUpgrading = save.IsUpgrading;
		Faction = save.Faction;
		_toDeliver.Clear();
		foreach (var item in save.ToDeliver)
			_toDeliver.Enqueue(item);
		Goods.Restore(save.Stock);
		_delivered = save.Delivered;
		_total = save.Total;
		_buildWork = save.BuildWork;
		FieldGrain = save.FieldGrain;
		_fieldRegrow = save.FieldRegrow;
		ChoiceIndex = save.ChoiceIndex;
		StructureHp = save.StructureHp;
		_site = save.Warning == BuildingWarning.Missing ? new Holdup(BuildingWarning.Missing, save.WarningDetail) : default;
		UpdateVisual();
	}

	public bool TryTakeDeliveryItem(out ResourceType resource) => _toDeliver.TryDequeue(out resource);

	public void ReturnDeliveryItem(ResourceType resource) => _toDeliver.Enqueue(resource);

	/// <summary>Матеріали, які ще ніхто не взявся нести (без тих, що вже в руках будівельників), у порядку черги.</summary>
	public OrderedDictionary<ResourceType, int> PendingMaterials() =>
		new(_toDeliver.GroupBy(r => r).Select(g => KeyValuePair.Create(g.Key, g.Count())));

	/// <summary>Будівельник доніс на майданчик одну одиницю матеріалу (яку саме — уже знято з черги доставки).</summary>
	public void Deliver()
	{
		_delivered++;
		if (AllDelivered)
			ClearSiteMissing();
		UpdateVisual();
	}

	public void AddBuildWork(float seconds)
	{
		if (State != BuildingState.Construction || !AllDelivered)
			return;

		_buildWork += seconds;
		UpdateVisual();
		if (_buildWork >= TargetLevel.BuildSeconds)
			Complete();
	}

	/// <summary>Як у референсі: покращення — це знову будівництво, з доставкою матеріалів.</summary>
	public void StartUpgrade()
	{
		IsUpgrading = true;
		State = BuildingState.Construction;
		ClearSiteMissing();
		_split.Clear();
		BeginConstruction(NextLevel!.Costs);
		UpdateVisual();
	}

	public void Complete()
	{
		if (IsUpgrading)
		{
			Level++;
			IsUpgrading = false;
		}

		State = BuildingState.Active;
		FieldGrain = LevelDef.FieldCapacity;
		StructureHp = LevelDef.StructureHp;
		UpdateVisual();
		EmitSignal(SignalName.Completed, this);
	}

	public void TakeStructureDamage(float amount)
	{
		if (!IsStanding)
			return;

		StructureHp -= amount;
		if (StructureHp <= 0)
			EmitSignal(SignalName.Destroyed, this);
	}

	/// <summary>
	/// Рецепт для працівника. У кузні — той, що обрав гравець; на фермі й руднику кожен
	/// новий працівник бере рецепт, на якому зараз найменше людей.
	/// </summary>
	public ProductionDef? ProductionFor(Townie townie)
	{
		var productions = LevelDef.Productions;
		if (productions.Count == 0)
			return null;
		if (Def.IsChoice)
			return productions[ChoiceIndex % productions.Count];
		if (_split.TryGetValue(townie, out var assigned))
			return assigned;

		var least = productions.OrderBy(p => _split.Values.Count(v => v == p)).First();
		_split[townie] = least;
		return least;
	}

	public void Release(Townie townie) => _split.Remove(townie);

	/// <summary>Що робить цей працівник (без призначення нового рецепта); null — ще не почав.</summary>
	public ProductionDef? WorkerProduction(Townie townie)
	{
		var productions = LevelDef.Productions;
		if (productions.Count == 0)
			return null;
		return Def.IsChoice ? productions[ChoiceIndex % productions.Count] : _split.GetValueOrDefault(townie);
	}

	public void SetChoice(int index)
	{
		if (index >= 0 && index < LevelDef.Productions.Count)
			ChoiceIndex = index;
	}

	/// <summary>Поле ферми: коли його спустошили, воно відростає повністю через FieldRegrowSeconds.</summary>
	public int TakeFieldGrain(int amount)
	{
		int taken = Mathf.Min(amount, FieldGrain);
		FieldGrain -= taken;
		if (FieldGrain <= 0)
			_fieldRegrow = LevelDef.FieldRegrowSeconds;
		return taken;
	}

	/// <summary>Черга доставки — у порядку ціни з JSON (<see cref="BuildingLevelDef.Costs"/>), однаковому на кожному пристрої.</summary>
	private void BeginConstruction(OrderedDictionary<ResourceType, int> costs)
	{
		_toDeliver.Clear();
		foreach (var (resource, amount) in costs)
		{
			for (int i = 0; i < amount; i++)
				_toDeliver.Enqueue(resource);
		}
		_total = _toDeliver.Count;
		_delivered = 0;
		_buildWork = 0;
	}
}
