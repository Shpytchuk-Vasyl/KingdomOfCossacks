using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Campaign;

/// <summary>Що за гра збережена: вільна гра, місія кампанії чи тестова карта.</summary>
public enum MissionKind
{
	FreePlay,
	Campaign,
	TestMap,
}

/// <summary>
/// Знімок місії посеред гри: усе, щоб продовжити з того самого місця, коли Android вбив гру у фоні.
/// Пишеться в user://mission.json через System.Text.Json, як і прогрес кампанії.
/// Карта не пишеться клітинками: її відтворює те саме зерно, зберігається лише запас лісу.
/// Справи «в дорозі» не зберігаються: що житель ніс — повертається на склад чи в чергу майданчика,
/// бій починається заново з тими самими воїнами.
/// </summary>
public sealed class MissionSave
{
	/// <summary>
	/// Версія формату. Змінив поля несумісно — збільш: збереження, старіші за OldestVersion, відкидаються.
	/// 2 — товари лежать по складах (BuildingSave.Stock), у Stock лишилась скарбниця (золото).
	/// </summary>
	public const int CurrentVersion = 2;
	/// <summary>
	/// Найстаріша версія, яку ще можна прочитати. Версія 1 — один спільний склад у Stock:
	/// при відновленні ці товари лягають у Ратушу (Stockpile.Restore).
	/// </summary>
	public const int OldestVersion = 1;
	public const string DefaultPath = "user://mission.json";

	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
	};

	public int Version { get; set; } = CurrentVersion;
	public MissionKind Kind { get; set; }
	/// <summary>Регіон кампанії або тестова карта (за Kind).</summary>
	public string? MissionId { get; set; }
	/// <summary>Назва для кнопки «Продовжити».</summary>
	public string Title { get; set; } = "";
	public int Seed { get; set; }
	public int MapWidth { get; set; }
	public int MapHeight { get; set; }
	/// <summary>
	/// Відбиток рельєфу (<see cref="WorldMap.TerrainHash"/>): карта відтворюється із зерна, і так видно, чи після
	/// оновлення гри вийшла та сама. 0 — збереження старше за це поле.
	/// </summary>
	public uint MapHash { get; set; }
	/// <summary>Правила гри (вільна гра: розмір карти, складність, ліміти, шкода своїм); null — старе збереження, звичайні правила.</summary>
	public GameRules? Rules { get; set; }

	public int Day { get; set; }
	public float DayTimer { get; set; }
	public float Happiness { get; set; }
	public Weather Weather { get; set; }
	public int ResearchLevel { get; set; }
	public int ResearchPoints { get; set; }
	public int ResearchCap { get; set; }
	public bool ResearchCapWarned { get; set; }
	public int Captures { get; set; }
	public int PropagandaCaptures { get; set; }
	public int CossackLandings { get; set; }
	/// <summary>
	/// Скарбниця міста: золото (і товари, що ще чекали складу). Товари складів — у BuildingSave.Stock.
	/// У версії 1 тут був увесь склад разом з тим, що жителі несли в руках.
	/// </summary>
	public SortedDictionary<ResourceType, int> Stock { get; set; } = new();
	public List<MoodEntrySave> Mood { get; set; } = new();
	/// <summary>Запас дерева в кожній клітинці: індекс x + y × ширина.</summary>
	public int[] Wood { get; set; } = Array.Empty<int>();
	public MerchantSave Merchant { get; set; } = new();
	public RoyalAiSave Royal { get; set; } = new();
	public List<BuildingSave> Buildings { get; set; } = new();
	public List<TownieSave> Townies { get; set; } = new();
	public List<TownetteSave> Townettes { get; set; } = new();
	public List<UnitSave> Units { get; set; } = new();
	public List<FightSave> Fights { get; set; } = new();
	public AdvisorSave Advisor { get; set; } = new();

	/// <summary>Куди пишеться збереження; --save-file=user://… — окремий файл для перевірок.</summary>
	public static string Path => CommandLine.Value("--save-file") ?? DefaultPath;

	/// <summary>
	/// Автозбереження потрібне гравцеві. Автотести й запуски з --mission= / --testmap= його не чіпають,
	/// щоб не затерти збереження гравця, — хіба що задано окремий --save-file.
	/// </summary>
	public static bool Enabled =>
		CommandLine.Value("--save-file") is not null
		|| !(CommandLine.Has("--autotest") || CommandLine.Value("--mission") is not null || CommandLine.Value("--testmap") is not null);


	public string ToJson() => JsonSerializer.Serialize(this, Options);

	/// <summary>Читає знімок з тексту; пошкоджений чи старий формат — виняток JsonException.</summary>
	public static MissionSave FromJson(string json)
	{
		var save = JsonSerializer.Deserialize<MissionSave>(json, Options) ?? throw new JsonException("Порожнє збереження");
		if (save.Version < OldestVersion || save.Version > CurrentVersion)
			throw new JsonException($"Збереження версії {save.Version}, а гра читає {OldestVersion}–{CurrentVersion}");
		return save;
	}

	/// <summary>Записує через тимчасовий файл (<see cref="SaveFile.Write"/>): уб'ють гру посеред запису — лишиться попередній знімок.</summary>
	public void Write(string? path = null) => SaveFile.Write(path ?? Path, ToJson());

	/// <summary>Збережена місія або null. Пошкоджене чи старе збереження видаляється з попередженням — гра починається начисто.</summary>
	public static MissionSave? Load(string? path = null)
	{
		path ??= Path;
		if (!Godot.FileAccess.FileExists(path))
			return null;

		try
		{
			return FromJson(Godot.FileAccess.GetFileAsString(path));
		}
		catch (Exception error) when (error is JsonException or NotSupportedException or InvalidOperationException)
		{
			GD.PushWarning($"Збереження місії не читається, його відкинуто: {error.Message}");
			Delete(path);
			return null;
		}
	}

	public static void Delete(string? path = null) => SaveFile.Remove(path ?? Path);

	/// <summary>
	/// Чи підходить знімок до поточних даних і карти: будівлі й воїни існують, посилання не виходять за межі.
	/// Після оновлення гри (інший баланс) старе збереження так не зламає місію, а просто не відкриється.
	/// </summary>
	public bool IsValid(EconomyBalance balance, int mapWidth, int mapHeight, out string problem)
	{
		bool InBuildings(int index) => index >= -1 && index < Buildings.Count;
		var unknownBuilding = Buildings.FirstOrDefault(b => balance.Buildings.All(d => d.Id != b.Def));
		var badLevel = Buildings.FirstOrDefault(b => unknownBuilding is null && (b.Level < 1 || b.Level > balance.Get(b.Def).Levels.Count));
		problem = MapWidth != mapWidth || MapHeight != mapHeight || Wood.Length != mapWidth * mapHeight ? "інший розмір карти"
			: unknownBuilding is not null ? $"невідома будівля {unknownBuilding.Def}"
			: badLevel is not null ? $"будівля {badLevel.Def} не має рівня {badLevel.Level}"
			: Buildings.Any(b => b.X < 0 || b.Y < 0 || b.X >= mapWidth || b.Y >= mapHeight) ? "будівля за межами карти"
			: Buildings.GroupBy(b => (b.X, b.Y)).Any(g => g.Count() > 1) ? "дві будівлі в одній клітинці"
			: Units.FirstOrDefault(u => !balance.Military.Units.ContainsKey(u.Type)) is { } unit ? $"невідомий воїн {unit.Type}"
			: !Townies.All(t => InBuildings(t.Home) && InBuildings(t.Job))
				|| !Townettes.All(t => t.Home >= 0 && t.Home < Buildings.Count)
				|| !Units.All(u => InBuildings(u.Home))
				|| !Fights.All(f => f.Site >= 0 && f.Site < Buildings.Count && f.Attackers.Concat(f.Defenders).All(i => i >= 0 && i < Units.Count))
				? "посилання за межами списків"
			: "";
		return problem == "";
	}
}

