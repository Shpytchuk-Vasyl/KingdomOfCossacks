using System.Collections.Generic;

namespace KingdomOfCossacks;

/// <summary>
/// Довга робота кроками: метод-ітератор робить частину й віддає yield return null, далі — наступну. Екран завантаження
/// (<see cref="UI.LoadingScreen.Run"/>) виконує кроки між кадрами, щоб крапки крутилися; тут — усі одразу.
/// </summary>
public static class Steps
{
	public static void RunAll(IEnumerable<object?> steps)
	{
		using var step = steps.GetEnumerator();
		while (step.MoveNext())
		{
		}
	}
}
