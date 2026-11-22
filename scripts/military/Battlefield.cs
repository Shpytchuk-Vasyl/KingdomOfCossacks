using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Camera;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Net;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Бойовий шар світу: усі воїни на карті (міст, суперників і Корони), бої за будівлі, вежі, що стріляють самі, чайки.
/// Лише симуляція — однакова на всіх пристроях мережевої гри. Керування воїном на цьому пристрої (ввід, камера, перша
/// особа, кнопки) — у дочірньому <see cref="LocalControl"/>. Що з бою випливає для міст, вирішують ті, хто слухає сигнали.
/// </summary>
public partial class Battlefield : Node3D, IBattlefield
{
	/// <summary>Воїн загинув (killed = true) чи покинув поле без бою (переконав кобзар, повернувся на чайку).</summary>
	[Signal] public delegate void UnitDiedEventHandler(Unit unit, bool killed);
	/// <summary>Нападники взяли будівлю: newOwner — їхня сторона; propaganda — самими кобзарями (чайка не рахується).</summary>
	[Signal] public delegate void SiteCapturedEventHandler(Building site, Team newOwner, bool propaganda);
	/// <summary>Напад на будівлю відбито; attackers — сторона, що нападала.</summary>
	[Signal] public delegate void AttackRepelledEventHandler(Building site, Team attackers);
	/// <summary>Біля будівлі почали битися (перше влучання) — сповіщення «Бій!» з кнопками «Показати бій» і «Керувати».</summary>
	[Signal] public delegate void FightEngagedEventHandler(Building site);
	/// <summary>
	/// Кобзар переконав ворожого воїна скласти зброю (той уже покинув поле — <see cref="UnitDied"/> з killed = false);
	/// persuaders — сторона кобзаря.
	/// </summary>
	[Signal] public delegate void PersuadedEventHandler(Team persuaders);

	/// <summary>
	/// Сама на захист чайка стає, лише коли допливе ближче за цю частку дальності пострілу від будівлі. Інакше вона
	/// стоїть на далекій воді й нікого не дістає, а шабля не дістає її: бій висить, і будівлю не беруть.
	/// </summary>
	private const float DefendReachFraction = 0.9f;

	private Colony _colony = null!;
	private FightRules _rules = null!;
	private readonly List<Unit> _units = new();
	private readonly List<Fight> _fights = new();
	// Перевикористовувані списки для покадрових циклів (бій може закінчитися посеред обходу).
	private readonly List<Fight> _fightsNow = new();

	private readonly List<Unit> _converted = new();
	/// <summary>Бої, про початок яких уже сповіщено.</summary>
	private readonly HashSet<Fight> _engaged = new();

	/// <summary>Заміри боїв для логу «[бій]»: коли почався, коли вперше хтось утратив здоров'я.</summary>
	private readonly Dictionary<Fight, FightClock> _clocks = new();
	/// <summary>Ігровий час поля бою (з урахуванням швидкості гри).</summary>
	private float _clock;

	private sealed class FightClock
	{
		public float Started;
		public float? FirstHit;
		/// <summary>Від першого влучання до миті, коли один бік зник.</summary>
		public float? Skirmish;
		public float LastHp;
		public int MostAttackers;
		public int MostDefenders;
	}

	/// <summary>Камера цього пристрою — для IBattlefield (приціл, точка під мишею); симуляція на неї не дивиться.</summary>
	public StrategyCamera Camera { get; private set; } = null!;
	/// <summary>Місто гравця на цьому пристрої — йому повідомлення (у мережевій грі — не обов'язково місто зі сцени).</summary>
	private Colony LocalCity => _colony.World.LocalColony;
	public IReadOnlyList<Unit> Units => _units;
	public IReadOnlyList<Fight> Fights => _fights;
	/// <summary>Усі будівлі (і зруйновані — хто бере, перевіряє IsStanding): список, а не фільтр, щоб кулі не смітили.</summary>
	public IReadOnlyList<IStructure> Structures => _colony.Buildings;
	public bool FriendlyFire => _colony.Rules.FriendlyFire;
	/// <summary>Скільки разів наші чайки висаджували десант (для цілей і тестових карт).</summary>
	public int CossackLandings { get; private set; }

