using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Супровід гармашів: поки ціль за стінами, кіннота, козаки, характерники й кобзар тримаються біля гармаша, що
/// найближче до цілі, і чекають пролому, а потім ідуть на штурм разом.
/// </summary>
public sealed partial class Fight
{
	/// <summary>Раз на стільки секунд супровід гармашів дивиться, де йому стати (шлях щотику шукати дорого).</summary>
	private const float EscortSeconds = 0.5f;
	/// <summary>На скільки метрів попереду гармаша (у бік цілі) стає супровід.</summary>
	private const float EscortLead = 2f;
	/// <summary>Відстань між воїнами супроводу, м: п'ятеро в ряд упоперек, далі — наступний ряд трохи позаду.</summary>
	private const float EscortSpacing = 1.2f;
	private const int EscortRow = 5;
	/// <summary>Супровід стоїть, поки до свого місця ближче за це, м; далі — підходить.</summary>
	private const float EscortSlack = 1f;
	/// <summary>Ворог ближче за це до гармаша — супровід кидається на нього.</summary>
	private const float GuardRadius = 7f;
	/// <summary>Наскільки далі за межу пострілу вежі чи стрільця тримається супровід, м.</summary>
	private const float TowerMargin = 0.5f;
	/// <summary>Найдовше, скільки швидкий воїн супроводу чекає повільніших перед штурмом, с.</summary>
	private const float MaxChargeWait = 6f;

	private float _escortWait;
	/// <summary>--no-escort: без супроводу гармашів, кожен іде до будівлі сам (порівняти втрати).</summary>
	private static readonly bool EscortOff = CommandLine.Has("--no-escort");
	/// <summary>Супровід зараз чекає пролому (для журналу: «чекають» і «на штурм» — по разу).</summary>
	private bool _escorted;

	/// <summary>
	/// Супровід гармашів. Без нього кожен іде до будівлі своїм темпом: кіннота мчить удвічі швидше за гармашів,
	/// упирається в частокіл і гине під вежами, поки гармаші ще йдуть. Тож, поки ціль за стінами (усім гармашам
	/// нападників на суходолі перекрито дорогу), кіннота, козаки й характерники тримаються біля гармаша, що найближче
	/// до цілі: трохи попереду, у бік цілі, — а якщо там дістає вежа, то поруч чи позаду нього. Стін не рубають
	/// і облоги не ведуть. Ворог підійшов до гармаша чи напав на них самих — б'ються. Щойно гармаші проломили стіну
	/// (дорога відкрилась) — біжать у пролом до будівлі. Гармашів немає чи всі полягли — кожен іде сам.
	/// Без випадковості, раз на <see cref="EscortSeconds"/> — однаково в кожній копії мережевої гри.
	/// </summary>
	private void Escort(float dt)
	{
		var lead = EscortOff ? null : LeadGunner();
		// Щойно проломили — на штурм разом: кожен чекає, щоб добігти до будівлі тоді ж, коли й найповільніший.
		if (lead is null && _escorted)
			SetChargeWaits();
		_escortWait -= dt;
		bool place = _escortWait <= 0;
		if (place)
			_escortWait = EscortSeconds;
		int slot = 0;
		foreach (var unit in _attackers)
		{
			if (!CanEscort(unit))
				continue;
			if (lead is null)
			{
				// Пролом є (чи гармашів немає) — до будівлі.
				if (!unit.Escorting)
					continue;
				if (unit.ChargeWait > 0)
				{
					unit.ChargeWait -= dt;
					continue;
				}
				unit.Escorting = false;
				// Кобзар у сутичку не біжить — далі тримається біля своїх, як і в звичайному бою (KeepNearTroops).
				if (unit.Role != UnitRole.Kobzar)
					Rejoin(unit);
				continue;
			}
			unit.ChargeWait = 0;
			bool joined = !unit.Escorting;
			if (joined)
			{
				unit.Escorting = true;
				unit.Target = null;
			}
			int mySlot = slot++;
			if (unit.Target is { IsAlive: true } target && GodotObject.IsInstanceValid(target))
				continue;
			unit.Target = null;
			// Кобзар не б'ється — лише стоїть у рядах (підтримує своїх піснею).
			if (unit.Role != UnitRole.Kobzar && Threat(unit, lead) is { } enemy)
			{
				unit.Target = enemy;
				continue;
			}
			if (place || joined)
				TakeEscortPlace(unit, lead, mySlot);
		}
		if (_escorted != (slot > 0))
		{
			_escorted = slot > 0;
			string site = Site is Building building ? building.LevelDef.Name : Site.Name;
			GD.Print(_escorted
				? $"[бій] «{site}» за стінами: {slot} воїнів ідуть з гармашами й чекають пролому"
				: _attackers.Exists(u => u.Stats.Artillery && !u.IsNaval)
					? $"[бій] «{site}»: стіну проломлено — супровід іде на штурм"
					: $"[бій] «{site}»: гармашів немає — супровід іде сам");
		}
	}

