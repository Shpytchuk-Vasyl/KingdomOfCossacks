using System;
using System.Collections.Generic;
using System.Linq;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Campaign;

/// <summary>Тип цілі місії; у JSON — snake_case: "resource", "build"…</summary>
public enum GoalType
{
	Resource,
	Build,
	Townies,
	Research,
	Happiness,
	Capture,
	Propaganda,
	/// <summary>Захопити всі коронні застави.</summary>
	Clear,
	/// <summary>Протриматися Amount днів.</summary>
	Survive,
	/// <summary>Мати Amount воїнів.</summary>
	Army,
	/// <summary>Висадити козаків із чайок Amount разів.</summary>
	Landings,
}

/// <summary>Ціль місії (чи перевірка тестової карти, чи крок порадниці).</summary>
public sealed class GoalDef
{
	public GoalType Type { get; init; }
	public string? Resource { get; init; }
	public string? Building { get; init; }
	/// <summary>Для build: будівля щонайменше цього рівня («покращте Каменоломню до Рудні» — level 2). Типово 1.</summary>
	public int Level { get; init; } = 1;
	public int Amount { get; init; }
	/// <summary>true — ціль «не більше Amount» (для тестових карт: «щастя впало до 60»).</summary>
	public bool Max { get; init; }

	public string Describe(EconomyBalance balance) => Max ? Text.Tr("{0} (щонайбільше)", DescribeWhat(balance)) : DescribeWhat(balance);

	private string DescribeWhat(EconomyBalance balance) => Type switch
	{
		GoalType.Resource => Text.Tr("Мати {0} × {1}", Amount, ResourceInfo.DisplayName(EconomyBalance.ParseResource(Resource!))),
		GoalType.Build when Level > 1 => Text.Tr("Покращити до «{0}» × {1}", balance.Get(Building!).Levels[Level - 1].Name, Amount),
		GoalType.Build => Text.Tr("Збудувати «{0}» × {1}", balance.Get(Building!).Name, Amount),
		GoalType.Townies => Text.Tr("Жителів: {0}", Amount),
		GoalType.Research => Text.Tr("Наука рівня {0}", Amount),
		GoalType.Happiness => Text.Tr("Настрій: {0}", Amount),
		GoalType.Capture => Text.Tr("Захопити будівель: {0}", Amount),
		GoalType.Propaganda => Text.Tr("Переконати кобзарями: {0}", Amount),
		GoalType.Clear => Text.Tr("Захопити всі коронні застави"),
		GoalType.Survive => Text.TrN("Протриматися {0} день", "Протриматися {0} дні", Amount),
		GoalType.Army => Text.Tr("Мати воїнів: {0}", Amount),
		GoalType.Landings => Text.Tr("Висадити козаків із чайок: {0}", Amount),
		_ => Type.ToString(),
	};

	public (bool Done, string Progress) Evaluate(Colony colony) => Type switch
	{
		GoalType.Resource => Check(colony.Stock.Get(EconomyBalance.ParseResource(Resource!)), Amount),
		GoalType.Build => Check(colony.Buildings.Count(b => b.Faction == colony.Team && b.Def.Id == Building
			&& b.State == BuildingState.Active && b.Level >= Level), Amount),
		GoalType.Townies => Check(colony.Townies.Count, Amount),
		GoalType.Research => Check(colony.ResearchLevel, Amount),
		GoalType.Happiness => Check(Godot.Mathf.FloorToInt(colony.Happiness), Amount),
		GoalType.Capture => Check(colony.Captures, Amount),
		GoalType.Propaganda => Check(colony.PropagandaCaptures, Amount),
		GoalType.Clear => (colony.RoyalAi.IsDefeated, colony.RoyalAi.IsDefeated ? Text.Tr("готово") : Text.Tr("застав лишилося {0}", colony.RoyalAi.OutpostCount)),
		GoalType.Survive => Check(colony.Day - 1, Amount),
		GoalType.Army => Check(colony.Battlefield.AllUnits.Count(u => u.Team == colony.Team && u.IsWarrior), Amount),
		GoalType.Landings => Check(colony.Battlefield.CossackLandings, Amount),
		_ => (true, ""),
	};

	private (bool, string) Check(int value, int target) =>
		Max ? (value <= target, $"{value} (≤ {target})") : (value >= target, $"{Math.Min(value, target)}/{target}");
}

/// <summary>Будівля, що стоїть на карті з самого початку, вже збудована й з працівниками.</summary>
public sealed class PrebuiltDef
{
	public string Building { get; init; } = "";
	public int Level { get; init; } = 1;
	public int Count { get; init; } = 1;
}