public sealed record MoodEntrySave(float Day, MoodSource Source, float Amount);

public sealed class MerchantSave
{
	public bool IsPresent { get; set; }
	public float NextArrivalDay { get; set; }
	public float LeaveDay { get; set; }
	public SortedDictionary<ResourceType, int> Supply { get; set; } = new();
	public SortedDictionary<ResourceType, int> Demand { get; set; } = new();
}

public sealed class RoyalAiSave
{
	public float NextAttackDay { get; set; }
	public float NextSpawnDay { get; set; }
	public int Wave { get; set; }
}

public sealed class BuildingSave
{
	/// <summary>Id будівлі з балансу.</summary>
	public string Def { get; set; } = "";
	public int X { get; set; }
	public int Y { get; set; }
	public int Level { get; set; } = 1;
	public BuildingState State { get; set; }
	public bool IsUpgrading { get; set; }
	public Team Faction { get; set; }
	/// <summary>Матеріали, які ще треба принести на майданчик (разом з тими, що несли будівельники).</summary>
	public List<ResourceType> ToDeliver { get; set; } = new();
	public int Delivered { get; set; }
	public int Total { get; set; }
	public float BuildWork { get; set; }
	public int FieldGrain { get; set; }
	public float FieldRegrow { get; set; }
	public int ChoiceIndex { get; set; }
	public float StructureHp { get; set; }
	public BuildingWarning Warning { get; set; }
	public string WarningDetail { get; set; } = "";
	/// <summary>Товари на цьому складі (Ратуша, комора) разом з тим, що несли жителі поблизу.</summary>
	public SortedDictionary<ResourceType, int> Stock { get; set; } = new();
}

