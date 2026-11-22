using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Стан сенсорного керування воїном (режим Контроль на телефоні). Джойстики пишуть сюди,
/// юніт читає. Вектори — в екранних координатах: x праворуч, y донизу, довжина 0–1.
/// Статичне, бо це «стан пальців», як Input у Godot; між місіями його скидає GameSession.EndMission
/// (і TouchControls, щойно гравець відпускає воїна).
/// </summary>
public static class PlayerControls
{
	/// <summary>Сенсорний режим: телефон/планшет або запуск з аргументом --touch (перевірка на ПК). Тести перемикають самі.</summary>
	public static bool TouchMode { get; internal set; } =
		DisplayServer.IsTouchscreenAvailable() || CommandLine.Has("--touch");

	public static Vector2 Move { get; set; }
	public static Vector2 Aim { get; set; }
	public static bool Aiming { get; set; }

	private static bool _fire;
	private static Vector2 _fireAim;
	private static Vector2 _look;

	/// <summary>Від першої особи: палець тягне по правій половині екрана — погляд, пікселі з минулого кадру.</summary>
	public static void AddLook(Vector2 pixels) => _look += pixels;

	/// <summary>Скільки пікселів натягли пальцем з минулого разу (камера забирає щокадру).</summary>
	public static Vector2 ConsumeLook()
	{
		var look = _look;
		_look = Vector2.Zero;
		return look;
	}

	/// <summary>Правий джойстик відпущено: постріл у напрямку прицілу (або автоприціл, якщо це був дотик).</summary>
	public static void RequestFire(Vector2 aim)
	{
		_fire = true;
		_fireAim = aim;
	}

	public static bool ConsumeFire(out Vector2 aim)
	{
		aim = _fireAim;
		bool fire = _fire;
		_fire = false;
		return fire;
	}

	public static void Reset()
	{
		Move = Vector2.Zero;
		Aim = Vector2.Zero;
		Aiming = false;
		_fire = false;
		_look = Vector2.Zero;
	}
}