	public void Setup(Colony colony)
	{
		_colony = colony;
		Camera = colony.Camera;
		_rules = FightRules.From(colony.Balance.Military);

		LocalControl = new LocalControl();
		LocalControl.Setup(this, colony);
		AddChild(LocalControl);
	}

	public override void _PhysicsProcess(double delta)
	{
		// Що робить гравець з керованим воїном — читаємо й тоді, коли симуляція чекає ходу.
		LocalControl.SampleInput();
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled)
			return;
		float dt = Sim.Delta(delta);
		_clock += dt;
		_fightsNow.Clear();
		_fightsNow.AddRange(_fights);
		foreach (var fight in _fightsNow)
		{
			if (!fight.Alarmed && fight.HadArmedAttackers)
				SoundAlarm(fight);
			_converted.Clear();
			var outcome = fight.Update(dt, _rules, _converted, _units);
			Measure(fight);
			if (fight.Engaged && outcome == FightOutcome.Ongoing && _engaged.Add(fight))
				EmitSignal(SignalName.FightEngaged, (Building)fight.Site);
			foreach (var unit in _converted)
			{
				if (!IsInstanceValid(unit) || !unit.IsAlive)
					continue;
				// Кобзар — на боці, проти якого воював переконаний.
				var persuaders = unit.Team == fight.AttackerTeam ? (fight.Site as Building)?.Faction ?? Team.Royals : fight.AttackerTeam;
				unit.Withdraw();
				EmitSignal(SignalName.Persuaded, (int)persuaders);
			}

			if (outcome != FightOutcome.Ongoing)
				EndFight(fight, outcome);
		}