	/// <summary>
	/// Штурм разом: хто добіжить до будівлі раніше за найповільнішого з супроводу (кіннота), стільки й чекає — до
	/// <see cref="MaxChargeWait"/>. Інакше вершники вбігають першими й б'ються із залогою самі.
	/// </summary>
	private void SetChargeWaits()
	{
		var site = Site.GlobalPosition;
		float slowest = 0f;
		foreach (var unit in _attackers)
		{
			if (unit.Escorting && unit.IsWarrior)
				slowest = Mathf.Max(slowest, FlatDistance(unit.GlobalPosition, site) / unit.Stats.MoveSpeed);
		}
		foreach (var unit in _attackers)
		{
			if (unit.Escorting && unit.IsWarrior)
				unit.ChargeWait = Mathf.Min(slowest - FlatDistance(unit.GlobalPosition, site) / unit.Stats.MoveSpeed, MaxChargeWait);
		}
	}

	/// <summary>
	/// Хто йде з гармашами: воїн на суходолі (козак, вершник, характерник), не гармаш і не під керуванням гравця, — і кобзар:
	/// інакше він тримався б біля найближчого свого «зі свого боку», часто ближче до стіни, і вежа била його першим.
	/// </summary>
	private static bool CanEscort(Unit unit) =>
		(unit.IsWarrior && !unit.Stats.Artillery || unit.Role == UnitRole.Kobzar) && !unit.IsNaval && !unit.IsAboard && !unit.IsPlayerControlled;

	/// <summary>
	/// Гармаш нападників (ШІ, на суходолі), що найближче до будівлі, — якщо всім таким гармашам дорогу перекрито.
	/// Хоч один пройде — пролом є, і супроводу не треба (null); гармашів немає — теж null.
	/// </summary>
	private Unit? LeadGunner()
	{
		Unit? lead = null;
		float best = float.MaxValue;
		var site = Site.GlobalPosition;
		foreach (var unit in _attackers)
		{
			if (!unit.Stats.Artillery || unit.IsNaval || unit.IsAboard || unit.IsPlayerControlled)
				continue;
			if (!unit.PathBlocked)
				return null;
			float distance = FlatDistance(unit.GlobalPosition, site);
			if (distance < best)
			{
				lead = unit;
				best = distance;
			}
		}
		return lead;
	}

	/// <summary>
	/// Ворог, на якого кидається супровід: найближчий, хто підійшов до гармаша чи до самого супроводу ближче за
	/// GuardRadius. Хто стріляє з-за стіни здалеку, — не ціль: туди не дійти, лише бігав би до частоколу й назад.
	/// </summary>
	private Unit? Threat(Unit escort, Unit gunner)
	{
		Unit? nearest = null;
		float best = GuardRadius;
		foreach (var enemy in _defenders)
		{
			if (!CanAttack(escort, enemy))
				continue;
			float distance = Mathf.Min(FlatDistance(enemy.GlobalPosition, gunner.GlobalPosition),
				FlatDistance(enemy.GlobalPosition, escort.GlobalPosition));
			if (distance <= best)
			{
				nearest = enemy;
				best = distance;
			}
		}
		return nearest;
	}

	/// <summary>
	/// Місце супроводу: ряд упоперек трохи попереду гармаша (slot — номер у ряду), а де туди дістає вежа чи стати не можна —
	/// поруч з гармашем, далі — позаду. Ближче за EscortSlack до місця — стоїть.
	/// </summary>
	private void TakeEscortPlace(Unit unit, Unit gunner, int slot)
	{
		var at = gunner.GlobalPosition;
		var toSite = Site.GlobalPosition - at;
		toSite.Y = 0;
		float length = toSite.Length();
		var forward = length > 0.01f ? toSite / length : Vector3.Forward;
		var side = new Vector3(forward.Z, 0, -forward.X);
		float across = (slot % EscortRow - EscortRow / 2) * EscortSpacing;
		float back = slot / EscortRow * EscortSpacing;
		var spot = at - forward * (EscortLead + back) + side * across;
		for (int i = 0; i < 2; i++)
		{
			float ahead = i == 0 ? EscortLead : 0f;
			var candidate = at + forward * (ahead - back) + side * across;
			if (unit.CanStandAt(candidate) && !UnderFire(unit, candidate))
			{
				spot = candidate;
				break;
			}
		}
		if (FlatDistance(unit.GlobalPosition, spot) > EscortSlack)
			unit.MarchTo(spot);
		else
			unit.StopMarching();
	}

	/// <summary>
	/// Чи дістане сюди ворог, на якого супровід не відповість: вежа чи стрілець-захисник (мушкет, гармата) у межах
	/// своєї дальності — з-за частоколу вони б'ють, а дійти до них не можна.
	/// </summary>
	private bool UnderFire(Unit unit, Vector3 point)
	{
		if (unit.UnderTowerFire(point, TowerMargin))
			return true;
		foreach (var enemy in _defenders)
		{
			if (!enemy.Stats.Melee && !enemy.IsNaval && FlatDistance(enemy.GlobalPosition, point) <= enemy.Stats.Range + TowerMargin)
				return true;
		}
		return false;
	}
}
