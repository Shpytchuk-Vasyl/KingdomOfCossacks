using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Кидки симуляції, потрібні в кількох місцях. Лише через глобальний генератор GD.Rand*: порядок кидків — частина стану
/// гри, однаковий на кожному пристрої мережевої гри (simulation.md, «Правила детермінізму»).
/// </summary>
public static class SimRandom
{
	/// <summary>Випадковий зсув по землі: X і Z — кожен у межах ±radius. Два кидки, спершу X, потім Z.</summary>
	public static Vector3 Offset(float radius) =>
		new((float)GD.RandRange(-radius, radius), 0, (float)GD.RandRange(-radius, radius));
}
