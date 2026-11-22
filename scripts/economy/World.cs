using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Camera;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Military;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Спільне для всіх сторін: карта, поле бою, Корона, день і погода, швидкість гри й реєстр усіх будівель
/// (своїх, суперників і коронних — хто чий, видно з Building.Faction). Міста сторін — <see cref="Colony"/>: кожне
/// зі своїми складами, жителями, наукою й настроєм. Перше (зі сцени) — місто гравця на цьому пристрої
/// (<see cref="Local"/>): його інтерфейс і керування. У звичайній грі місто одне.
/// </summary>
public partial class World : Node3D
{
	/// <summary>Минула доба (після того, як ліс відріс і випала нова погода).</summary>
	[Signal] public delegate void DayPassedEventHandler(int day);

	private readonly List<Colony> _colonies = new();

	public EconomyBalance Balance { get; private set; } = null!;
	public GameRules Rules { get; set; } = GameRules.Classic;
	public WorldMap Map { get; private set; } = null!;
	public StrategyCamera Camera { get; private set; } = null!;
	public Battlefield Battlefield { get; set; } = null!;
	public RoyalAi RoyalAi { get; set; } = null!;
	/// <summary>Похід короля в дні, кратні king.every_days (60); null — світ без міст (прототипи).</summary>
	public KingsHost? King { get; set; }
	/// <summary>Корона цієї гри (null — без Корони).</summary>
	public RoyalDef? Royal { get; set; }
	public int Seed { get; set; }

	public int Day { get; set; } = 1;
	/// <summary>Скільки секунд минуло від початку доби.</summary>
	public float DayTimer { get; set; }
	public float DayFraction => Day + DayTimer / Balance.DaySeconds;
	public Weather Weather { get; set; } = Weather.Sunny;
	/// <summary>Пільга навчання місії (MissionDef.GentleDays): до цього дня включно ясно, а безхатні не псують настрою.</summary>
	public int GentleDays { get; set; }
	public bool IsGentleDay => Day <= GentleDays;
	/// <summary>Швидкість гри: 1×, 2×, 3×.</summary>
	public int Speed { get; private set; } = 1;

	/// <summary>Усі будівлі світу і хто на якій клітинці (заповнюють міста, коли ставлять, знімають і втрачають будівлі).</summary>
	public List<Building> Buildings { get; } = new();
	public Dictionary<Vector2I, Building> ByTile { get; } = new();

	/// <summary>Міста сторін; перше — місто цього пристрою.</summary>
	public IReadOnlyList<Colony> Colonies => _colonies;
	public Colony Local => _colonies[0];

	public void Setup(EconomyBalance balance, WorldMap map, StrategyCamera camera)
	{
		Balance = balance;
		Map = map;
		Camera = camera;
		AddChild(new TickCrowd { Name = "TickCrowd" });
	}

	// Мережева гра могла скінчитися на такті, що чекав наказів: прапорець не має дожити до меню й наступної гри.
	public override void _ExitTree() => Sim.Stalled = false;

	/// <summary>
	/// Такт воїнів, жителів і будівель — одним циклом після решти симуляції (міст, бою, штучних гравців), а не рушієм
	/// для кожного окремо: виклик рушія в C# на слабкому телефоні коштує десятки мікросекунд, а таких вузлів сотні —
	/// на Huawei це була половина такту. Порядок фіксований (воїни → жителі й господині кожного міста → будівлі,
	/// у кожному списку — за порядком появи), однаковий на кожному пристрої мережевої гри. Списки копіюються на початку:
	/// хто загинув чи пішов посеред циклу, позначений <see cref="ITickedNode.Removed"/>, а новий почне з наступного такту.
	/// </summary>
	private sealed partial class TickCrowd : Node
	{
		private World _world = null!;
		private readonly List<Unit> _units = new();
		private readonly List<Walker> _walkers = new();
		private readonly List<Building> _buildings = new();

