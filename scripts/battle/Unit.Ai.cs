using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Audio;

namespace KingdomOfCossacks.Battle;

/// <summary>AI: марш до бою, бій з парою (в обхід стін — своєю брамою), облога стін і веж, обхід перешкод.</summary>
public partial class Unit
{
	private void ProcessAi(float dt)
	{
		Breaching = false;
		if (Berthing)
		{
			ProcessBerthed(dt);
			return;
		}
		// Ворог під мороком (характерник) зник з очей — ціль загублено.
		if (Target is { IsHidden: true })
			Target = null;
		bool hasTarget = Target is not null && IsInstanceValid(Target) && Target.IsAlive;
		if (hasTarget && HasAbility)
		{
			TryAiAbility();
			if (IsHidden)
			{
				_path.Clear();
				EngageHidden(Target!, dt);
				return;
			}
		}

		// Гармаш першочергово б'є ворожі вежі в зоні досяжності, а стіни — лише коли вони перекривають дорогу.
		// Вежі — справді першими, навіть коли дорогу перекрито: інакше гармаш б'є найближче, тобто частокіл, і в
		// пролом супровід біжить під вогонь цілих веж.
		if (Stats.Artillery && Fight is not null
			&& (NearestEnemyStructure(Stats.Range, threatsOnly: true) ?? (PathBlocked ? NearestEnemyStructure(Stats.Range) : null)) is { } nearWall)
		{
			EngageStructure(nearWall, dt);
			if (PathBlocked)
				TryRepath(dt);
			return;
		}

		if (hasTarget)
		{
			_path.Clear();
			Engage(Target!, dt);
			return;
		}

		if (StructureTarget is { IsStanding: true } wall)
		{
			EngageStructure(wall, dt);
			TryRepath(dt);
			return;
		}
		StructureTarget = null;

		if (_path.Count > 0)
		{
			FollowPath(dt);
			return;
		}

		// Кобзар, у колі пісні якого є свої воїни, грає на кобзі (підтримка, Fight.ApplySupport) — видно, кого він підсилює.
		if (Inspiring)
			Sing();

		// Дорогу перекрито: шукаємо, яку стіну ламати, і час від часу перевіряємо, чи відкрився прохід.
		// Супровід гармашів стін не рубає — чекає пролому.
		if (PathBlocked && Fight is not null && !Escorting)
		{
			StructureTarget = NearestEnemyStructure(WallSearchRadius);
			TryRepath(dt);
		}
	}

	private void TryRepath(float dt)
	{
		_repathTimer -= dt;
		if (_repathTimer > 0 || _destination is null)
			return;

		_repathTimer = RepathSeconds;
		Repath();
		if (!PathBlocked)
			StructureTarget = null;
	}

	private void Repath()
	{
		_path.Clear();
		if (_destination is not { } destination)
			return;

		var path = _battle.FindPath(this, destination, out bool complete);
		foreach (var point in path)
			_path.Enqueue(point);
		PathBlocked = !complete;
	}

	/// <summary>Чи дістане в точку постріл ворожої вежі (з запасом margin, м) — туди супровід гармашів не стає.</summary>
	public bool UnderTowerFire(Vector3 point, float margin)
	{
		var structures = _battle.Structures;
		for (int i = 0; i < structures.Count; i++)
		{
			var s = structures[i];
			if (s.Faction == Team || !s.IsStanding || s.ThreatRange <= 0f)
				continue;
			var offset = s.GlobalPosition - point;
			if (new Vector2(offset.X, offset.Z).Length() <= s.ThreatRange + margin)
				return true;
		}
		return false;
	}

	/// <summary>Щотику для гармашів і тих, кому перекрито дорогу, — тому простим циклом, без LINQ.</summary>
	private IStructure? NearestEnemyStructure(float range, bool threatsOnly = false)
	{
		IStructure? best = null;
		float bestDistance = float.MaxValue;
		var structures = _battle.Structures;
		for (int i = 0; i < structures.Count; i++)
		{
			var s = structures[i];
			if (s.Faction == Team || !s.IsStanding || threatsOnly && !s.IsThreat)
				continue;
			float distance = FlatDistance(s.GlobalPosition);
			if (distance <= range + s.StructureRadius && distance < bestDistance)
			{
				best = s;
				bestDistance = distance;
			}
		}
		return best;
	}

