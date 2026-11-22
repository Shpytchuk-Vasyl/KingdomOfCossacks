using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Відлік у справжніх секундах — швидкість гри (×2, ×3 в автотесті) на нього не впливає: оновлення панелей,
/// перевірки цілей, знімки. delta у Godot уже помножено на Engine.TimeScale, тут її ділять назад.
/// </summary>
public struct RealTimer
{
	private float _left;

	/// <summary>Справжні секунди, що минули за кадр із цією delta.</summary>
	public static float Seconds(double delta) => (float)(delta / Mathf.Max(Engine.TimeScale, 0.01));

	/// <summary>true у перший виклик і далі раз на period справжніх секунд.</summary>
	public bool Tick(double delta, float period)
	{
		_left -= Seconds(delta);
		if (_left > 0)
			return false;
		_left = period;
		return true;
	}
}