		public override void _Ready()
		{
			_world = GetParent<World>();
			// Після міст, бою й штучних гравців (у них пріоритет 0): їхні рішення цього такту воїни, жителі й будівлі
			// виконують у тому самому такті.
			ProcessPhysicsPriority = 100;
		}

		public override void _PhysicsProcess(double delta)
		{
			if (Sim.Stalled)
				return;
			if (_world.Battlefield is { } battlefield)
			{
				_units.Clear();
				_units.AddRange(battlefield.Units);
				foreach (var unit in _units)
					unit.Tick(delta);
			}
			_walkers.Clear();
			foreach (var colony in _world._colonies)
			{
				_walkers.AddRange(colony.Townies);
				_walkers.AddRange(colony.Townettes);
			}
			foreach (var walker in _walkers)
				walker.Tick(delta);
			_buildings.Clear();
			_buildings.AddRange(_world.Buildings);
			foreach (var building in _buildings)
				building.Tick(delta);
		}
	}

	public void AddColony(Colony colony) => _colonies.Add(colony);

	/// <summary>Воїн за порядковим номером (<see cref="SimIds"/>) — для наказів мережею; немає (загинув) — null.</summary>
	public Unit? UnitBySimId(long id) => Battlefield.AllUnits.FirstOrDefault(u => u.SimId == id);

	/// <summary>Місто гравця на цьому пристрої (з інтерфейсом).</summary>
	public Colony LocalColony => ColonyOf(Teams.Local) ?? Local;

	/// <summary>Місто сторони team; null — Корона чи такої сторони в грі немає.</summary>
	public Colony? ColonyOf(Team team) => _colonies.FirstOrDefault(c => c.Team == team);

	/// <summary>
	/// Темп гри, поки гравець веде воїна: бій у Авто триває 15–60 с, перестрілка — 12–25, а під Контролем гравець має
	/// встигати прицілитись і щось змінити. Тож замість швидкості 1–3× — повільніше за звичайну: 0,7; на 0,6 гравцеві
	/// вже заповільно.
	/// </summary>
	public const float ControlTimeScale = 0.7f;

	public void SetSpeed(int speed)
	{
		Speed = speed;
		UpdateTimeScale();
	}

	/// <summary>
	/// Engine.TimeScale: швидкість гри або, під Контролем, <see cref="ControlTimeScale"/>. У мережевій грі час спільний
	/// для всіх пристроїв, тож там Контроль темпу не міняє.
	/// </summary>
	public void UpdateTimeScale() =>
		Engine.TimeScale = Net.Lockstep.Current is null && Battlefield?.LocalControl.Controlled is not null ? ControlTimeScale : Speed;

	/// <summary>Такти симуляції від початку гри (фізичні кадри: 60 на секунду реального часу).</summary>
	public long Tick { get; private set; }

	/// <summary>--sim-hash=N: кожні N тактів друкувати контрольну суму стану (перевірка детермінізму, мережева гра).</summary>
	private readonly int _hashEvery = int.TryParse(CommandLine.Value("--sim-hash"), out int every) ? every : 0;

	public override void _PhysicsProcess(double delta)
	{
		// Мережева гра: на початку ходу — накази всіх гравців; їх ще немає — такт чекає (світ обробляється першим).
		Sim.Stalled = Net.Lockstep.Current is { } lockstep && !lockstep.BeginTick(Tick + 1, this);
		if (Sim.Stalled)
			return;
		// Після наказів ходу (там і зміна швидкості): з цього такту — нова швидкість на всіх пристроях.
		Sim.Step = (float)((double)Speed / Engine.PhysicsTicksPerSecond);
		Tick++;
		if (_hashEvery > 0 && Tick % _hashEvery == 0)
			GD.Print($"[хеш] такт {Tick}, день {Day}: {StateHash():X8} ({PartHashes()})");
		DayTimer += Sim.Delta(delta);
		if (DayTimer >= Balance.DaySeconds)
		{
			DayTimer -= Balance.DaySeconds;
			Day++;
			// Порядок випадкових кидків за добу: коні кожного міста, ліс, погода, далі — настрій і корчми.
			foreach (var colony in _colonies)
				colony.TendHorses();
			Map.DailyTick();
			RollWeather();
			King?.OnDay(Day);
			EmitSignal(SignalName.DayPassed, Day);
		}

		if (_colonies.Exists(c => c.GuildHall is not null))
		{
			RoyalAi.Update(DayFraction);
			King?.Update(Sim.Delta(delta));
		}
		MarkFights();
	}

