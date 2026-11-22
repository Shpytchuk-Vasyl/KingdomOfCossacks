using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Audio;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Воїн на полі бою. Під керуванням AI іде маршем до бою і б'ється зі своєю парою (Target);
/// якщо дорогу перекрито стінами — рубає/стріляє стіну. Гармаш першочергово б'є ворожі споруди.
/// Під керуванням гравця рухається з клавіатури й атакує туди, куди вказує миша.
/// </summary>
public partial class Unit : Node3D, IHasSimId, ITickedNode
{
	private const float BodyRadius = 0.4f;
	// Куля вилітає з висоти рук воїна (людина ~0,7 м — див. масштаб unit_view.tscn).
	private const float MuzzleHeight = 0.5f;
	private const float AiStopFraction = 0.85f;
	private const float RepathSeconds = 3f;
	private const float WallSearchRadius = 25f;
	private const float GiveUpChaseSeconds = 3f;
	/// <summary>Запас на розкид кулі: свій ближче за це до лінії вогню — стріляти не можна (шкода своїм).</summary>
	private const float LineOfFireMargin = 0.3f;
	/// <summary>Свої заступають ціль (шкода своїм): через скільки секунд знову пробувати стріляти.</summary>
	private const float BlockedRetrySeconds = 0.3f;

	/// <summary>Порядковий номер (однаковий у кожному запуску — <see cref="SimIds"/>).</summary>
	public long SimId { get; } = SimIds.Next();
	public Team Team { get; private set; }
	/// <summary>Задає <see cref="Setup"/> — до того, як воїн стане в дерево сцени.</summary>
	public UnitStats Stats { get; private set; } = null!;
	public UnitRole Role => Stats.Role;
	public float Hp { get; private set; }
	public Unit? Target { get; set; }
	/// <summary>Резерв без пари: скільки секунд ще не шукати нову ціль (ставить і зменшує бій).</summary>
	public float TargetSearchWait { get; set; }
	/// <summary>Стіна чи вежа, яку юніт зараз руйнує.</summary>
	public IStructure? StructureTarget { get; set; }
	public bool IsPlayerControlled { get; private set; }
	public bool IsAlive => Hp > 0;
	public bool IsNaval => Stats.Domain == UnitDomain.Water;
	/// <summary>
	/// Воїн зі зброєю: козак, гармаш, вершник, жовнір. Чайка — транспорт, як віз: стріляє з гармат,
	/// але воїном не рахується — не робить напад «збройним» (кобзарі з неї беруть будівлю словом),
	/// кобзарі її не підсилюють і не переконують, у лічильниках війська її немає.
	/// </summary>
	public bool IsWarrior => Role == UnitRole.Soldier && !IsNaval;
	public float HitRadius => IsNaval ? 1f : Stats.Melee ? 0.6f : BodyRadius;
	/// <summary>Чайка, на якій цей воїн пливе (IsAboard) або до якої йде сідати чи повертається з десанту.</summary>
	public Unit? Carrier { get; set; }
	/// <summary>Воїн на борту: його немає на полі (не видно, не стріляє, у нього не влучають).</summary>
	public bool IsAboard { get; set; }
	/// <summary>Десант чайки: хто на борту, хто йде до неї і хто б'ється на березі.</summary>
	public List<Unit> Passengers { get; } = new();
	/// <summary>Ім'я чайки («Покрова», «Ластівка»…): дається на верфі, у місії не повторюється. Іншим — порожнє.</summary>
	public string ShipName { get; set; } = "";
	public float ReloadLeft => Mathf.Max(_reload, 0f);
	/// <summary>Будівля, до якої приписаний воїн (табір, корчма, застава). На полігоні — null.</summary>
	public Node3D? Home { get; set; }
	public Fight? Fight { get; set; }
	/// <summary>Останній бій воїна (лишається й після загибелі) — хто з міст бився, тому й радість від перемоги.</summary>
	public Fight? LastFight { get; set; }
	/// <summary>Воїн у колі пісні свого кобзаря: б'є сильніше й тримає більше. Виставляє бій щотику (<see cref="Fight.ApplySupport"/>).</summary>
	public bool Inspired { get; private set; }
	/// <summary>Кобзар, у колі пісні якого зараз є свої воїни: стоїть і грає (виставляє бій щотику).</summary>
	public bool Inspiring { get; set; }
	/// <summary>Підтримка кобзаря: 1 + kobzar_damage_bonus, поки воїн у колі пісні, інакше 1.</summary>
	public float DamageMultiplier { get; private set; } = 1f;
	public float EffectiveDamage => Stats.Damage * DamageMultiplier;
	// Підтримка кобзаря: 1 + kobzar_health_bonus, поки воїн у колі пісні, інакше 1 — на нього ділиться шкода (TakeDamage).
	private float _toughness = 1f;
	public bool IsMarching => _path.Count > 0;
	/// <summary>Дорогу до цілі перекрито (стіни, вода): шлях веде лише якнайближче.</summary>
	public bool PathBlocked { get; private set; }
	/// <summary>
	/// Супровід гармашів: ціль за стінами, а в загоні є гармаші — цей воїн іде з ними трохи попереду й чекає
	/// пролому, а не біжить сам рубати стіну під вежами. Ставить і знімає бій (<see cref="Fight"/>).
	/// </summary>
	public bool Escorting { get; set; }
	/// <summary>Воїн походу короля: коронний, без дому; застави його не рахують, після боїв він іде за край карти.</summary>
	public bool KingsHost { get; set; }
	/// <summary>Стіну проломлено: скільки ще секунд супровід чекає, щоб на штурм добігти разом, а не найшвидшим першим.</summary>
	public float ChargeWait { get; set; }
	/// <summary>Цього такту б'є стіну чи вежу (рубає, стріляє, кидає ядро): для бою — не стоїть без діла.</summary>
	public bool Breaching { get; private set; }

