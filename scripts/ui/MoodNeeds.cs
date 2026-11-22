using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>Як справи з потребою: добре (зелене), байдуже, погано (червоне — тягне настрій униз).</summary>
public enum NeedStatus
{
	Good,
	Neutral,
	Bad,
}

/// <summary>
/// Одна потреба жителів у вкладці «Настрій»: значок, назва, як зараз (BBCode — зі значками товарів),
/// що піднімає й опускає, скільки дала за останню добу.
/// </summary>
public sealed record MoodNeed(string Icon, string Title, string State, string Effects, float LastDay, NeedStatus Status);

/// <summary>
/// Потреби жителів для вкладки «Настрій» — з даних (economy.json) і стану міста. Кожне джерело настрою
/// (<see cref="MoodSource"/>) належить потребі; нове джерело без потреби показується окремою карткою
/// (назва й значок — з <see cref="HappinessLog"/>), коли за добу щось дало. Страви — з усіх рівнів хат, тож
/// нова їжа в «meals» з'явиться сама.
/// </summary>
public static class MoodNeeds
{
	/// <summary>Потреби в порядку карток.</summary>
	public enum Need
	{
		Food,
		Water,
		Housing,
		Weather,
		Battle,
		Propaganda,
	}

	/// <summary>Якій потребі належить джерело настрою; null — свого місця немає (окрема картка).</summary>
	public static Need? NeedOf(MoodSource source) => source switch
	{
		MoodSource.Meals or MoodSource.Hunger => Need.Food,
		MoodSource.Drink or MoodSource.NoWell => Need.Water,
		MoodSource.Homeless => Need.Housing,
		MoodSource.Weather => Need.Weather,
		MoodSource.Battle => Need.Battle,
		MoodSource.Propaganda => Need.Propaganda,
		_ => null,
	};

	public static List<MoodNeed> For(Colony colony)
	{
		var lastDay = colony.Mood.LastDay(colony.DayFraction);
		float Sum(Need need) => lastDay.Where(kv => NeedOf(kv.Key) == need).Sum(kv => kv.Value);

		var needs = new List<MoodNeed>
		{
			Food(colony, Sum(Need.Food)),
			Water(colony, Sum(Need.Water)),
			Shelter(colony, Sum(Need.Housing)),
			WeatherNeed(colony, Sum(Need.Weather)),
		};
		// Бої й захоплення словом — лише там, де є ворог (або щось уже сталося).
		float battle = Sum(Need.Battle);
		if (colony.HasEnemy || battle != 0)
			needs.Add(Battle(colony, battle));
		float propaganda = Sum(Need.Propaganda);
		if (colony.HasEnemy || propaganda != 0)
			needs.Add(Propaganda(colony, propaganda));
		foreach (var (source, amount) in lastDay.Where(kv => NeedOf(kv.Key) is null))
		{
			needs.Add(new MoodNeed(HappinessLog.IconOf(source), HappinessLog.Describe(source), "", "", amount,
				amount < 0 ? NeedStatus.Bad : NeedStatus.Good));
		}
		return needs;
	}

	/// <summary>Зміна настрою: «+2», «−3», «0».</summary>
	public static string Change(float amount) => Mathf.RoundToInt(amount).ToString("+0;−0;0", CultureInfo.CurrentCulture);

	/// <summary>Діапазон «+1…+3» або одне число.</summary>
	private static string Range(IEnumerable<float> values)
	{
		var list = values.ToList();
		if (list.Count == 0)
			return Change(0);
		float min = list.Min(), max = list.Max();
		return min == max ? Change(min) : $"{Change(min)}…{Change(max)}";
	}

	/// <summary>Значок товару в тексті BBCode, кольору групи.</summary>
	private static string IconTag(ResourceType resource) =>
		$"[img=20 color=#{ResourceInfo.DisplayColor(resource).Lightened(0.35f).ToHtml(false)}]{Icons.Folder}{Icons.IdOf(resource)}.svg[/img]";

	private static string Colored(string text, Color color) => $"[color=#{color.ToHtml(false)}]{text}[/color]";

	private static IEnumerable<Building> Houses(Colony colony) =>
		colony.Buildings.Where(b => b.Faction == colony.Team && b.IsOperational && b.LevelDef.Housing > 0);

	/// <summary>Рівні будівель, де живуть (хати), — з них страви.</summary>
	private static List<BuildingLevelDef> Housing(EconomyBalance balance) =>
		balance.Buildings.Where(b => !b.RoyalOnly).SelectMany(b => b.Levels).Where(l => l.Housing > 0).ToList();

