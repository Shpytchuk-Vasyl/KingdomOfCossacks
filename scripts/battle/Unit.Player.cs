using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Audio;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Battle;

/// <summary>Режим Контроль: рух з клавіатури чи джойстика, приціл мишею чи правим джойстиком, постріл і удар.</summary>
public partial class Unit
{
	/// <summary>Скільки ще дивитись туди, куди цілився чи вдарив, перш ніж знову повернутись за рухом.</summary>
	private const float AimHoldSeconds = 0.6f;

	/// <summary>
	/// Воїн з units, найближчий на екрані до точки дотику (не далі за radius пікселів); height — висота над землею,
	/// у яку «цілиться» палець (груди воїна, палуба чайки). null — нікого поруч.
	/// </summary>
	public static Unit? PickOnScreen(Camera3D camera, IEnumerable<Unit> units, Vector2 screen, float radius, float height = 0.9f)
	{
		Unit? best = null;
		float bestDistance = radius;
		foreach (var unit in units)
		{
			var center = unit.GlobalPosition + Vector3.Up * height;
			if (camera.IsPositionBehind(center))
				continue;
			float distance = camera.UnprojectPosition(center).DistanceTo(screen);
			if (distance < bestDistance)
			{
				best = unit;
				bestDistance = distance;
			}
		}
		return best;
	}
	/// <summary>Гармаш на марші розвертається втричі швидше, ніж крутить гармату для пострілу: інакше розворот тягнеться секунди.</summary>
	private const float MoveTurnFactor = 3f;

	private float _aimHold;
	private bool _playerMoving;

	/// <summary>Як тіло повертається до прицілу цього такту.</summary>
	public enum FaceMode
	{
		/// <summary>Не повертається (біжить за рухом).</summary>
		None,
		/// <summary>Повертається, поки цілиться, і одразу забуває (миша, коли стоїть).</summary>
		Turn,
		/// <summary>Повертається й тримає приціл <see cref="AimHoldSeconds"/> навіть на бігу (тягне джойстик, б'є, очима).</summary>
		Hold,
	}

	/// <summary>
	/// Що хоче гравець цього такту: куди йти (Move — по землі, довжина 0–1), куди цілитись (Aim — одиничний по землі
	/// або нуль) і як далеко (AimDistance — для ядра), чи повертатись до прицілу (Face) і чи бити (Fire).
	/// Без мережі намір виконується одразу; у мережевій грі власник шле його наказом раз на хід
	/// (<see cref="Net.ControlInputCommand"/>), і всі пристрої виконують його однаково.
	/// </summary>
	public readonly record struct ControlIntent(Vector3 Move, Vector3 Aim, float AimDistance, FaceMode Face, bool Fire);

	private ControlIntent _netIntent;

	private void ProcessPlayer(float dt)
	{
		if (Net.Lockstep.Current is null)
			ApplyIntent(ReadDevices(), dt);
		else
		{
			// Мережева гра: намір прийшов наказом; постріл — один раз (утримання ЛКМ шле його щоходу заново).
			ApplyIntent(_netIntent, dt);
			_netIntent = _netIntent with { Fire = false };
		}
	}

	/// <summary>Намір керованого воїна з наказу мережевої гри (діє до наступного наказу).</summary>
	public void ApplyRemoteInput(Vector3 move, Vector3 aim, bool fire, bool aiming)
	{
		float distance = aim.Length();
		var direction = distance > 0.001f ? aim / distance : Vector3.Zero;
		var face = aiming ? FaceMode.Hold : direction != Vector3.Zero ? FaceMode.Turn : FaceMode.None;
		_netIntent = new ControlIntent(move, direction, distance, face, fire);
	}