	private IBattlefield _battle = null!;
	private float _reload;
	private readonly Queue<Vector3> _path = new();
	private Vector3? _destination;
	private float _repathTimer;
	// Вороги, до яких цей воїн не зміг дійти (стіна, вода) — бій не ставить їх йому в пару.
	private readonly HashSet<Unit> _unreachable = new();
	private float _chaseBlocked;
	// Крок убік, коли свій заступає лінію вогню (шкода своїм).
	private Vector3 _sidestep;
	private float _sidestepLeft;

	public void Setup(IBattlefield battle, Team team, UnitStats stats)
	{
		_battle = battle;
		Team = team;
		Stats = stats;
		Hp = stats.MaxHp;
		// Щоб AI не стріляли всі одночасно.
		_reload = (float)GD.RandRange(0.0, stats.ReloadTime);
	}

	public bool Removed { get; set; }

	/// <summary>
	/// Такт воїна. Кличе не рушій, а поле бою одним циклом (<see cref="Economy.World"/>, полігон —
	/// <see cref="BattleManager"/>): сотня окремих викликів рушія коштувала б на слабкому телефоні мілісекунди.
	/// </summary>
	public void Tick(double delta)
	{
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled || Removed)
			return;
		if (!IsAlive)
			return;

		float dt = Sim.Delta(delta);
		_reload -= dt;
		TickAbility(dt);
		UpdateBar();
		if (IsPlayerControlled)
			ProcessPlayer(dt);
		else
			ProcessAi(dt);
		// Ходять по клітинках, а стоять на землі: на горбі — вище. Чайка — на воді.
		// Хто йде сходнями чайки, ступає по палубі. Ставимо лише зміну: кожне присвоєння позиції рушій розсилає всім
		// частинам моделі (кістяк, меші, смужка), а воїн, що стоїть, щотакту ставив би ту саму висоту.
		if (!IsNaval)
		{
			var at = GlobalPosition;
			float y = DeckFloor(_battle.GroundHeight(at));
			if (y != at.Y)
				GlobalPosition = at with { Y = y };
		}
	}

	public void MarchTo(Vector3 destination)
	{
		// Чайка біля берега стоїть, поки йдуть сходні: бій її не кличе (Battlefield сам знімає швартування).
		if (Berthing)
			return;
		_destination = destination;
		StructureTarget = null;
		_unreachable.Clear();
		Repath();
	}

	public bool CanReach(Unit enemy) => !_unreachable.Contains(enemy);

	/// <summary>Чи може цей воїн стати в точці (суходіл без будівель для пішого, вода для чайки).</summary>
	public bool CanStandAt(Vector3 position) => _battle.CanStand(this, position);

	public void StopMarching()
	{
		_path.Clear();
		_destination = null;
	}

	public void SetPlayerControlled(bool value)
	{
		IsPlayerControlled = value;
		_view.Selected = value;
		UpdateBar();
		ShowAim(false, Vector3.Forward, 0);
		// Клік, яким гравець узяв юніта, не повинен одразу стати пострілом.
		if (value)
		{
			StopMarching();
			_reload = Mathf.Max(_reload, 0.3f);
		}
	}

	/// <summary>
	/// Підтримка кобзаря (виставляє бій, <see cref="Fight.ApplySupport"/>): у колі пісні — шкода × (1 + damageBonus)
	/// і здоров'я «+ healthBonus»; поза ним — як завжди.
	/// </summary>
	public void SetSupport(bool inspired, float damageBonus, float healthBonus)
	{
		Inspired = inspired;
		DamageMultiplier = inspired ? 1f + damageBonus : 1f;
		_toughness = inspired ? 1f + Mathf.Max(healthBonus, 0f) : 1f;
	}

	/// <summary>Поза боєм — ні підтримки кобзаря, ні пісні.</summary>
	public void ClearSupport()
	{
		SetSupport(false, 0f, 0f);
		Inspiring = false;
	}

	/// <summary>
	/// Влучання в бою: куля, ядро, шабля, вежа. «+X % здоров'я» від кобзаря — не більший MaxHp, а менша шкода: поки воїн
	/// у колі пісні, влучання ділиться на 1 + kobzar_health_bonus. Для бою це те саме, що на X % більше здоров'я, але
	/// Hp лишається звичайним числом до MaxHp: кобзар відійшов чи загинув — нічого не віднімати й не обрізати,
	/// смужка, лікування, збереження й хеш мережевої гри не змінюються, а сам множник бій виставляє щотику фізики
	/// (детерміновано, однаково в кожній копії мережевої гри).
	/// </summary>
	public void TakeDamage(float amount) => LoseHp(amount / _toughness);

	/// <summary>Втрата здоров'я як є, без підтримки кобзаря: потонув разом із чайкою, поранений зі збереження.</summary>
	public void LoseHp(float amount)
	{
		if (!IsAlive)
			return;

		Hp -= amount;
		UpdateBar();
		if (!IsAlive)
		{
			_battle.OnUnitDied(this, killed: true);
			_view.Die();
			SimNode.Remove(this);
		}
	}

	/// <summary>Юніт покидає поле без бою (наприклад, його переконав кобзар).</summary>
	public void Withdraw()
	{
		Hp = 0;
		_battle.OnUnitDied(this, killed: false);
		SimNode.Remove(this);
	}

	public float DamageAgainst(Unit target) => EffectiveDamage * Stats.BonusAgainst(target.Stats);

	/// <summary>Рух напряму (у бою чи під керуванням гравця): крізь стіни й воду не пускає.</summary>
	private bool Move(Vector3 direction, float dt)
	{
		if (Stepped(GlobalPosition, direction, dt) is not { } next)
			return false;
		GlobalPosition = next;
		return true;
	}

	/// <summary>Куди воїн ступить з from за такт; null — туди не можна (стіна, вода). Лише рахує, нічого не міняє.</summary>
	private Vector3? Stepped(Vector3 from, Vector3 direction, float dt)
	{
		var next = from + direction * Stats.MoveSpeed * dt;
		// Якщо юніт уже стоїть у непрохідній клітинці — дозволяємо вибратися.
		return !_battle.CanStand(this, next) && _battle.CanStand(this, from) ? null : next;
	}

	/// <summary>
	/// Рух гравця: уперся в берег чи стіну навскіс — ковзає вздовж неї (лишається та частина руху, що вздовж),
	/// а не стає як укопаний (інакше чайка чіпляється за кожен виступ берега).
	/// </summary>
	private void Slide(Vector3 direction, float dt)
	{
		if (Slid(GlobalPosition, direction, dt) is { } next)
			GlobalPosition = next;
	}

	/// <summary>Куди воїн ковзне з from за такт (<see cref="Slide"/>); null — нікуди. Лише рахує, нічого не міняє.</summary>
	private Vector3? Slid(Vector3 from, Vector3 direction, float dt)
	{
		if (Stepped(from, direction, dt) is { } next)
			return next;
		float speed = direction.Length();
		var alongX = new Vector3(direction.X, 0, 0);
		var alongZ = new Vector3(0, 0, direction.Z);
		// Спершу — та вісь, уздовж якої гравець тягне сильніше.
		var (first, second) = Mathf.Abs(direction.X) >= Mathf.Abs(direction.Z) ? (alongX, alongZ) : (alongZ, alongX);
		foreach (var axis in new[] { first, second })
		{
			if (axis.LengthSquared() > 0.0001f && Stepped(from, axis.Normalized() * speed, dt) is { } along)
				return along;
		}
		return null;
	}

	private void Shoot(Vector3 direction)
	{
		StartReload();
		AudioManager.Play(Sound.Musket, GlobalPosition);
		var muzzle = GlobalPosition + Vector3.Up * (IsNaval ? 0.6f : MuzzleHeight) + direction * 0.5f;
		// Залп: кілька куль віялом (у чайки — гармати по борту).
		for (int i = 0; i < Stats.Volley; i++)
		{
			float fan = Stats.Volley == 1 ? 0f : Mathf.Lerp(-3f, 3f, (float)i / (Stats.Volley - 1));
			_battle.SpawnBullet(this, muzzle, DetMath.RotatedY(direction, Mathf.DegToRad(fan)));
		}
	}

	/// <summary>
	/// Куди повернутий воїн (кут навколо Y, уперед моделі — +Z). Своє поле, а не Rotation вузла: Godot після кожного
	/// GlobalPosition = … перераховує Rotation з матриці повороту системним sin/cos/atan2, а вони на різних телефонах
	/// дають різні останні знаки — і в мережевій грі копії боїв розходяться. Rotation лише показує цей кут.
	/// </summary>
	public float Yaw
	{
		get => _yaw;
		set
		{
			// Той самий кут — рушію нічого не кажемо: поворот, як і позицію, він розсилає всім частинам моделі.
			if (value == _yaw)
				return;
			_yaw = value;
			Rotation = new Vector3(0, value, 0);
		}
	}

	private float _yaw;

	/// <summary>Куди дивиться воїн (у площині землі): уперед моделі — +Z.</summary>
	public Vector3 Facing => DetMath.Forward(Yaw);

	/// <summary>Звідки вилітає ядро: з дула гармати, що стоїть перед гармашем (~1 м), а в чайки — з борту.</summary>
	public Vector3 ShellOrigin => IsNaval
		? GlobalPosition + Vector3.Up * 0.6f
		: GlobalPosition + Facing * 0.9f + Vector3.Up * 0.35f;

	private void Face(Vector3 direction) => Yaw = DetMath.Atan2(direction.X, direction.Z);

	/// <summary>Наскільки повернути, щоб дивитися в цей бік: від −π до π.</summary>
	private float TurnTo(Vector3 direction) => Mathf.Wrap(DetMath.Atan2(direction.X, direction.Z) - Yaw, -Mathf.Pi, Mathf.Pi);

	/// <summary>Поворот до напрямку: миттєвий, а в гармаша — не швидше за TurnSpeed °/с (гармату крутять).</summary>
	private void TurnTowards(Vector3 direction, float dt)
	{
		if (Stats.TurnSpeed <= 0f)
		{
			Face(direction);
			return;
		}
		float step = Mathf.DegToRad(Stats.TurnSpeed) * dt;
		Yaw += Mathf.Clamp(TurnTo(direction), -step, step);
	}

	/// <summary>Чи можна бити в цей бік: гармаш стріляє лише в межах ±AimArc від того, куди дивиться гармата.</summary>
	private bool IsAimed(Vector3 direction) =>
		Stats.AimArc <= 0f || Mathf.Abs(TurnTo(direction)) <= Mathf.DegToRad(Stats.AimArc);

	/// <summary>Напрямок, притиснутий до дуги гармати (без дуги — той самий).</summary>
	private Vector3 ClampToArc(Vector3 direction)
	{
		if (Stats.AimArc <= 0f)
			return direction;
		float arc = Mathf.DegToRad(Stats.AimArc);
		return DetMath.Forward(Yaw + Mathf.Clamp(TurnTo(direction), -arc, arc));
	}

	/// <summary>Стіну зламали, браму відчинили чи збудували: до кого не було дороги, знову може стати ціллю.</summary>
	public void ForgetUnreachable() => _unreachable.Clear();

	private float FlatDistance(Vector3 point) => Flat(point - GlobalPosition).Length();

	private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);
}