	private void Engage(Unit target, float dt)
	{
		var toTarget = Flat(target.GlobalPosition - GlobalPosition);
		float distance = toTarget.Length();
		if (distance < 0.01f)
			return;

		var direction = toTarget / distance;
		TurnTowards(direction, dt);
		float reach = Stats.Melee ? Stats.Range + target.HitRadius : Stats.Range * AiStopFraction;
		if (distance <= reach)
		{
			_chaseBlocked = 0;
			_chasePath.Clear();
			// Гармаш стріляє, лише коли довернув гармату на ціль.
			if (_reload <= 0 && Stats.Damage > 0 && IsAimed(direction))
				FireAtClear(target, direction);
			else if (_sidestepLeft > 0)
			{
				_sidestepLeft -= dt;
				Move(_sidestep, dt);
			}
			else
				Sing();
			return;
		}

		if (Move(direction, dt))
		{
			_chaseBlocked = 0;
			_chasePath.Clear();
			return;
		}

		// Напряму не пройти (стіна, вода) — в обхід: через свою браму чи повз воду (так залога вибігає з табору).
		if (ChaseByPath(target, dt))
		{
			_chaseBlocked = 0;
			return;
		}

		// Дороги немає зовсім — відмовляємось від цієї пари, хай бій знайде іншу.
		_chaseBlocked += dt;
		if (_chaseBlocked < GiveUpChaseSeconds)
			return;

		_chaseBlocked = 0;
		_unreachable.Add(target);
		if (target.Target == this)
			target.Target = null;
		Target = null;
	}

	private void EngageStructure(IStructure structure, float dt)
	{
		Breaching = true;
		var toTarget = Flat(structure.GlobalPosition - GlobalPosition);
		float distance = toTarget.Length();
		if (distance < 0.01f)
			return;

		var direction = toTarget / distance;
		TurnTowards(direction, dt);
		float reach = Stats.Melee ? Stats.Range + structure.StructureRadius : Stats.Range * AiStopFraction;
		if (distance > reach)
		{
			Move(direction, dt);
			return;
		}

		Sing();
		if (_reload > 0 || Stats.Damage <= 0 || !IsAimed(direction))
			return;
		if (BlockingAlly(structure.GlobalPosition, direction) is not null)
		{
			_reload = BlockedRetrySeconds;
			return;
		}

		StartReload();
		if (Stats.Melee)
		{
			AudioManager.Play(Sound.Hammer, GlobalPosition);
			structure.TakeStructureDamage(EffectiveDamage * Stats.StructureMultiplier);
		}
		else if (Stats.Artillery)
			_battle.SpawnShell(this, structure.GlobalPosition);
		else
			Shoot(direction);
	}

	/// <summary>
	/// Зі шкодою своїм AI не стріляє крізь своїх: якщо свій на лінії вогню (чи біля місця, куди впаде ядро),
	/// стрілець б'є іншого ворога в межах дальності, до якого лінія чиста; такого немає — чекає мить,
	/// а мушкетник ще й ступає вбік від свого. Перевірка — лише коли заряджено, тож не щотику.
	/// </summary>
	private void FireAtClear(Unit target, Vector3 direction)
	{
		if (Stats.Melee || !_battle.FriendlyFire || BlockingAlly(target.GlobalPosition, direction) is not { } ally)
		{
			AttackUnit(target, direction);
			return;
		}

		Unit? best = null;
		float bestDistance = float.MaxValue;
		var units = _battle.Units;
		for (int i = 0; i < units.Count; i++)
		{
			var enemy = units[i];
			if (enemy.Team == Team || !enemy.IsAlive || enemy == target)
				continue;
			var toEnemy = Flat(enemy.GlobalPosition - GlobalPosition);
			float distance = toEnemy.Length();
			if (distance < 0.01f || distance > Stats.Range * AiStopFraction || distance >= bestDistance
				|| !IsAimed(toEnemy / distance) || BlockingAlly(enemy.GlobalPosition, toEnemy / distance) is not null)
				continue;
			best = enemy;
			bestDistance = distance;
		}
		if (best is not null)
		{
			var toBest = Flat(best.GlobalPosition - GlobalPosition) / bestDistance;
			// Гармату не крутять миттєво: інший ворог і так у її дузі (IsAimed вище).
			if (Stats.TurnSpeed <= 0f)
				Face(toBest);
			AttackUnit(best, toBest);
			return;
		}

		_reload = BlockedRetrySeconds;
		if (Stats.Artillery)
			return;
		// Ступаємо вбік від свого, поки чекаємо.
		var along = Flat(ally.GlobalPosition - GlobalPosition);
		float side = direction.Cross(along).Y >= 0f ? 1f : -1f;
		_sidestep = direction.Cross(Vector3.Up) * side;
		_sidestepLeft = BlockedRetrySeconds;
	}

