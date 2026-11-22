using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Battle;

public enum FightOutcome
{
	Ongoing,
	AttackersWon,
	DefendersWon,
}

public sealed record FightRules(
	float ArriveRadius,
	float SiegeSeconds,
	float PropagandaSiegeSeconds,
	float KobzarDamageBonus,
	float KobzarHealthBonus,
	float PersuadeChance,
	float PersuadeInterval,
	float EngageRadius)
{
	public static FightRules From(MilitaryDef military) => new(
		military.ArriveRadius, military.SiegeSeconds, military.PropagandaSiegeSeconds,
		military.KobzarDamageBonus, military.KobzarHealthBonus, military.PersuadeChance, military.PersuadeInterval,
		military.EngageRadius);
}

/// <summary>
/// Бій за одну будівлю. Ті, хто дійшов, розбиваються на пари 1 на 1; зайві чекають (<see cref="AssignTargets"/>).
/// Кобзарі підсилюють своїх воїнів у колі своєї пісні (<see cref="ApplySupport"/>), а без воїнів — переконують ворогів.
/// Поки ціль за стінами, кіннота й козаки тримаються біля гармашів (<see cref="Escort"/>).
/// Коли захисників немає, нападники беруть будівлю облогою.
/// Чайка тут не воїн, а транспорт (Unit.IsWarrior): вона стріляє, але не робить бік «збройним».
/// Update іде щотику фізики, тож без LINQ і нових списків: великий бій не смітить пам'ять.
/// </summary>
public sealed partial class Fight
{
	private const float StallSeconds = 20f;
	private const float IdleSeconds = 45f;
	// Облога: з якою ймовірністю за секунду нападник, що стоїть, іде на нове місце й у якому радіусі від будівлі.
	private const float SiegeStepPerSecond = 0.5f;
	private const float SiegeRadius = 4f;
	/// <summary>Куди стати біля будівлі при вступі в бій: у межах цього радіуса, на місці, де можна стояти.</summary>
	private const float JoinRadius = 3f;
	private const int SpotTries = 8;
	/// <summary>Наскільки ближче до будівлі має підійти хоч один нападник, щоб це рахувалось як рух уперед.</summary>
	private const float ProgressMeters = 0.5f;

	private readonly List<Unit> _attackers = new();
	private readonly List<Unit> _defenders = new();
	// Хто з боку дійшов до будівлі — перевикористовуються щотику.
	private readonly List<Unit> _arrivedAttackers = new();
	private readonly List<Unit> _arrivedDefenders = new();
	private float _siege;
	private float _stalled;
	/// <summary>Найменша відстань нападника до будівлі, відколи всім перекрито дорогу.</summary>
	private float _closest = float.MaxValue;
	private float _idle;
	private float _lastHp;

	public Fight(Node3D site, Team attackerTeam)
	{
		Site = site;
		AttackerTeam = attackerTeam;
	}

	public Node3D Site { get; }
	public Team AttackerTeam { get; }
	public IReadOnlyList<Unit> Attackers => _attackers;
	public IReadOnlyList<Unit> Defenders => _defenders;
	/// <summary>Нападники, далі захисники. Новий перелічувач щоразу: щотакту обходь Attackers і Defenders індексом.</summary>
	public IEnumerable<Unit> All => _attackers.Concat(_defenders);
	/// <summary>0–1, скільки лишилося до захоплення незахищеної будівлі.</summary>
	public float SiegeProgress { get; private set; }
	/// <summary>Облогу ведуть самі кобзарі — беруть словом (швидше).</summary>
	public bool SiegeByWord { get; private set; }
	/// <summary>Бій справді почався: хтось уперше втратив здоров'я (а не лише йдуть до будівлі чи облягають порожню).</summary>
	public bool Engaged { get; private set; }
	/// <summary>Чи йшли на штурм воїни зі зброєю (навіть якщо всі полягли). Чайка не рахується — вона лише везе.</summary>
	public bool HadArmedAttackers { get; private set; }
	/// <summary>
	/// Сполох уже був: поле бою раз на бій, коли вперше з'явились збройні нападники, дивиться, чи є кому
	/// боронити коронну будівлю (<see cref="Military.Battlefield"/>). Зберігається, щоб після завантаження не найняти вдруге.
	/// </summary>
	public bool Alarmed { get; set; }
	/// <summary>Хто з нападників поліг у цьому бою, за видами (для журналу: чи не гине кіннота першою).</summary>
	public Dictionary<string, int> FallenAttackers { get; } = new();

