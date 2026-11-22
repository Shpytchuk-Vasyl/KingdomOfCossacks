using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Порядкові номери сутностей симуляції (воїни, жителі) — у порядку створення, тож однакові в кожному запуску й на кожному
/// пристрої мережевої гри. Замість GetInstanceId: той залежить від того, скільки вузлів рушій створив до того
/// (моделі, інтерфейс), і різниться між запусками — тоді розходився б вибір місць і цілей.
/// </summary>
public static class SimIds
{
	private static long _next;

	/// <summary>Нова гра — номери з початку.</summary>
	public static void Reset() => _next = 0;

	public static long Next() => ++_next;

	/// <summary>Номер сутності (воїн, житель); у будь-чого іншого — 0.</summary>
	public static long Of(Node node) => node is IHasSimId entity ? entity.SimId : 0;
}

/// <summary>Сутність із порядковим номером <see cref="SimIds"/>.</summary>
public interface IHasSimId
{
	long SimId { get; }
}
