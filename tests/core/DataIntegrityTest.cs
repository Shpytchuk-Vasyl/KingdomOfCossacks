using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using GdUnit4;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Перевіряє, що руками написані economy.json і campaign.json узгоджені між собою:
/// усі посилання на будівлі, ресурси, воїнів і регіони існують, ланцюжки не обриваються.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class DataIntegrityTest
{
	private EconomyBalance _balance = null!;
	private CampaignDef _campaign = null!;

	[Before]
	public void Load()
	{
		_balance = EconomyBalance.Load();
		_campaign = CampaignDef.Load();
	}

	[TestCase]
	public void ResearchLevelsAreWithinLimitAndGrow()
	{
		var problems = new List<string>();
		foreach (var building in _balance.Buildings)
		{
			for (int i = 0; i < building.Levels.Count; i++)
			{
				int research = building.Levels[i].Research;
				if (research > _balance.MaxResearchLevel)
					problems.Add($"{building.Id} рівень {i + 1}: наука {research} > {_balance.MaxResearchLevel}");
				if (i > 0 && research < building.Levels[i - 1].Research)
					problems.Add($"{building.Id} рівень {i + 1}: наука менша, ніж на попередньому");
			}
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Наука дорожчає до 6-го рівня, далі кожен рівень коштує, як 6-й.</summary>
	[TestCase]
	public void ResearchStopsGettingDearerAfterLevelSix()
	{
		AssertThat(_balance.ResearchCost(1)).IsEqual(2);
		AssertThat(_balance.ResearchCost(5)).IsEqual(10);
		AssertThat(_balance.ResearchCost(6)).IsEqual(12);
		AssertThat(_balance.ResearchCost(7)).IsEqual(12);
		AssertThat(_balance.ResearchCost(_balance.MaxResearchLevel)).IsEqual(12);
	}

	/// <summary>Зерно купець бере без обмежень, як і мед.</summary>
	[TestCase]
	public void MerchantBuysAnyGrain() =>
		AssertThat(_balance.Merchant.ParsedGoods[ResourceType.Grain].Demand).IsLess(0);

	/// <summary>Базові будівлі смуги будівництва (build_first) існують і не повторюються.</summary>
	[TestCase]
	public void BuildFirstNamesRealBuildings()
	{
		var ids = _balance.Buildings.Select(b => b.Id).ToHashSet();
		AssertThat(string.Join(", ", _balance.BuildFirst.Where(id => !ids.Contains(id)))).IsEmpty();
		AssertThat(_balance.BuildFirst.Distinct().Count()).IsEqual(_balance.BuildFirst.Count);
		AssertThat(_balance.BuildFirst).Contains("settlement", "lumberman");
	}

	/// <summary>Кожен ресурс, який щось споживає, хтось виробляє, продає купець або дають на старті.</summary>
	[TestCase]
	public void EveryInputHasASource()
	{
		var produced = _balance.Buildings
			.Where(b => !b.RoyalOnly)
			.SelectMany(b => b.Levels)
			.SelectMany(l => l.Productions)
			.Where(p => !p.IsUnit && !p.IsResearch)
			.Select(p => p.OutputType)
			.Concat(_balance.Merchant.ParsedGoods.Keys)
			.ToHashSet();
		var needed = _balance.Buildings
			.SelectMany(b => b.Levels.SelectMany(l => l.Costs.Keys.Concat(l.Productions.SelectMany(p => p.InputCosts.Keys))))
			.Distinct()
			.Where(r => r != ResourceType.Gold && !produced.Contains(r));
		AssertThat(string.Join(", ", needed)).IsEmpty();
	}

	/// <summary>
	/// Хатам потрібні дві харчові будівлі, тож у кожній місії має бути з чого зробити дві страви без науки —
	/// рибальня й ферма не заборонені (береги для рибальні на кожній карті перевіряє MissionMapsTest).
	/// </summary>
	[TestCase]
	public void EveryMissionAllowsTwoFoods()
	{
		var hut = _balance.Get("settlement").Levels[0];
		var foodBuildings = new[] { BuildingIds.FishingHut, BuildingIds.Farm };
		var foods = foodBuildings
			.SelectMany(id => _balance.Get(id).Levels[0].Productions.Select(p => p.OutputType))
			.Intersect(hut.Meals.Select(m => m.FoodType))
			.ToList();
		AssertThat(foods.Count).IsGreaterEqual(2);
		var problems = _campaign.Regions
			.SelectMany(r => foodBuildings.Where(id => r.Mission.Disabled.Contains(id)).Select(id => $"{r.Id}: заборонено {id}"));
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Id, на які код посилається напряму (BuildingIds, UnitIds), є в балансі.</summary>
	[TestCase]
	public void IdsUsedInCodeExist()
	{
		var problems = BuildingIds.All.Where(id => _balance.Buildings.All(b => b.Id != id)).Select(id => $"будівля {id}")
			.Concat(UnitIds.All.Where(id => !_balance.Military.Units.ContainsKey(id)).Select(id => $"воїн {id}"));
		AssertThat(string.Join(", ", problems)).IsEmpty();
	}

	/// <summary>
	/// Списки All повні: кожна константа-id з BuildingIds і UnitIds є у своєму All (крім мішені полігона — її в балансі
	/// немає). Бо IdsUsedInCodeExist перевіряє лише те, що в All, і забута там константа тихо випадає з перевірки.
	/// </summary>
	[TestCase]
	public void AllListsEveryIdConstant()
	{
		static IEnumerable<string> Constants(System.Type type) => type
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(f => f.IsLiteral && f.FieldType == typeof(string))
			.Select(f => (string)f.GetRawConstantValue()!);
		var missing = Constants(typeof(BuildingIds)).Except(BuildingIds.All)
			.Concat(Constants(typeof(UnitIds)).Where(id => id != UnitIds.Target).Except(UnitIds.All));
		AssertThat(string.Join(", ", missing)).IsEmpty();
	}

	[TestCase]
	public void UnitReferencesExist()
	{
		var units = _balance.Military.Units;
		var problems = units
			.SelectMany(u => u.Value.BonusVs.Keys.Where(k => !units.ContainsKey(k)).Select(k => $"{u.Key}.bonus_vs: {k}"))
			.Concat(_balance.Royal.Recruit.Keys.Where(k => !units.ContainsKey(k)).Select(k => $"royal.recruit: {k}"))
			.Concat(_balance.Royal.Camp.Where(id => _balance.Buildings.All(b => b.Id != id)).Select(id => $"royal.camp: {id}"))
			.Concat(OutpostLevelProblems(_balance.Royal, "royal"))
			.ToList();
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Кожну будівлю гравця видно в меню будівництва, а значки категорій існують.</summary>
	[TestCase]
	public void EveryBuildingIsInABuildCategory()
	{
		var categories = _balance.Categories.Select(c => c.Id).ToHashSet();
		var problems = _balance.Buildings
			.Where(b => !b.RoyalOnly && !categories.Contains(b.Category))
			.Select(b => $"{b.Id}: категорія «{b.Category}»")
			.Concat(_balance.Categories.Where(c => !Godot.ResourceLoader.Exists($"{UI.Icons.Folder}{c.Icon}.svg")).Select(c => $"{c.Id}: немає значка {c.Icon}"));
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	[TestCase]
	public void CampaignHasOneStartAndAFinal()
	{
		AssertThat(_campaign.Regions.Count(r => r.Start)).IsEqual(1);
		AssertThat(_campaign.Regions.Any(r => r.Final)).IsTrue();
	}

	[TestCase]
	public void EveryRegionIsReachableFromStart()
	{
		var ids = _campaign.Regions.Select(r => r.Id).ToHashSet();
		var badNeighbors = _campaign.Regions.SelectMany(r => r.Neighbors.Where(n => !ids.Contains(n)).Select(n => $"{r.Id} → {n}"));
		AssertThat(string.Join(", ", badNeighbors)).IsEmpty();

		var reached = new HashSet<RegionDef> { _campaign.Regions.Single(r => r.Start) };
		var queue = new Queue<RegionDef>(reached);
		while (queue.Count > 0)
		{
			var region = queue.Dequeue();
			foreach (var next in _campaign.Regions.Where(o => _campaign.AreNeighbors(region, o) && reached.Add(o)))
				queue.Enqueue(next);
		}
		AssertThat(string.Join(", ", _campaign.Regions.Except(reached).Select(r => r.Id))).IsEmpty();
	}

	[TestCase]
	public void MissionsReferToExistingThings()
	{
		var problems = new List<string>();
		foreach (var region in _campaign.Regions)
		{
			problems.AddRange(ResourceProblems(region.Bonus.Keys, $"{region.Id}.bonus"));
			problems.AddRange(MissionProblems(region.Mission, region.Mission.Goals, region.Id));
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	[TestCase]
	public void TestMapsReferToExistingThings()
	{
		var maps = TestMapsDef.Load();
		var problems = maps.Maps.SelectMany(m => MissionProblems(m.Mission, m.Checks, $"test_maps.{m.Id}")).ToList();
		problems.AddRange(maps.Maps.GroupBy(m => m.Id).Where(g => g.Count() > 1).Select(g => $"test_maps: повторюється id {g.Key}"));
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Навчання порадниці — для справжніх місій, з відомими подіями й умовами підказок.</summary>
	[TestCase]
	public void AdvisorReferencesExistingThings()
	{
		var advisor = UI.AdvisorDef.Load();
		var problems = new List<string>();
		var regions = _campaign.Regions.Select(r => r.Id).ToHashSet();
		problems.AddRange(advisor.Missions.Keys.Where(id => !regions.Contains(id)).Select(id => $"advisor.missions: немає регіону {id}"));
		foreach (var (mission, steps) in advisor.Missions)
		{
			problems.AddRange(steps.Where(s => s.Event is not null && !UI.AdvisorDef.Events.Contains(s.Event)).Select(s => $"{mission}: невідома подія {s.Event}"));
			var goals = steps.SelectMany(s => new[] { s.Done, s.After }).OfType<GoalDef>().ToList();
			if (goals.Count > 0)
				problems.AddRange(MissionProblems(new MissionDef(), goals, $"advisor.{mission}"));
		}
		problems.AddRange(advisor.Tips.Where(t => !UI.Advisor.Conditions.ContainsKey(t.When)).Select(t => $"advisor.tips: невідома умова {t.When}"));
		// «build» — кнопка «Показати» відкриває меню будівництва на цій будівлі: вона має бути, і не коронна.
		var buildable = _balance.Buildings.Where(b => !b.RoyalOnly && b.Id != BuildingIds.GuildHall).Select(b => b.Id).ToHashSet();
		var builds = advisor.Tips.Select(t => (t.Build, Where: $"advisor.tips.{t.When}"))
			.Concat(advisor.Missions.SelectMany(m => m.Value.Select((s, i) => (s.Build, Where: $"advisor.{m.Key}[{i}]"))));
		problems.AddRange(builds.Where(b => b.Build is not null && !buildable.Contains(b.Build)).Select(b => $"{b.Where}: немає будівлі {b.Build}"));
		// «select» — «Показати» веде до нашої такої будівлі: теж має бути й не коронна.
		problems.AddRange(advisor.Missions.SelectMany(m => m.Value.Select((s, i) => (s.Select, Where: $"advisor.{m.Key}[{i}]")))
			.Where(s => s.Select is not null && !buildable.Contains(s.Select)).Select(s => $"{s.Where}: select — немає будівлі {s.Select}"));
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Одруківка в назві поля JSON — помилка, а не тихо пропущене значення.</summary>
	[TestCase]
	public void UnknownJsonFieldIsAnError() =>
		AssertThrown(() => EconomyBalance.Parse(BalanceJson().Replace("\"day_seconds\"", "\"day_secnds\"", System.StringComparison.Ordinal)))
			.IsInstanceOf<JsonException>();

	/// <summary>"$schema" — шлях до схеми для редактора — дозволено лише в корені файлу; глибше це невідоме поле.</summary>
	[TestCase]
	public void SchemaKeyIsAllowedOnlyAtTheRoot()
	{
		AssertThat(EconomyBalance.Parse(BalanceJson()).Schema).IsEqual("./economy.schema.json");
		AssertThrown(() => EconomyBalance.Parse(BalanceJson().Replace("\"horses\": {", "\"horses\": { \"$schema\": \"x\",", System.StringComparison.Ordinal)))
			.IsInstanceOf<JsonException>();
	}

	/// <summary>Кожен файл даних прив'язаний до схеми поруч: "$schema" — "./назва.schema.json", і такий файл є.</summary>
	[TestCase]
	public void EveryDataFileNamesItsSchema()
	{
		var files = new (string Path, DataFile Def)[]
		{
			(EconomyBalance.DefaultPath, _balance),
			(CampaignDef.DefaultPath, _campaign),
			(FreePlayDef.DefaultPath, FreePlayDef.Load()),
			(UI.AdvisorDef.DefaultPath, UI.AdvisorDef.Load()),
			(Visual.ModelsDef.DefaultPath, Visual.ModelLibrary.Def),
			(TestMapsDef.DefaultPath, TestMapsDef.Load()),
		};
		var problems = new List<string>();
		foreach (var (path, def) in files)
		{
			int slash = path.LastIndexOf('/');
			string schema = path[(slash + 1)..].Replace(".json", ".schema.json", System.StringComparison.Ordinal);
			if (def.Schema != "./" + schema)
				problems.Add($"{path}: \"$schema\" — «{def.Schema}», а має бути «./{schema}»");
			else if (!Godot.FileAccess.FileExists($"{path[..slash]}/{schema}"))
				problems.Add($"{path}: немає схеми {schema}");
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Одруківка в значенні переліку («chioce» замість «choice») — теж помилка.</summary>
	[TestCase]
	public void UnknownEnumValueIsAnError() =>
		AssertThrown(() => EconomyBalance.Parse(BalanceJson().Replace("\"production_mode\": \"choice\"", "\"production_mode\": \"chioce\"", System.StringComparison.Ordinal)))
			.IsInstanceOf<JsonException>();

	/// <summary>
	/// Число балансу, якого немає в JSON, — помилка, а не тихо ввімкнене правило з числом із коду. Ключ двічі в ціні —
	/// теж помилка: інакше одне зі значень мовчки загубилося б.
	/// </summary>
	[TestCase]
	public void MissingOrRepeatedBalanceNumberIsAnError()
	{
		string json = BalanceJson();
		AssertThat(EconomyBalance.Parse(json).DaySeconds).IsGreater(0f);
		foreach (string line in new[] { "\"day_seconds\": ", "\"meal_interval_seconds\": ", "\"first_attack_day\": ", "\"monotonous_meal\": " })
		{
			int at = json.IndexOf(line, System.StringComparison.Ordinal);
			int end = json.IndexOf('\n', at);
			string without = json.Remove(at, end - at + 1);
			AssertThrown(() => EconomyBalance.Parse(without)).IsInstanceOf<JsonException>();
		}
		AssertThrown(() => EconomyBalance.Parse(json.Replace("\"wood\": 5,", "\"wood\": 5, \"wood\": 6,", System.StringComparison.Ordinal)))
			.IsInstanceOf<JsonException>();
	}

	private static string BalanceJson() => DataJson.ReadText(EconomyBalance.DefaultPath);

	private List<string> MissionProblems(MissionDef mission, List<GoalDef> goals, string where)
	{
		var buildings = _balance.Buildings.Select(b => b.Id).ToHashSet();
		var units = _balance.Military.Units;
		var problems = new List<string>();
		problems.AddRange(mission.Disabled.Where(id => !buildings.Contains(id)).Select(id => $"{where}.disabled: {id}"));
		problems.AddRange(ResourceProblems(mission.StartResources?.Keys ?? Enumerable.Empty<string>(), $"{where}.start_resources"));
		problems.AddRange(mission.Prebuilt.Where(p => !buildings.Contains(p.Building)).Select(p => $"{where}.prebuilt: {p.Building}"));
		problems.AddRange(mission.Prebuilt
			.Where(p => buildings.Contains(p.Building) && (p.Level < 1 || p.Level > _balance.Get(p.Building).Levels.Count))
			.Select(p => $"{where}.prebuilt: {p.Building} не має рівня {p.Level}"));
		problems.AddRange(mission.Army.Keys.Where(u => !units.ContainsKey(u)).Select(u => $"{where}.army: {u}"));
		if (mission.Royal is { } royal)
		{
			problems.AddRange(royal.Camp.Where(id => !buildings.Contains(id)).Select(id => $"{where}.royal.camp: {id}"));
			problems.AddRange(royal.Recruit.Keys.Where(u => !units.ContainsKey(u)).Select(u => $"{where}.royal.recruit: {u}"));
			problems.AddRange(OutpostLevelProblems(royal, $"{where}.royal"));
		}
		if (goals.Count == 0)
			problems.Add($"{where}: немає цілей");
		foreach (var goal in goals)
		{
			// Невідомий тип цілі — помилка ще під час читання JSON (перелік GoalType).
			if (goal.Type == GoalType.Build && !buildings.Contains(goal.Building ?? ""))
				problems.Add($"{where}: ціль на невідому будівлю {goal.Building}");
			else if (goal.Type == GoalType.Build && (goal.Level < 1 || goal.Level > _balance.Get(goal.Building!).Levels.Count))
				problems.Add($"{where}: «{goal.Building}» не має рівня {goal.Level}");
			if (goal.Type == GoalType.Resource)
				problems.AddRange(ResourceProblems(new[] { goal.Resource ?? "" }, $"{where}.goal"));
		}
		return problems;
	}

	/// <summary>Рівні коронних застав — лише ті, що є в балансі.</summary>
	private IEnumerable<string> OutpostLevelProblems(RoyalDef royal, string where)
	{
		int levels = _balance.Get(BuildingIds.RoyalBarracks).Levels.Count;
		return royal.OutpostLevels.Where(l => l < 1 || l > levels).Select(l => $"{where}.outpost_levels: застава не має рівня {l}");
	}

	private static IEnumerable<string> ResourceProblems(IEnumerable<string> names, string where) =>
		names.Where(n => !System.Enum.TryParse<ResourceType>(n, ignoreCase: true, out _)).Select(n => $"{where}: невідомий ресурс {n}");
}