	/// <summary>
	/// Випадкова точка біля будівлі, де воїн може стати. Інакше берегова будівля (рибальня) кличе в річку: шлях туди
	/// «неповний», воїн вважається заблокованим і, стоячи за кілька кроків, не веде облоги — бій висить десятки днів.
	/// Чайці — будь-яка точка: її місце на воді шукає поле бою.
	/// </summary>
	private Vector3 SpotNear(Unit unit, float radius)
	{
		var site = Site.GlobalPosition;
		if (unit.IsNaval)
			return site + SimRandom.Offset(radius);
		for (int i = 0; i < SpotTries; i++)
		{
			var spot = site + SimRandom.Offset(radius);
			if (unit.CanStandAt(spot))
				return spot;
		}
		return site + SimRandom.Offset(radius);
	}

	/// <summary>Стати в бій і йти до місця біля будівлі — випадкового чи заданого (spot: вода, звідки чайка дістане).</summary>
	public void Join(Unit unit, bool asAttacker, Vector3? spot = null)
	{
		if (asAttacker && unit.IsWarrior)
			HadArmedAttackers = true;
		(asAttacker ? _attackers : _defenders).Add(unit);
		unit.Fight = this;
		unit.LastFight = this;
		unit.Target = null;
		unit.TargetSearchWait = 0;
		unit.Escorting = false;
		unit.MarchTo(spot ?? SpotNear(unit, JoinRadius));
	}

	/// <summary>Воїн загинув (кличе поле бою): нападника — у <see cref="FallenAttackers"/>.</summary>
	public void Fallen(Unit unit)
	{
		if (_attackers.Contains(unit))
			FallenAttackers[unit.Stats.TypeId] = FallenAttackers.GetValueOrDefault(unit.Stats.TypeId) + 1;
	}

	public void Leave(Unit unit)
	{
		_attackers.Remove(unit);
		_defenders.Remove(unit);
		unit.Escorting = false;
		if (unit.Fight == this)
			unit.Fight = null;
		// Поза боєм кобзар не підсилює й не грає.
		unit.ClearSupport();
	}

	/// <summary>
	/// Керований гравцем учасник цього бою — перший за порядком учасників. Береться з самого бою, а не з того, кого веде
	/// гравець цього пристрою: у мережевій грі на кожному пристрої «свій» керований інший, а від нього залежить, хто з
	/// ким стає в пару, — і копії гри розходились, щойно хтось брав воїна. Прапорець IsPlayerControlled приходить наказом
	/// і однаковий скрізь.
	/// </summary>
	private Unit? ControlledHere()
	{
		foreach (var unit in _attackers)
		{
			if (unit.IsPlayerControlled && unit.IsAlive)
				return unit;
		}
		foreach (var unit in _defenders)
		{
			if (unit.IsPlayerControlled && unit.IsAlive)
				return unit;
		}
		return null;
	}

