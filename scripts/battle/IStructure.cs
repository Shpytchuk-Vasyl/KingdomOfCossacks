using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>Споруда, яку можна зруйнувати: частокіл, брама, вежа.</summary>
public interface IStructure
{
	Team Faction { get; }
	Vector3 GlobalPosition { get; }
	float StructureRadius { get; }
	bool IsStanding { get; }
	/// <summary>Сама стріляє (вежа) — гармаші б'ють таке першим.</summary>
	bool IsThreat { get; }
	/// <summary>Куди дістає постріл вежі, м (не вежа — 0): супровід гармашів тримається за цією межею.</summary>
	float ThreatRange => 0f;
	void TakeStructureDamage(float amount);
}