	/// <summary>
	/// Свій, у якого влучить постріл у точку aim (лише зі шкодою своїм): мушкет — свій між нами й ціллю на лінії вогню
	/// (з запасом на розкид), гармата — свій біля місця, куди впаде ядро, і сам гармаш, якщо ціль упритул.
	/// </summary>
	private Unit? BlockingAlly(Vector3 aim, Vector3 direction)
	{
		if (Stats.Melee || !_battle.FriendlyFire)
			return null;

		var units = _battle.Units;
		var from = Flat(GlobalPosition);
		var to = Flat(aim);
		float range = from.DistanceTo(to);
		for (int i = 0; i < units.Count; i++)
		{
			var ally = units[i];
			if (ally.Team != Team || !ally.IsAlive)
				continue;
			var at = Flat(ally.GlobalPosition);
			if (Stats.Artillery)
			{
				if (at.DistanceTo(to) <= Stats.SplashRadius + ally.HitRadius)
					return ally;
				continue;
			}
			if (ally == this)
				continue;
			var along = at - from;
			float ahead = along.Dot(direction);
			if (ahead > 0f && ahead < range && (along - direction * ahead).Length() < ally.HitRadius + LineOfFireMargin)
				return ally;
		}
		return null;
	}

	/// <summary>
	/// Кобзар біля суперника (переконує, підтримує своїх, бере будівлю словом) співає й грає на кобзі:
	/// лише вигляд, шкоди нема — щоперезарядки просить у вигляду дію, і та тягнеться без перерв.
	/// </summary>
	private void Sing()
	{
		if (Role == UnitRole.Kobzar && _reload <= 0)
			StartReload();
	}

	private void AttackUnit(Unit target, Vector3 direction)
	{
		// Характерник упритул рубає шаблею замість пострілу.
		if (!Stats.Melee && InSabreReach(target))
		{
			Slash(target);
			return;
		}
		StartReload();
		if (Stats.Melee)
		{
			AudioManager.Play(Sound.Sword, GlobalPosition);
			target.TakeDamage(DamageAgainst(target));
		}
		else if (Stats.Artillery)
		{
			// Ядро падає з розкидом навколо цілі.
			float miss = (float)GD.RandRange(0.0, Stats.AiSpreadDegrees * 0.25);
			var offset = DetMath.RotatedY(Vector3.Right, (float)GD.RandRange(0.0, Mathf.Tau)) * miss;
			_battle.SpawnShell(this, target.GlobalPosition + offset);
		}
		else
		{
			float spread = (float)GD.RandRange(-Stats.AiSpreadDegrees, Stats.AiSpreadDegrees);
			Shoot(DetMath.RotatedY(direction, Mathf.DegToRad(spread)));
		}
	}

	private void FollowPath(float dt) => Follow(_path, dt);

	private void Follow(Queue<Vector3> path, float dt)
	{
		var next = path.Peek();
		var toNext = Flat(next - GlobalPosition);
		float step = Stats.MoveSpeed * dt;
		if (toNext.Length() <= step)
		{
			GlobalPosition = new Vector3(next.X, 0, next.Z);
			path.Dequeue();
			return;
		}

		var direction = toNext.Normalized();
		TurnTowards(direction, dt * MoveTurnFactor);
		GlobalPosition += direction * step;
	}

	// Шлях в обхід до пари, коли напряму не пройти; оновлюється раз на RepathSeconds.
	private readonly Queue<Vector3> _chasePath = new();
	private float _chaseRepath;

	/// <summary>Іде до цілі в обхід (через свою браму, повз воду); false — дороги немає зовсім.</summary>
	private bool ChaseByPath(Unit target, float dt)
	{
		_chaseRepath -= dt;
		if (_chasePath.Count == 0 || _chaseRepath <= 0)
		{
			_chaseRepath = RepathSeconds;
			_chasePath.Clear();
			var path = _battle.FindPath(this, target.GlobalPosition, out bool complete);
			if (!complete)
				return false;
			foreach (var point in path)
				_chasePath.Enqueue(point);
			if (_chasePath.Count == 0)
				return false;
		}
		Follow(_chasePath, dt);
		return true;
	}
}