	/// <summary>Такт бою; field — усі воїни поля бою (для радіуса сутички: вороги з інших боїв поруч).</summary>
	public FightOutcome Update(float dt, FightRules rules, List<Unit> converted, IReadOnlyList<Unit> field)
	{
		_field = field;
		_engageRadius = rules.EngageRadius;
		_attackers.RemoveAll(Gone);
		_defenders.RemoveAll(Gone);
		if (_attackers.Count == 0)
			return FightOutcome.DefendersWon;
		// Підтримка — і в облозі (вежі б'ють по нападниках), і тим, хто ще йде: коло пісні рахується за місцем, а не за «дійшов».
		ApplySupport(_attackers, rules);
		ApplySupport(_defenders, rules);
		Escort(dt);

		// Нападники застрягли (дорогу перекрито, ламати нічого, битися ні з ким) — відступають. «Застрягли» — це не
		// «стоять»: заблокований воїн раз у кілька секунд шукає шлях знову й іде до найближчої точки, тож рахуємо,
		// чи хтось за StallSeconds підійшов ближче. Довгий обхід до стіни — рух уперед, тупцяння — ні.
		if (IsStuck(dt))
			return FightOutcome.DefendersWon;

		// Страховка від будь-якого іншого глухого кута: ніхто не йде, ніхто не втрачає здоров'я,
		// облоги немає — довго так не буває, тож нападники відступають.
		WatchHealth(dt);
		if (_idle >= IdleSeconds)
			return FightOutcome.DefendersWon;

		var attackers = Arrived(_attackers, rules, _arrivedAttackers);
		var defenders = Arrived(_defenders, rules, _arrivedDefenders);

		if (_defenders.Count == 0)
			return Besiege(attackers, rules, dt);

		_siege = 0;
		SiegeProgress = 0;
		AssignTargets(attackers, defenders, ControlledHere(), dt);
		PersuadeInTurn(attackers, defenders, rules, converted, dt);
		return FightOutcome.Ongoing;
	}

	/// <summary>
	/// Сума здоров'я обох боків за такт: упала — бій справді почався (<see cref="Engaged"/>); не змінилась, ніхто не при
	/// ділі й облоги немає — росте лік спокою (_idle).
	/// </summary>
	private void WatchHealth(float dt)
	{
		float hp = SumHp(_attackers) + SumHp(_defenders);
		bool quiet = !_attackers.Exists(Busy) && !_defenders.Exists(Busy) && Mathf.IsEqualApprox(hp, _lastHp) && SiegeProgress == 0;
		_idle = quiet ? _idle + dt : 0;
		if (hp < _lastHp - 0.01f)
			Engaged = true;
		_lastHp = hp;
	}

	/// <summary>
	/// Захисників немає — облога: ті, хто справді дійшов суходолом, стоять siege_seconds (самі кобзарі —
	/// propaganda_siege_seconds). attackers — ті, хто дійшов (перевикористовуваний список, тут його проріджуємо).
	/// </summary>
	private FightOutcome Besiege(List<Unit> attackers, FightRules rules, float dt)
	{
		// Облогу ведуть лише ті, хто справді дійшов суходолом, а не стоїть під стіною, на воді чи з гармашами за стіною.
		attackers.RemoveAll(u => u.PathBlocked || u.IsNaval || u.Escorting);
		if (attackers.Count == 0)
		{
			_siege = 0;
			SiegeProgress = 0;
			return FightOutcome.Ongoing;
		}
		// Поруч б'ються за іншу будівлю — облягачі кидаються на тамтешніх ворогів; хто б'ється, не облягає.
		// Усі б'ються деінде — облога стоїть (не скидається).
		EngageNeighboursWhileBesieging(attackers, dt);
		if (attackers.RemoveAll(HasLiveTarget) > 0 && attackers.Count == 0)
			return FightOutcome.Ongoing;

		// Будівлю без захисників беруть облогою; самі кобзарі «переконують» мешканців швидше.
		bool propaganda = attackers.TrueForAll(u => u.Role == UnitRole.Kobzar);
		SiegeByWord = propaganda;
		float needed = propaganda ? rules.PropagandaSiegeSeconds : rules.SiegeSeconds;
		_siege += dt;
		SiegeProgress = Mathf.Min(_siege / needed, 1f);
		CircleSite(attackers, propaganda, dt);
		return _siege >= needed ? FightOutcome.AttackersWon : FightOutcome.Ongoing;
	}

	/// <summary>
	/// Облогу видно: нападники не стоять стовпами, а ходять довкола будівлі — хто стоїть, за ~2 с іде на нове місце.
	/// Кидок — лише за того, хто стоїть (порядок кидків — порядок облягачів).
	/// </summary>
	private void CircleSite(List<Unit> besiegers, bool propaganda, float dt)
	{
		foreach (var u in besiegers)
		{
			if (u.IsPlayerControlled)
				continue;
			// Кобзар зі своїми воїнами й тут тримається біля них, а не бродить під стінами.
			if (!propaganda && u.Role == UnitRole.Kobzar)
				KeepNearTroops(u, besiegers, dt);
			else if (!u.IsMarching && GD.Randf() < dt * SiegeStepPerSecond)
				u.MarchTo(SpotNear(u, SiegeRadius));
		}
	}