	/// <summary>Виконати намір: рух (уздовж берега чи стіни — ковзаючи), поворот до прицілу, удар чи постріл.</summary>
	private void ApplyIntent(ControlIntent intent, float dt)
	{
		_aimHold -= dt;
		var move = intent.Move;
		_playerMoving = move.LengthSquared() > 0.0001f;
		// Чайка біля берега: гравець поплив — швартування скасовано; не чіпає — вона сама стає носом до берега.
		if (_playerMoving && Berthing)
			Unberth();
		if (_playerMoving)
			Slide(move, dt);
		else if (Berthing && _path.Count > 0)
			FollowPath(dt);

		bool aimed = intent.Aim.LengthSquared() > 0.0001f;
		if (aimed && intent.Face == FaceMode.Hold)
			FaceAim(intent.Aim, dt);
		else if (aimed && intent.Face == FaceMode.Turn && !_playerMoving && !Stats.SteerByMovement)
			TurnTowards(intent.Aim, dt);

		if (intent.Fire)
		{
			var direction = aimed ? intent.Aim : Facing;
			// Утримує приціл — уже повернувся вище; один поворот за такт (гармату крутять повільно).
			if (!(aimed && intent.Face == FaceMode.Hold))
				FaceAim(direction, dt);
			PlayerAttack(direction, aimed ? intent.AimDistance : Stats.Range);
		}

		// Біжить і не цілиться — обличчям за рухом; кінь і чайка — завжди за рухом, приціл їх не крутить.
		if (_playerMoving && (Stats.SteerByMovement || _aimHold <= 0))
			TurnTowards(move.Normalized(), dt * MoveTurnFactor);
	}

	/// <summary>
	/// Що хоче гравець, з клавіатури, миші, джойстиків і камери (лише на пристрої власника). Приціл на екрані (смуга,
	/// коло) малюється тут же — це лише вигляд.
	/// </summary>
	public ControlIntent ReadDevices()
	{
		var camera = _battle.Camera;
		// Напрямки екрана на землі: «вгору» на екрані — це forward, незалежно від повороту камери.
		var forward = Flat(-camera.GlobalBasis.Z).Normalized();
		var right = Flat(camera.GlobalBasis.X).Normalized();

		var input = PlayerControls.TouchMode
			? new Vector2(PlayerControls.Move.X, -PlayerControls.Move.Y)
			: new Vector2(
				(Input.IsKeyPressed(Key.D) ? 1 : 0) - (Input.IsKeyPressed(Key.A) ? 1 : 0),
				(Input.IsKeyPressed(Key.W) ? 1 : 0) - (Input.IsKeyPressed(Key.S) ? 1 : 0));
		var move = input.LengthSquared() > 0.01f ? (right * input.X + forward * input.Y).Normalized() * Mathf.Min(input.Length(), 1f) : Vector3.Zero;

		var aim = camera.IsFirstPerson ? EyesAim(camera)
			: PlayerControls.TouchMode ? TouchAim(right, forward)
			: MouseAim();
		return aim with { Move = move };
	}

	/// <summary>
	/// Поворот до прицілу чи удару: тримається <see cref="AimHoldSeconds"/>, навіть якщо воїн біжить.
	/// Кінні й чайка за прицілом не повертаються: кінь не побіжить задом, на чайці крутять гармати, а не човен.
	/// Гармаш повертає гармату повільно (TurnSpeed).
	/// </summary>
	private void FaceAim(Vector3 direction, float dt)
	{
		if (Stats.SteerByMovement)
			return;
		TurnTowards(direction, dt);
		_aimHold = AimHoldSeconds;
	}

	/// <summary>Миша: приціл — курсор на землі; ЛКМ — удар туди; коли стоїть — дивиться на курсор.</summary>
	private ControlIntent MouseAim()
	{
		if (!_battle.TryGetMouseGroundPoint(out var point))
			return default;
		var aim = Flat(point - GlobalPosition);
		if (aim.LengthSquared() < 0.01f)
			return default;
		float distance = aim.Length();
		bool fire = Input.IsMouseButtonPressed(MouseButton.Left);
		return new ControlIntent(Vector3.Zero, aim / distance, distance, fire ? FaceMode.Hold : FaceMode.Turn, fire);
	}