	private static MoodNeed Food(Colony colony, float lastDay)
	{
		var housing = Housing(colony.Balance);
		var foods = colony.Balance.Foods;
		var stock = colony.Stock;
		string state = string.Join("   ", foods.Select(food =>
		{
			int amount = stock.Get(food);
			string number = amount.ToString(CultureInfo.CurrentCulture);
			return $"{IconTag(food)} {(amount > 0 ? number : Colored(number, Widgets.Lacking.Lightened(0.25f)))}";
		}));
		bool hasHouses = Houses(colony).Any();
		bool empty = foods.All(food => stock.Get(food) <= 0);
		if (hasHouses && empty)
			state += "\n" + Colored(Text.Tr("Їжі немає — потрібні риба, м'ясо або хліб"), Widgets.Lacking.Lightened(0.25f));
		var rules = colony.Balance.Happiness;
		string effects = Text.Tr("трапеза вдома {0} · їжі немає {1}",
			Range(housing.SelectMany(l => l.Meals).Select(m => (float)m.Happiness)), Change(rules.NoFood));
		var status = !hasHouses ? NeedStatus.Neutral : empty ? NeedStatus.Bad : NeedStatus.Good;
		return new MoodNeed("bread", Text.Tr("Їжа"), state, effects, lastDay, status);
	}

	private static MoodNeed Water(Colony colony, float lastDay)
	{
		var houses = Houses(colony).ToList();
		float reach = colony.Balance.WellReach * colony.Map.TileSize;
		int dry = houses.Count(h => colony.NearestWell(h.GlobalPosition, reach) is null);
		string state = houses.Count == 0 ? Text.Tr("Хат ще немає")
			: dry == 0 ? Text.Tr("Усі хати біля криниці")
			: Colored(Text.Tr("Хат без криниці поруч: {0}. Поставте криницю ближче", dry), Widgets.Lacking.Lightened(0.25f));
		var drinks = colony.Balance.Buildings.Where(b => b.IsWell).SelectMany(b => b.Levels).Select(l => l.Drink);
		string effects = Text.Tr("відро води {0} · без криниці {1}", Range(drinks), Change(colony.Balance.Happiness.NoWell));
		var status = houses.Count == 0 ? NeedStatus.Neutral : dry == 0 ? NeedStatus.Good : NeedStatus.Bad;
		return new MoodNeed("water", Text.Tr("Вода"), state, effects, lastDay, status);
	}

	private static MoodNeed Shelter(Colony colony, float lastDay)
	{
		int homeless = colony.Townies.Count(t => t.Home is null);
		var rules = colony.Balance.Happiness;
		// Пільга місії (Січ): перші дні безхатні настрою не псують — але хата однаково потрібна.
		bool gentle = colony.World.IsGentleDay;
		string state = homeless == 0 ? Text.Tr("Усі мають дах над головою")
			: gentle ? Text.Tr("Безхатні: {0}. До {1}-го дня настрій від цього не падає — збудуйте хату", homeless, colony.World.GentleDays)
			: Colored(Text.Tr("Безхатні: {0} (щодня {1:+0;−0}). Збудуйте хату", homeless, colony.HomelessPerDay * homeless), Widgets.Lacking.Lightened(0.25f));
		string effects = Text.Tr("щодня {0} за кожного безхатнього", Change(rules.HomelessPerDay));
		var status = homeless == 0 ? NeedStatus.Good : gentle ? NeedStatus.Neutral : NeedStatus.Bad;
		return new MoodNeed("house", Text.Tr("Житло"), state, effects, lastDay, status);
	}

	private static MoodNeed WeatherNeed(Colony colony, float lastDay)
	{
		var rules = colony.Balance.Happiness;
		var (icon, state) = colony.Weather switch
		{
			Weather.Rain => ("rain", Text.Tr("Дощ — минеться")),
			Weather.Storm => ("storm", Text.Tr("Буря — минеться")),
			_ => ("sun", Text.Tr("Сонячно")),
		};
		string effects = Text.Tr("щодня: сонце {0} · дощ {1} · буря {2}", Change(rules.Sunny), Change(rules.Rain), Change(rules.Storm));
		return new MoodNeed(icon, Text.Tr("Погода"), state, effects, lastDay, colony.Weather == Weather.Sunny ? NeedStatus.Good : NeedStatus.Bad);
	}

	private static MoodNeed Battle(Colony colony, float lastDay)
	{
		var rules = colony.Balance.Military.Happiness;
		bool fighting = colony.Battlefield.Fights.Any(f => f.All.Any(u => u.Team == colony.Team));
		string state = fighting ? Text.Tr("Іде бій") : lastDay != 0 ? Text.Tr("Нещодавно бились") : Text.Tr("Спокійно");
		string effects = Text.Tr("убитий ворог {0} · загиблий козак {1}", Change(rules.RoyalKilled), Change(rules.CossackDied));
		var status = lastDay < 0 ? NeedStatus.Bad : lastDay > 0 ? NeedStatus.Good : NeedStatus.Neutral;
		return new MoodNeed("battle", Text.Tr("Бої"), state, effects, lastDay, status);
	}

	private static MoodNeed Propaganda(Colony colony, float lastDay)
	{
		var rules = colony.Balance.Military.Happiness;
		string state = colony.PropagandaCaptures > 0
			? Text.TrN("Словом узято {0} будівлю", "Словом узято {0} будівлі", colony.PropagandaCaptures)
			: Text.Tr("Кобзарі ще не захоплювали");
		string effects = Text.Tr("будівля, взята словом, {0}", Change(rules.PropagandaCapture));
		return new MoodNeed("kobzar", Text.Tr("Слово кобзарів"), state, effects, lastDay, lastDay > 0 ? NeedStatus.Good : NeedStatus.Neutral);
	}
}