		FireTowers(dt);
		UpdateVoyages(dt);
		UpdateMoorings(dt);
		SpreadChaikas(dt);
	}

	// ── Воїни ──────────────────────────────────────────────────────────────────

	public Unit SpawnUnit(Team team, string unitId, Building home)
	{
		var military = _colony.Balance.Military;
		var def = military.Units[unitId];
		float strength = 100f;
		if (def.Role != UnitRole.Kobzar)
		{
			var table = team == Team.Royals ? military.RoyalStrength : military.CossackStrength;
			strength = table[Mathf.Clamp(home.Level, 1, table.Count) - 1];
		}

		var stats = def.ToStats(unitId, strength);
		var position = home.GlobalPosition + SimRandom.Offset(2.5f);
		if (stats.Domain == UnitDomain.Water)
		{
			// Чайка спускається на воду біля верфі — на вільну клітинку, не на іншу чайку.
			var map = _colony.Map;
			var launch = map.WorldToTile(home.GlobalPosition);
			if ((FreeWaterTile(launch, LaunchTiles) ?? map.NearestWater(launch, LaunchTiles)) is { } water)
				position = map.TileCenter(water);
			// Кожна чайка — зі своїм ім'ям (до Spawn: нова ще не серед зайнятих).
			string name = NextChaikaName(team);
			var chaika = Spawn(team, stats, home, position);
			chaika.ShipName = name;
			return chaika;
		}
		return Spawn(team, stats, home, position);
	}

	/// <summary>Воїн без дому в точці (похід короля); сила — базова (100 %).</summary>
	public Unit SpawnAt(Team team, string unitId, Vector3 position) =>
		Spawn(team, _colony.Balance.Military.Units[unitId].ToStats(unitId, 100f), null, position);

	private Unit Spawn(Team team, UnitStats stats, Node3D? home, Vector3 position)
	{
		var unit = new Unit { Home = home };
		unit.Setup(this, team, stats);
		unit.Position = position;
		AddChild(unit);
		_units.Add(unit);
		return unit;
	}

	public int CountHomed(Building home) => AllUnits.Count(u => u.Home == home);

	/// <summary>Воїни, що не в бою, не під керуванням гравця й не в рейсі чайки (можуть повертатися додому).</summary>
	public IEnumerable<Unit> Available(Team team) =>
		_units.Where(u => u.Team == team && u.Fight is null && !u.IsPlayerControlled && !OnVoyage(u));

	public IEnumerable<Unit> Available(Team team, string typeId) =>
		Available(team).Where(u => u.Stats.TypeId == typeId);

	public Fight? FightAt(Node3D site) => _fights.FirstOrDefault(f => f.Site == site);

	/// <summary>Бій, де б'ються воїни цієї сторони: спершу той, де вже стріляють, далі — де їх більше. Для смужки «Бій!».</summary>
	public Fight? FightOf(Team team) => _fights
		.Where(f => f.All.Any(u => u.Team == team))
		.OrderByDescending(f => f.Engaged)
		.ThenByDescending(f => f.All.Count(u => u.Team == team))
		.FirstOrDefault();

	/// <summary>
	/// Гравець відправляє загін на будівлю: на чужу — атакувати, на свою — захищати (якщо там іде бій).
	/// counts: скільки вільних воїнів кожного типу (чайки за типом "chaika" — найближчі, для автотестів), кожен тип
	/// раз; у цьому порядку воїни й стають у бій (і кидають, куди стати), тож це список, а не словник.
	/// chaikas — саме ці чайки (рядки чайок у панелі нападу). Чайка везе тих, хто на ній сидить, і висаджує
	/// біля цілі; посаджені, що ще не сіли, ідуть пішки. Порожня чайка лише стріляє з води.
	/// </summary>
	public bool Dispatch(Building target, Team team, IReadOnlyList<(string TypeId, int Count)> counts, IEnumerable<Unit>? chaikas = null)
	{
		// Пояснення «чому ні» — лише гравцеві на цьому пристрої, а не за накази штучного суперника.
		void Tell(string text)
		{
			if (team == Teams.Local)
				LocalCity.ShowMessage(text);
		}
		// Мережева гра: напад віддається наказом — рушать усі пристрої разом.
		if (Lockstep.ShouldSend(team))
		{
			Lockstep.Send(new DispatchCommand(team, target.Tile, counts.ToArray(), chaikas?.Select(c => c.SimId).ToArray() ?? System.Array.Empty<long>()));
			return true;
		}

		if (target.IsStructure)
		{
			Tell(Text.Tr("Стіни й вежі не захоплюють — їх руйнують гармаші. Атакуйте будівлю за ними"));
			return false;
		}

		bool attack = target.Faction != team;
		var fight = FightAt(target);
		if (!attack && fight is null)
		{
			Tell(Text.Tr("Тут немає бою"));
			return false;
		}

		var picked = counts.SelectMany(c => Available(team, c.TypeId).OrderBy(u => DistanceTo(u, target)).Take(c.Count)).ToList();
		if (chaikas is not null)
			picked.AddRange(chaikas.Where(c => IsInstanceValid(c) && c.IsAlive && c.Team == team && Available(team).Contains(c) && !picked.Contains(c)));

		// Чайки з десантом пливуть висаджувати його; без десанту — лише стріляти, якщо дістануть з води.
		int sent = 0;
		bool told = false;
		foreach (var chaika in picked.Where(u => u.IsNaval && u.Passengers.Count > 0).ToList())
		{
			// Хто ще йшов сідати — іде в бій пішки: не встиг сісти — пішки.
			sent += WalkersJoin(chaika, target);
			if (!chaika.Passengers.Exists(u => u.IsAboard))
			{
				// Порожня (усі пішли пішки) — пливе стріляти, як проста чайка: сходні прибрано.
				RemoveVoyage(chaika);
				Unmoor(chaika);
				continue;
			}
			picked.Remove(chaika);
			if (SendWithLanding(chaika, target, attack))
				sent++;
			else
				told = true;
		}
		if (picked.RemoveAll(u => u.IsNaval && !CanSailTo(u, target, SailSnapTiles(u))) > 0)
		{
			Tell(Text.Tr("Чайки туди не допливуть — поруч немає води"));
			told = true;
		}
		// Ціль за річкою: пішки не дійти — стояли б на березі. Туди — лише десантом із чайок.
		if (picked.RemoveAll(u => !u.IsNaval && !_colony.Map.SameLand(u.GlobalPosition, target.GlobalPosition)) > 0)
		{
			Tell(Text.Tr("Пішки туди не дійти — лише чайкою з десантом"));
			told = true;
		}
		if (picked.Count == 0 && sent == 0)
		{
			if (!told)
				Tell(Text.Tr("Немає вільних воїнів"));
			return false;
		}

		if (picked.Count > 0)
		{
			fight = FightAt(target) ?? StartFight(target, team);
			foreach (var unit in picked)
				fight.Join(unit, asAttacker: attack);
		}
		return true;
	}

	/// <summary>Бій зі збереження: ті самі нападники й захисники, облога — заново; сполох — якщо вже був, то вдруге не буде.</summary>
	public void RestoreFight(Building site, Team attackerTeam, IEnumerable<Unit> attackers, IEnumerable<Unit> defenders, bool alarmed)
	{
		var fight = new Fight(site, attackerTeam) { Alarmed = alarmed };
		_fights.Add(fight);
		foreach (var unit in attackers)
			fight.Join(unit, asAttacker: true);
		foreach (var unit in defenders)
			fight.Join(unit, asAttacker: false);
	}

	/// <summary>Лічильник висадок зі збереження.</summary>
	public void RestoreLandings(int count) => CossackLandings = count;

	/// <summary>Напад без участі гравця (королівська хвиля).</summary>
	public void Attack(Building target, Team team, IEnumerable<Unit> attackers)
	{
		var fight = FightAt(target) ?? StartFight(target, team);
		foreach (var unit in attackers)
			fight.Join(unit, asAttacker: true);
	}

	// ── IBattlefield ───────────────────────────────────────────────────────────

	public void SpawnBullet(Unit shooter, Vector3 position, Vector3 direction) => Bullet.Fire(this, shooter, position, direction);

	public void SpawnShell(Unit shooter, Vector3 target) => Shell.Fire(this, shooter, target);

	/// <summary>
	/// Стіну зламали, браму збудували чи захопили — дороги інші: усі воїни забувають, до кого «не дійти»,
	/// і залога за розбитою стіною знову бере нападників у пару.
	/// </summary>
	public void PathsChanged()
	{
		foreach (var unit in _units)
			unit.ForgetUnreachable();
	}

	public void OnUnitDied(Unit unit, bool killed)
	{
		_units.Remove(unit);
		_aboard.Remove(unit);
		Release(unit);
		if (unit.Passengers.Count > 0 || VoyageOf(unit) is not null)
			Shipwreck(unit);
		foreach (var other in _units.Where(u => u.Target == unit))
			other.Target = null;
		if (killed)
			unit.Fight?.Fallen(unit);
		unit.Fight?.Leave(unit);

		LocalControl.OnControlLost(unit);

		EmitSignal(SignalName.UnitDied, unit, killed);
	}

	public bool TryGetMouseGroundPoint(out Vector3 point)
	{
		var mouse = GetViewport().GetMousePosition();
		return _colony.Map.RayToGround(Camera.ProjectRayOrigin(mouse), Camera.ProjectRayNormal(mouse), out point);
	}

	public float GroundHeight(Vector3 position) => _colony.Map.HeightAt(position);

	public Vector3? RayToGround(Vector3 from, Vector3 direction) =>
		_colony.Map.RayToGround(from, direction, out var point) ? point : null;

	public List<Vector3> FindPath(Unit walker, Vector3 to, out bool complete) =>
		walker.IsNaval
			? _colony.Map.FindWaterPath(walker.GlobalPosition, to, SailSnapTiles(walker), out complete)
			: _colony.Map.FindPath(walker.GlobalPosition, to, walker.Team, out complete);

	public bool CanStand(Unit unit, Vector3 position)
	{
		var tile = _colony.Map.WorldToTile(position);
		return unit.IsNaval ? _colony.Map.IsSwimmable(tile) : _colony.Map.IsPassable(tile, unit.Team);
	}

	// ── Внутрішнє ──────────────────────────────────────────────────────────────

	/// <summary>
	/// Як далеко від цілі чайка може стати на воді: без десанту — щоб дістати її пострілом,
	/// з десантом на борту — до landing_reach (висадить його на березі).
	/// </summary>
	private int SailSnapTiles(Unit chaika) => chaika.Passengers.Exists(u => u.IsAboard)
		? LandingReachTiles
		: Mathf.CeilToInt((_rules.ArriveRadius + chaika.Stats.Range) * 0.8f / _colony.Map.TileSize);

	private bool CanSailTo(Unit chaika, Node3D target, int snapTiles)
	{
		_colony.Map.FindWaterPath(chaika.GlobalPosition, target.GlobalPosition, snapTiles, out bool complete);
		return complete;
	}

	/// <summary>
	/// Вода, з якої чайка сама боронить будівлю: не далі DefendReachFraction дальності пострілу від неї, і чайка туди
	/// допливе. null — не боронить.
	/// </summary>
	private Vector3? DefenceSpot(Unit chaika, Node3D site)
	{
		float reach = chaika.Stats.Range * DefendReachFraction;
		var path = _colony.Map.FindWaterPath(chaika.GlobalPosition, site.GlobalPosition,
			Mathf.CeilToInt(reach / _colony.Map.TileSize), out bool complete);
		return complete && path.Count > 0 && FlatDistance(path[^1], site.GlobalPosition) <= reach ? path[^1] : null;
	}

	private Fight StartFight(Building site, Team attackerTeam)
	{
		var fight = new Fight(site, attackerTeam);
		_fights.Add(fight);

		// Вільні воїни господаря будівлі, приписані неподалік, самі стають на захист. Чайка — лише якщо стане на воді,
		// звідки дістане нападників біля будівлі (DefenceSpot), і пливе саме туди.
		var radius = _colony.Balance.Military.DefenseRadius;
		var defenders = Available(site.Faction)
			.Where(u => u.Home is not null && u.Home.GlobalPosition.DistanceTo(site.GlobalPosition) <= radius)
			.ToList();
		foreach (var unit in defenders)
		{
			if (!unit.IsNaval)
				fight.Join(unit, asAttacker: false);
			else if (DefenceSpot(unit, site) is { } water)
				fight.Join(unit, asAttacker: false, water);
		}
		return fight;
	}

	/// <summary>
	/// Сполох: у бій уперше прийшли збройні нападники. Якщо будівля коронна, а захисників немає (залога полягла
	/// в попередньому бою чи пішла в похід), застава поруч одразу наймає воїнів, і вони стають на захист. Так один
	/// виграний бій не віддає гравцеві весь табір. Раз на бій: кого вбили вже в цьому бою, того не замінюють. Самі кобзарі
	/// сполоху не здіймають — слово бере порожні будівлі (на цьому стоїть місія «Біла Церква»).
	/// </summary>
	private void SoundAlarm(Fight fight)
	{
		fight.Alarmed = true;
		if (fight.Defenders.Count > 0 || fight.Site is not Building { Faction: Team.Royals } site)
			return;
		var hired = _colony.RoyalAi.CallToArms(site);
		foreach (var unit in hired)
			fight.Join(unit, asAttacker: false);
		if (hired.Count > 0 && fight.AttackerTeam == Teams.Local)
		{
			var names = hired.GroupBy(u => u.Stats.Name).Select(g => $"{g.Key} ×{g.Count()}");
			LocalCity.ShowMessage(Text.Tr("Корона б'є на сполох! Найнято захисників: {0}", string.Join(", ", names)), 5f);
		}
	}

	/// <summary>Заміри для логу: перше влучання (сума здоров'я впала) і найбільше учасників з кожного боку.</summary>
	private void Measure(Fight fight)
	{
		if (!_clocks.TryGetValue(fight, out var clock))
			_clocks[fight] = clock = new FightClock { Started = _clock };
		// Щотакту: обидва боки індексом, без перелічувача fight.All.
		float hp = AddHp(AddHp(0, fight.Attackers), fight.Defenders);
		if (clock.FirstHit is null && hp < clock.LastHp - 0.01f)
			clock.FirstHit = _clock;
		// Перестрілка скінчилась: один бік зник (далі — облога або відступ).
		if (clock.FirstHit is not null && clock.Skirmish is null && (fight.Attackers.Count == 0 || fight.Defenders.Count == 0))
			clock.Skirmish = _clock - clock.FirstHit;
		clock.LastHp = hp;
		clock.MostAttackers = Mathf.Max(clock.MostAttackers, fight.Attackers.Count);
		clock.MostDefenders = Mathf.Max(clock.MostDefenders, fight.Defenders.Count);
	}

	/// <summary>hp плюс здоров'я кожного з side, чий вузол ще не звільнено, — по черзі.</summary>
	private static float AddHp(float hp, IReadOnlyList<Unit> side)
	{
		for (int i = 0; i < side.Count; i++)
		{
			if (IsInstanceValid(side[i]))
				hp += side[i].Hp;
		}
		return hp;
	}

	/// <summary>Рядок «[бій]» у лог: скільки тривав бій від початку і від першого влучання до кінця (заміри темпу).</summary>
	private void LogFight(Fight fight, FightOutcome outcome, Building site, int survivors)
	{
		if (!_clocks.Remove(fight, out var clock))
			return;
		float total = _clock - clock.Started;
		float? skirmish = clock.Skirmish ?? (_clock - clock.FirstHit);
		string hit = skirmish is { } seconds ? $"{seconds:0.0} с" : "без пострілу";
		string fallen = fight.FallenAttackers.Count == 0 ? ""
			: $"; з нападників полягли: {string.Join(", ", fight.FallenAttackers.OrderBy(kv => kv.Key, System.StringComparer.Ordinal).Select(kv => $"{kv.Key} {kv.Value}"))}";
		GD.Print($"[бій] «{site.LevelDef.Name}»: {(outcome == FightOutcome.AttackersWon ? "взяли" : "відбили")} за {total:0.0} с, "
			+ $"перестрілка {hit}; нападників до {clock.MostAttackers}, захисників до {clock.MostDefenders}, вижило {survivors}{fallen}");
	}

	private void EndFight(Fight fight, FightOutcome outcome)
	{
		_fights.Remove(fight);
		_engaged.Remove(fight);
		var site = (Building)fight.Site;
		var survivors = fight.All.Where(u => IsInstanceValid(u) && u.IsAlive).ToList();
		bool attackersWon = outcome == FightOutcome.AttackersWon;
		// Перемога словом — лише коли будівлю взяли самі кобзарі, без воїнів зі зброєю. Чайка, що привезла
		// кобзарів і стріляла з води, — транспорт, а не воїн (Unit.IsWarrior), тож словом береться й так.
		bool propaganda = attackersWon && !fight.HadArmedAttackers;
		LogFight(fight, outcome, site, survivors.Count);

		foreach (var unit in survivors)
		{
			fight.Leave(unit);
			unit.Target = null;
			unit.StructureTarget = null;
			LocalControl.OnFightEnded(unit);
			// Чайка-перевізник чекає свій десант, десант іде до неї; решта — додому.
			if (OnVoyageFightEnded(unit) || ReturnToBoat(unit))
				continue;
			GoHome(unit);
		}

		if (attackersWon)
			EmitSignal(SignalName.SiteCaptured, site, (int)fight.AttackerTeam, propaganda);
		else
			EmitSignal(SignalName.AttackRepelled, site, (int)fight.AttackerTeam);
	}

	private static float DistanceTo(Node3D a, Node3D b) => a.GlobalPosition.DistanceTo(b.GlobalPosition);
}