public sealed class TownieSave
{
	public float X { get; set; }
	public float Z { get; set; }
	/// <summary>Номер будівлі в Buildings; -1 — немає.</summary>
	public int Home { get; set; } = -1;
	public int Job { get; set; } = -1;
}

public sealed class TownetteSave
{
	public float X { get; set; }
	public float Z { get; set; }
	public int Home { get; set; }
	/// <summary>Що їли вдома минулого разу (null — ще не їли; у старих збереженнях поля немає).</summary>
	public ResourceType? LastMeal { get; set; }
}

public sealed class UnitSave
{
	/// <summary>Тип воїна з military.units.</summary>
	public string Type { get; set; } = "";
	public Team Team { get; set; }
	public int Home { get; set; } = -1;
	public float X { get; set; }
	public float Z { get; set; }
	public float Hp { get; set; }
	/// <summary>Чайка (номер у Units), з якою пливе цей десантник; -1 — ні з якою.</summary>
	public int Carrier { get; set; } = -1;
	/// <summary>Зараз на борту чайки (а не йде до неї чи б'ється на березі).</summary>
	public bool Aboard { get; set; }
	/// <summary>Воїн походу короля: коронний, без дому.</summary>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool King { get; set; }
	/// <summary>Ім'я чайки; в інших воїнів (і в старих збереженнях) — немає.</summary>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Name { get; set; }
}

/// <summary>Бій за будівлю: хто нападає й хто захищається (номери в Units).</summary>
public sealed class FightSave
{
	public int Site { get; set; }
	public Team AttackerTeam { get; set; }
	public List<int> Attackers { get; set; } = new();
	public List<int> Defenders { get; set; } = new();
	/// <summary>Сполох у цьому бою вже був; у старих збереженнях поля немає — false.</summary>
	public bool Alarmed { get; set; }
}

public sealed class AdvisorSave
{
	public int Step { get; set; }
	public List<string> ShownTips { get; set; } = new();
}