public sealed class MissionDef
{
	public MapOptions Map { get; init; } = new();
	/// <summary>Стартові ресурси; якщо не задано — як у вільній грі.</summary>
	public OrderedDictionary<string, int>? StartResources { get; init; }
	public int StartTownies { get; init; } = 3;
	/// <summary>Будівлі, які в цій місії не можна ставити (наприклад, табір — перемога лише словом).</summary>
	public List<string> Disabled { get; init; } = new();
	/// <summary>Коронний табір і напади; null — мирна місія.</summary>
	public RoyalDef? Royal { get; init; }
	public List<GoalDef> Goals { get; init; } = new();
	/// <summary>Скільки днів на виконання; 0 — без обмеження.</summary>
	public int TimeLimitDays { get; init; }
	/// <summary>Рівень науки на старті (замість прогресу кампанії); межа не нижча за нього.</summary>
	public int? ResearchLevel { get; init; }
	/// <summary>Готові будівлі навколо Ратуші. Якщо задано, Ратуша ставиться сама в центрі карти.</summary>
	public List<PrebuiltDef> Prebuilt { get; init; } = new();
	/// <summary>Загін біля Ратуші на старті: { "cossack": 3, "chaika": 1 }.</summary>
	public Dictionary<string, int> Army { get; init; } = new();
	/// <summary>
	/// Пільга навчання (Січ): до цього дня включно погода ясна (без дощу й бурі), а безхатні не псують настрою —
	/// новачок, що йде за порадами Ганни, не скочується в бунт, поки ставить перші хати. 0 — пільги немає.
	/// </summary>
	public int GentleDays { get; init; }
}

public sealed class RegionDef
{
	public string Id { get; init; } = "";
	private readonly string _name = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Name { get => KingdomOfCossacks.Text.Tr(_name); init => _name = value; }
	private readonly string _year = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Year { get => KingdomOfCossacks.Text.Tr(_year); init => _year = value; }
	/// <summary>Довгота й широта — для розміщення на карті України.</summary>
	public List<float> Lonlat { get; init; } = new() { 31, 49 };
	public List<string> Neighbors { get; init; } = new();
	public bool Start { get; init; }
	/// <summary>Звільнення фінального регіону завершує кампанію.</summary>
	public bool Final { get; init; }
	public bool Optional { get; init; }
	private readonly string _briefing = "";
	/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
	public string Briefing { get => KingdomOfCossacks.Text.Tr(_briefing); init => _briefing = value; }
	private readonly string _outro = "";
	/// <summary>Репліка порадниці після перемоги в місії (ключ перекладу; порожньо — без репліки).</summary>
	public string Outro { get => KingdomOfCossacks.Text.Tr(_outro); init => _outro = value; }
	private readonly string _defeat = "";
	/// <summary>Що додається до поразки за часом — чого саме не зробили (ключ перекладу; порожньо — нічого).</summary>
	public string Defeat { get => KingdomOfCossacks.Text.Tr(_defeat); init => _defeat = value; }
	/// <summary>Бонус на старті кожної наступної місії після звільнення регіону.</summary>
	public Dictionary<string, int> Bonus { get; init; } = new();
	public MissionDef Mission { get; init; } = new();
}

/// <summary>Фінал кампанії: заголовок, абзац-підсумок і прощальна репліка порадниці (усе — ключі перекладу).</summary>
public sealed class EpilogueDef
{
	private readonly string _heading = "";
	public string Heading { get => KingdomOfCossacks.Text.Tr(_heading); init => _heading = value; }
	private readonly string _text = "";
	public string Text { get => KingdomOfCossacks.Text.Tr(_text); init => _text = value; }
	private readonly string _farewell = "";
	public string Farewell { get => KingdomOfCossacks.Text.Tr(_farewell); init => _farewell = value; }
}

public sealed class CampaignDef : DataFile
{
	public const string DefaultPath = "res://data/campaign/campaign.json";

	/// <summary>Перемикач у project.godot: на карті України відкрито всі місії (для перевірки).</summary>
	public const string UnlockAllSetting = "game/campaign/unlock_all";

	/// <summary>
	/// Усі місії відкриті для перевірки, хоч і не звільнені: <c>game/campaign/unlock_all</c> у project.godot
	/// (Project Settings → Game → Campaign, з «Advanced Settings»). Прогрес кампанії не змінює — лише пускає в місію.
	/// </summary>
	public static bool UnlockAll => Godot.ProjectSettings.GetSetting(UnlockAllSetting, false).AsBool();

	public List<RegionDef> Regions { get; init; } = new();
	public EpilogueDef Epilogue { get; init; } = new();

	public RegionDef Get(string id) => Regions.First(r => r.Id == id);

	public bool AreNeighbors(RegionDef a, RegionDef b) => a.Neighbors.Contains(b.Id) || b.Neighbors.Contains(a.Id);

	public static CampaignDef Load(string path = DefaultPath) => Parse(DataJson.ReadText(path));

	public static CampaignDef Parse(string json) => DataJson.Parse<CampaignDef>(json, "кампанія");
}
