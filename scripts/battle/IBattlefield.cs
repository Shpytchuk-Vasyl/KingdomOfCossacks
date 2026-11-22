using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Camera;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Те, що потрібно юнітам і снарядам від поля бою. Реалізують полігон (BattleManager)
/// і бойовий шар міста (Military.Battlefield).
/// </summary>
public interface IBattlefield
{
	StrategyCamera Camera { get; }
	IReadOnlyList<Unit> Units { get; }
	/// <summary>Споруди поля (і зруйновані — перевіряй IsStanding).</summary>
	IReadOnlyList<IStructure> Structures { get; }
	/// <summary>Свої шкодять своїм: куля б'є першого, в кого влучила, ядро — усіх у радіусі вибуху (правило вільної гри).</summary>
	bool FriendlyFire => false;
	void SpawnBullet(Unit shooter, Vector3 position, Vector3 direction);
	void SpawnShell(Unit shooter, Vector3 target);
	/// <summary>killed = false, якщо юніт не загинув, а покинув бій (переконав кобзар).</summary>
	void OnUnitDied(Unit unit, bool killed);
	bool TryGetMouseGroundPoint(out Vector3 point);
	/// <summary>Де промінь з from у бік direction торкається землі (від першої особи — куди впаде ядро); null — у небо.</summary>
	Vector3? RayToGround(Vector3 from, Vector3 direction)
	{
		if (direction.Y >= -0.001f)
			return null;
		return from + direction * (-from.Y / direction.Y);
	}
	/// <summary>Висота землі під точкою (горби на карті міста); на рівнині — 0.</summary>
	float GroundHeight(Vector3 position) => 0f;
	/// <summary>complete = false, якщо до цілі не дійти (стіни, вода) — шлях веде якнайближче.</summary>
	List<Vector3> FindPath(Unit walker, Vector3 to, out bool complete);
	bool CanStand(Unit unit, Vector3 position);
}