	/// <summary>Будівлю добудовано чи покращено: обробляє місто її власника (коронні — місто гравця, лише прохідність).</summary>
	public void OnBuildingCompleted(Building building) => (ColonyOf(building.Faction) ?? Local).HandleCompleted(building);

	/// <summary>Стіну, вежу чи браму зруйновано: прибирає місто власника (коронні — місто гравця).</summary>
	public void OnStructureDestroyed(Building building) => (ColonyOf(building.Faction) ?? Local).HandleDestroyed(building);

	/// <summary>
	/// Будівлю взяли силою чи словом: місто колишнього власника її втрачає, нове — здобуває (Корона міста не має:
	/// її будівлі просто переходять, а взяті нею — просто стають коронними). Товари взятого складу (комори, Ратуші,
	/// стайні) дістаються тому, хто взяв; Корона складів не тримає — у неї вони пропадають.
	/// </summary>
	public void OnSiteCaptured(Building site, Team newOwner, bool propaganda)
	{
		bool royalsWereDefeated = RoyalAi.IsDefeated;
		// Знімок — до втрати: місто, що втратило склад, його очищує.
		var loot = site.Goods.Amounts.Where(kv => kv.Value > 0).ToList();
		ColonyOf(site.Faction)?.OnLost(site, newOwner);
		site.SetFaction(newOwner);
		(ColonyOf(newOwner) ?? Local).UpdateBlocking(site);
		ColonyOf(newOwner)?.OnGained(site, propaganda, royalsWereDefeated, loot);
	}

	/// <summary>Кобзар переконав ворожого воїна скласти зброю: радіє місто кобзаря (Корона міста не має).</summary>
	public void OnPersuaded(Team persuaders)
	{
		ColonyOf(persuaders)?.ChangeHappiness(Balance.Military.Happiness.Converted, MoodSource.Propaganda);
		if (persuaders == Teams.Local)
			LocalColony.ShowMessage(Text.Tr("Кобзар переконав жовніра скласти зброю!"));
	}

	/// <summary>
	/// Контрольна сума стану гри (мережева гра): воїни (місце до сантиметра, здоров'я), будівлі (чия, рівень, стан,
	/// поступ, міцність), жителі (місце) і склади міст. Дві копії гри з тими самими наказами мають давати ту саму суму;
	/// інша — копії розійшлися.
	/// </summary>
	public uint StateHash()
	{
		uint hash = 2166136261;
		void Mix(long value)
		{
			unchecked
			{
				hash = (hash ^ (uint)value) * 16777619;
				hash = (hash ^ (uint)(value >> 32)) * 16777619;
			}
		}
		void MixPosition(Vector3 p)
		{
			Mix(Mathf.RoundToInt(p.X * 100));
			Mix(Mathf.RoundToInt(p.Z * 100));
		}
		Mix(Day);
		Mix((long)Weather);
		foreach (var unit in Battlefield.AllUnits)
		{
			Mix((long)unit.Team);
			MixPosition(unit.GlobalPosition);
			Mix(Mathf.RoundToInt(unit.Hp * 10));
		}
		foreach (var building in Buildings)
		{
			Mix((long)building.Faction);
			Mix(building.Level);
			Mix((long)building.State);
			Mix(Mathf.RoundToInt(building.Progress * 1000));
			Mix(Mathf.RoundToInt(building.StructureHp));
		}
		foreach (var colony in _colonies)
		{
			foreach (var townie in colony.Townies)
				MixPosition(townie.GlobalPosition);
			foreach (var townette in colony.Townettes)
				MixPosition(townette.GlobalPosition);
			foreach (var resource in System.Enum.GetValues<ResourceType>())
				Mix(colony.Stock.Get(resource));
			Mix(Mathf.RoundToInt(colony.Happiness * 10));
		}
		return hash;
	}

