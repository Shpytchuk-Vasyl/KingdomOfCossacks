using System.Collections.Generic;
using System.Linq;

namespace KingdomOfCossacks.Economy;

/// <summary>Звідки змінюється настрій міста.</summary>
public enum MoodSource
{
	Weather,
	Homeless,
	Meals,
	Hunger,
	/// <summary>Їдять одне й те саме: у місті лише одна страва.</summary>
	Monotony,
	Drink,
	NoWell,
	Battle,
	Propaganda,
}

/// <summary>
/// Журнал змін настрою за останню добу: показує гравцеві, що саме піднімає й опускає настрій.
/// Записує бажану зміну (до обрізання межами 0–100), бо важливо, що тисне, а не на скільки вдалося.
/// </summary>
public sealed class HappinessLog
{
	private readonly Queue<(float Day, MoodSource Source, float Amount)> _entries = new();

	/// <summary>Записи журналу (для збереження).</summary>
	public IEnumerable<(float Day, MoodSource Source, float Amount)> Entries => _entries;

	public void Add(float day, MoodSource source, float amount)
	{
		if (amount != 0)
			_entries.Enqueue((day, source, amount));
	}

	/// <summary>Сума змін за кожним джерелом за останню добу (до now), лише ненульові.</summary>
	public IReadOnlyDictionary<MoodSource, float> LastDay(float now)
	{
		while (_entries.TryPeek(out var oldest) && oldest.Day < now - 1f)
			_entries.Dequeue();
		return _entries
			.GroupBy(e => e.Source)
			.ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
	}

	public static string Describe(MoodSource source) => source switch
	{
		MoodSource.Weather => Text.Tr("Погода"),
		MoodSource.Homeless => Text.Tr("Безхатні"),
		MoodSource.Meals => Text.Tr("Трапези вдома"),
		MoodSource.Hunger => Text.Tr("Голод: їжі на складі немає"),
		MoodSource.Monotony => Text.Tr("Одноманітна їжа: потрібна друга страва"),
		MoodSource.Drink => Text.Tr("Вода з криниці"),
		MoodSource.NoWell => Text.Tr("Немає криниці поруч хати"),
		MoodSource.Battle => Text.Tr("Бої"),
		MoodSource.Propaganda => Text.Tr("Захоплення словом"),
		_ => source.ToString(),
	};

	/// <summary>Файл значка з assets/icons.</summary>
	public static string IconOf(MoodSource source) => source switch
	{
		MoodSource.Weather => "sun",
		MoodSource.Homeless => "house",
		MoodSource.Meals => "bread",
		MoodSource.Hunger or MoodSource.Monotony => "missing",
		MoodSource.Drink or MoodSource.NoWell => "water",
		MoodSource.Battle => "battle",
		MoodSource.Propaganda => "kobzar",
		_ => "happiness",
	};
}
