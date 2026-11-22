using System.Collections.Generic;

namespace KingdomOfCossacks.Campaign;

/// <summary>Одна ціль у списку: що зробити, скільки вже є, чи виконано.</summary>
public sealed record GoalLine(string Text, string Progress, bool Done);

/// <summary>
/// Цілі поточної гри — місії кампанії чи тестової карти. Їх показує книга (як журнал місії в референсі)
/// і маленький значок «Цілі 2/5» у кутку.
/// </summary>
public interface IGoalTracker
{
	string Title { get; }
	string Description { get; }
	IReadOnlyList<GoalLine> Goals { get; }
	/// <summary>Додатковий рядок: ліміт часу чи стан перевірки.</summary>
	string? Footer { get; }
}