	/// <summary>
	/// Приціл пальцем: тягнеш правий джойстик — видно приціл (смуга; у кобзаря — коло довкола, у гармаша — коло,
	/// куди впаде ядро); відпускаєш — постріл. Короткий дотик без прицілювання — автоприціл у найближчого ворога.
	/// </summary>
	private ControlIntent TouchAim(Vector3 right, Vector3 forward)
	{
		const float AimDeadZone = 0.25f;
		var stick = PlayerControls.Aim;
		bool aiming = PlayerControls.Aiming && stick.Length() >= AimDeadZone;
		var stickDirection = (right * stick.X - forward * stick.Y).Normalized();
		// Гармаш показує, куди справді полетить ядро: приціл збоку притиснуто до дуги гармати.
		ShowAim(aiming, aiming ? ClampToArc(stickDirection) : Facing, Stats.Artillery ? stick.Length() * Stats.Range : Stats.Range);
		var holding = aiming ? new ControlIntent(Vector3.Zero, stickDirection, Stats.Range, FaceMode.Hold, false) : default;

		if (!PlayerControls.ConsumeFire(out var fired))
			return holding;
		if (fired.Length() >= AimDeadZone)
		{
			var direction = (right * fired.X - forward * fired.Y).Normalized();
			return new ControlIntent(Vector3.Zero, direction, Stats.Artillery ? fired.Length() * Stats.Range : Stats.Range, FaceMode.Hold, true);
		}

		var nearest = _battle.Units
			.Where(u => u.Team != Team && u.IsAlive && !u.IsHidden && FlatDistance(u.GlobalPosition) <= Stats.Range * 1.2f)
			.OrderBy(u => FlatDistance(u.GlobalPosition))
			.FirstOrDefault();
		if (nearest is null)
			return holding;
		var toEnemy = Flat(nearest.GlobalPosition - GlobalPosition);
		return new ControlIntent(Vector3.Zero, toEnemy.Normalized(), toEnemy.Length(), FaceMode.Hold, true);
	}

	private void PlayerAttack(Vector3 direction, float distance)
	{
		Sing();
		if (_reload > 0 || Stats.Damage <= 0)
			return;

		if (Stats.Melee)
			PlayerStrike(direction);
		// Характерник: ворог упритул у бік удару — шабля, інакше — пістоль.
		else if (Stats.MeleeRange > 0f && SabreTarget(direction) is { } foe)
			Slash(foe);
		else if (Stats.Artillery)
		{
			// Гармата б'є лише туди, куди дивиться (±AimArc): ядро летить у кінець прицілу, притиснутого до дуги.
			var aimed = ClampToArc(direction);
			StartReload();
			_battle.SpawnShell(this, GlobalPosition + aimed * Mathf.Min(distance, Stats.Range));
		}
		else
			Shoot(direction);
	}

	/// <summary>Удар шаблею: по найближчому ворогу або споруді в бік удару в межах досяжності (шабля не довша за коня).</summary>
	private void PlayerStrike(Vector3 aim)
	{
		StartReload();
		AudioManager.Play(Sound.Sword, GlobalPosition);
		var enemy = _battle.Units
			.Where(u => u.Team != Team && u.IsAlive && FlatDistance(u.GlobalPosition) <= Stats.Range + u.HitRadius + 0.3f
				&& Flat(u.GlobalPosition - GlobalPosition).Normalized().Dot(aim) > 0.3f)
			.OrderBy(u => FlatDistance(u.GlobalPosition))
			.FirstOrDefault();
		if (enemy is not null)
		{
			enemy.TakeDamage(DamageAgainst(enemy));
			return;
		}

		if (NearestEnemyStructure(Stats.Range + 0.5f) is { } wall)
			wall.TakeStructureDamage(EffectiveDamage * Stats.StructureMultiplier);
	}
}