	private static bool Gone(Unit u) => !GodotObject.IsInstanceValid(u) || !u.IsAlive;

	/// <summary>При ділі: іде, під керуванням гравця чи б'є стіну (довгий пролом — не «нічого не відбувається»).</summary>
	private static bool Busy(Unit u) => u.IsMarching || u.IsPlayerControlled || u.Breaching;

	private static float SumHp(List<Unit> side)
	{
		float hp = 0;
		foreach (var u in side)
			hp += u.Hp;
		return hp;
	}

	/// <summary>
	/// Хто з боку дійшов (у перевикористовуваний список). Чайка «дійшла», коли дістає до будівлі пострілом з води.
	/// Хто відбіг далеко (гнався за керованим гравцем) і тепер без цілі й без дороги, вертається до бою.
	/// </summary>
	private List<Unit> Arrived(List<Unit> side, FightRules rules, List<Unit> arrived)
	{
		arrived.Clear();
		var site = Site.GlobalPosition;
		foreach (var u in side)
		{
			if (u.IsPlayerControlled || FlatDistance(u.GlobalPosition, site) <= rules.ArriveRadius + (u.IsNaval ? u.Stats.Range : 0f))
				arrived.Add(u);
			else if (IsStranded(u))
				Rejoin(u);
		}
		return arrived;
	}

	/// <summary>
	/// Стоїть поза боєм: не йде, цілі немає (чи вже мертва), стіни не ламає і дорогу не перекрито. Кобзар, що грає своїм
	/// воїнам (<see cref="KeepNearTroops"/>), — при ділі, навіть якщо з ними відійшов від будівлі.
	/// </summary>
	private static bool IsStranded(Unit u) =>
		!u.IsMarching && u.StructureTarget is null && !u.PathBlocked && !u.Inspiring && !u.Escorting
		&& !(u.Target is { IsAlive: true } target && GodotObject.IsInstanceValid(target));

	/// <summary>Назад до місця бою, як при вступі (<see cref="Join"/>).</summary>
	private void Rejoin(Unit unit)
	{
		unit.Target = null;
		unit.TargetSearchWait = 0;
		unit.MarchTo(SpotNear(unit, JoinRadius));
	}

	/// <summary>
	/// Усім нападникам перекрито дорогу (супровід гармашів — теж: він чекає пролому), цілей немає, стін ніхто не б'є,
	/// і за StallSeconds ніхто не підійшов ближче до будівлі.
	/// </summary>
	private bool IsStuck(float dt)
	{
		bool blocked = _attackers.TrueForAll(u => !u.IsPlayerControlled && (u.PathBlocked || u.Escorting)
			&& u.Target is null && u.StructureTarget is null && !u.Breaching);
		float closest = float.MaxValue;
		var site = Site.GlobalPosition;
		foreach (var u in _attackers)
			closest = Mathf.Min(closest, FlatDistance(u.GlobalPosition, site));
		if (!blocked || closest < _closest - ProgressMeters)
		{
			_closest = blocked ? closest : float.MaxValue;
			_stalled = 0;
			return false;
		}
		_stalled += dt;
		return _stalled >= StallSeconds;
	}

	/// <summary>
	/// Вершник не дістане шаблею човен; чайка не підпливе до цілі на суходолі ближче за постріл;
	/// характерника під мороком не видно.
	/// </summary>
	private static bool CanAttack(Unit unit, Unit enemy) =>
		!enemy.IsHidden
		&& unit.CanReach(enemy)
		&& !(enemy.IsNaval && unit.Stats.Melee)
		&& (!unit.IsNaval || FlatDistance(unit.GlobalPosition, enemy.GlobalPosition) <= unit.Stats.Range);

	private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
