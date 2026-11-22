using System;
using System.Threading.Tasks;
using GdUnit4;
using Godot;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Час гри в сценних тестах — тактами фізики, а не мілісекундами. <c>SimulateFrames(n, ms)</c> з gdUnit4 чекає
/// реального часу (n × ms), тож тест тривав би щонайменше стільки ж секунд, а гра встигала б то більше, то менше
/// (на зайнятій машині кадр довший, а більше 8 тактів за кадр Godot не робить). Тести йдуть з <c>--fixed-fps 60</c>
/// (<c>.runsettings</c>): кадр — рівно один такт, і рушій жене їх так швидко, як може. Тож чекаємо тактів, а
/// <see cref="Engine.GetPhysicsFrames"/> рахує їх точно — і без <c>--fixed-fps</c> (з IDE) тест той самий, лише
/// в реальному часі.
/// </summary>
internal static class GameTime
{
	/// <summary>Чекає ticks тактів фізики (60 на секунду; на швидкості гри ×3 це втричі більше ігрового часу).</summary>
	public static async Task Ticks(this ISceneRunner runner, int ticks)
	{
		ulong end = Engine.GetPhysicsFrames() + (ulong)ticks;
		while (Engine.GetPhysicsFrames() < end)
			await runner.AwaitIdleFrame();
	}

	/// <summary>Чекає seconds секунд тактами фізики (див. <see cref="Ticks"/>).</summary>
	public static Task Seconds(this ISceneRunner runner, double seconds) => runner.Ticks(ToTicks(seconds));

	/// <summary>Чекає, доки done не справдиться, але не довше seconds; перевіряє щокадру. Повертає done().</summary>
	public static async Task<bool> Until(this ISceneRunner runner, Func<bool> done, double seconds)
	{
		ulong end = Engine.GetPhysicsFrames() + (ulong)ToTicks(seconds);
		while (!done() && Engine.GetPhysicsFrames() < end)
			await runner.AwaitIdleFrame();
		return done();
	}

	private static int ToTicks(double seconds) => (int)Math.Ceiling(seconds * Engine.PhysicsTicksPerSecond);
}