	/// <summary>Окремі суми частин стану — щоб знайти, що саме розійшлося: воїни, будівлі, жителі, склади.</summary>
	private string PartHashes()
	{
		static uint Fnv(IEnumerable<long> values)
		{
			uint hash = 2166136261;
			foreach (long v in values)
				unchecked { hash = (hash ^ (uint)v) * 16777619; }
			return hash;
		}
		var units = Fnv(Battlefield.AllUnits.SelectMany(u => new long[] { (long)u.Team, Mathf.RoundToInt(u.GlobalPosition.X * 100), Mathf.RoundToInt(u.GlobalPosition.Z * 100), Mathf.RoundToInt(u.Hp * 10) }));
		var buildings = Fnv(Buildings.SelectMany(b => new long[] { (long)b.Faction, b.Level, (long)b.State, Mathf.RoundToInt(b.Progress * 1000), Mathf.RoundToInt(b.StructureHp) }));
		var walkers = Fnv(_colonies.SelectMany(c => c.Townies.Cast<Walker>().Concat(c.Townettes)).SelectMany(t => new long[] { Mathf.RoundToInt(t.GlobalPosition.X * 100), Mathf.RoundToInt(t.GlobalPosition.Z * 100) }));
		var stock = Fnv(_colonies.SelectMany(c => System.Enum.GetValues<ResourceType>().Select(r => (long)c.Stock.Get(r))));
		var perColony = string.Join(" ", _colonies.Select(c => $"{c.Team}:{Fnv(c.Townies.Cast<Walker>().Concat(c.Townettes).SelectMany(t => new long[] { Mathf.RoundToInt(t.GlobalPosition.X * 100), Mathf.RoundToInt(t.GlobalPosition.Z * 100) })):X8}"));
		if (CommandLine.Value("--sim-dump") is { } dump && long.TryParse(dump, out long at) && Tick == at)
		{
			foreach (var c in _colonies)
				foreach (var w in c.Townies.Cast<Walker>().Concat(c.Townettes))
					GD.Print($"[дамп] {c.Team} #{w.SimId} {w.GlobalPosition.X:R},{w.GlobalPosition.Z:R} {w.GlobalPosition.Y:R}");
		}
		return $"воїни {units:X8} ({Battlefield.AllUnits.Count()}), будівлі {buildings:X8}, жителі {walkers:X8} [{perColony}], склади {stock:X8}";
	}

	/// <summary>Нова погода на добу — одна на всю карту. У дні пільги місії (<see cref="GentleDays"/>) — ясно.</summary>
	private void RollWeather()
	{
		// Кидок — завжди: решта випадковостей гри йде тим самим порядком, що й без пільги.
		float roll = GD.Randf();
		Weather = Day <= GentleDays ? Weather.Sunny
			: roll < Balance.Weather.RainChance ? Weather.Rain
			: roll < Balance.Weather.RainChance + Balance.Weather.StormChance ? Weather.Storm
			: Weather.Sunny;
	}

	/// <summary>Над будівлями, біля яких іде бій, — схрещені шаблі, а над незахищеною — смужка облоги.</summary>
	private void MarkFights()
	{
		foreach (var building in Buildings)
		{
			building.InFight = false;
			building.SiegeProgress = 0f;
		}
		foreach (var fight in Battlefield.Fights)
		{
			if (fight.Site is not Building site)
				continue;
			site.InFight = true;
			site.SiegeProgress = fight.SiegeProgress;
			site.SiegeByWord = fight.SiegeByWord;
		}
	}
}
