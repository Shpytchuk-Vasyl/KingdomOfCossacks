using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Campaign;

public enum MapSize
{
	Small,
	Medium,
	Large,
}

public enum Difficulty
{
	Easy,
	Normal,
	Hard,
}

/// <summary>
/// Правила однієї гри. У вільній грі їх вибирає гравець на сторінці «Вільна гра» (<see cref="FreePlayOptions"/>),
/// у кампанії й на тестових картах — <see cref="Classic"/> (тестова карта може задати свої в "rules").
/// Пишуться в збереження місії, тож «Продовжити» грає за тими самими правилами.
/// Що означають числа (розмір карти, складність, великі бої) — data/balance/free_play.json.
/// </summary>
public sealed record GameRules
{
	public MapSize MapSize { get; init; } = MapSize.Medium;
	public Difficulty Difficulty { get; init; } = Difficulty.Normal;
	/// <summary>Будівель кожного виду — скільки завгодно (крім Ратуші): ліміти за рівнем Ратуші не діють.</summary>
	public bool UnlimitedBuilding { get; init; }
	/// <summary>Вибір гравця «Великі бої»; діє лише разом з необмеженим будівництвом (<see cref="HasBigBattles"/>).</summary>
	public bool BigBattles { get; init; }
	/// <summary>Свої шкодять своїм: ядро б'є всіх у радіусі вибуху, куля — першого, в кого влучила.</summary>
	public bool FriendlyFire { get; init; }
	/// <summary>Протистояння: скільки штучних суперників (0–3) — кожен своє козацьке місто на тій самій карті.</summary>
	public int AiRivals { get; init; }
	/// <summary>Чи є на карті Корона. У протистоянні її можна прибрати — тоді лише міста гравців.</summary>
	public bool Royals { get; init; } = true;
	/// <summary>
	/// «Багатий старт» для перевірок — у «Тестовій мережевій грі» (<see cref="Net.NetSession.TestGame"/>): кожне місто
	/// одразу з наукою, будівлями, загоном і запасами (free_play.json → rich_start, <see cref="RichStartDef"/>).
	/// </summary>
	public bool RichStart { get; init; }

	/// <summary>Протистояння: на карті кілька козацьких міст.</summary>
	[JsonIgnore] public bool IsVersus => AiRivals > 0;

	/// <summary>Коронне військо велике: увімкнено «Великі бої» й необмежене будівництво.</summary>
	[JsonIgnore] public bool HasBigBattles => UnlimitedBuilding && BigBattles;

	/// <summary>Звичайні правила: як у кампанії (середня карта, звичайний ворог, ліміти будівель, без шкоди своїм).</summary>
	public static readonly GameRules Classic = new();

	/// <summary>Типові правила вільної гри, поки гравець нічого не вибрав. Шкода своїм у вільній грі — завжди (перемикача нема).</summary>
	public static readonly GameRules FreePlayDefault = new() { FriendlyFire = true };

	/// <summary>
	/// Прапорці запуску поверх правил (для автотестів і знімків): --map-size=small|medium|large,
	/// --difficulty=easy|normal|hard, --unlimited, --big-battles, --friendly-fire=on|off, --rivals=0–3 (протистояння),
	/// --no-royals (без Корони), --rich-start (багатий старт — для замірів наодинці; у мережевій грі прапорці правил
	/// не діють, там його вмикає «Тестова мережева гра»).
	/// </summary>
	public GameRules WithCommandLine()
	{
		var rules = this;
		if (ParseEnum<MapSize>(CommandLine.Value("--map-size")) is { } size)
			rules = rules with { MapSize = size };
		if (ParseEnum<Difficulty>(CommandLine.Value("--difficulty")) is { } difficulty)
			rules = rules with { Difficulty = difficulty };
		if (CommandLine.Has("--unlimited"))
			rules = rules with { UnlimitedBuilding = true };
		if (CommandLine.Has("--big-battles"))
			rules = rules with { UnlimitedBuilding = true, BigBattles = true };
		if (CommandLine.Value("--friendly-fire") is { } fire)
			rules = rules with { FriendlyFire = fire != "off" };
		if (int.TryParse(CommandLine.Value("--rivals"), out int rivals))
			rules = rules with { AiRivals = Math.Clamp(rivals, 0, 3) };
		if (CommandLine.Has("--no-royals"))
			rules = rules with { Royals = false };
		if (CommandLine.Has("--rich-start"))
			rules = rules with { RichStart = true };
		return rules;
	}

	private static T? ParseEnum<T>(string? value) where T : struct, Enum =>
		Enum.TryParse<T>(value, ignoreCase: true, out var parsed) ? parsed : null;
}

/// <summary>«Багатий старт» (free_play.json → rich_start): з чим кожне місто починає гру для перевірок.</summary>
public sealed class RichStartDef
{
	public int ResearchLevel { get; init; }
	public int Townies { get; init; }
	/// <summary>Будівлі довкола Ратуші по черзі; рівень — найвищий, що дозволяє наука.</summary>
	public List<RichBuildingDef> Buildings { get; init; } = new();
	public Dictionary<string, int> Army { get; init; } = new();
	public Dictionary<string, int> Resources { get; init; } = new();
}

public sealed class RichBuildingDef
{
	public string Building { get; init; } = "";
	public int Count { get; init; } = 1;
}

/// <summary>Як складність міняє коронне військо (множники до "royal" з economy.json).</summary>
public sealed class DifficultyDef
{
	/// <summary>Множник днів: перший напад, проміжок між нападами, набір воїнів. Більше — повільніше.</summary>
	public float Days { get; init; } = 1f;
	/// <summary>Множник кількості: ліміт війська, стартові воїни, нападники в хвилі, ріст хвилі.</summary>
	public float Troops { get; init; } = 1f;
	/// <summary>Коронні застави щонайменше цього рівня: на важкій — 2-го.</summary>
	public int OutpostLevel { get; init; } = 1;
}

/// <summary>«Великі бої»: у скільки разів більша Корона (поверх складності).</summary>
public sealed class BigBattlesDef
{
	[JsonRequired] public float Troops { get; init; }
	[JsonRequired] public int Camp { get; init; }
	[JsonRequired] public float Garrison { get; init; }
	[JsonRequired] public float MaxPerAttack { get; init; }
}

/// <summary>Числа вільної гри з data/balance/free_play.json: розміри карт, складність, великі бої.</summary>
public sealed class FreePlayDef : DataFile
{
	public const string DefaultPath = "res://data/balance/free_play.json";

	[JsonRequired] public Dictionary<MapSize, int> MapSizes { get; init; } = new();
	[JsonRequired] public Dictionary<Difficulty, DifficultyDef> Difficulty { get; init; } = new();
	[JsonRequired] public BigBattlesDef BigBattles { get; init; } = new();
	[JsonRequired] public RichStartDef RichStart { get; init; } = new();

	private static FreePlayDef? _loaded;

	/// <summary>Дані з файлу; читаються один раз за запуск.</summary>
	public static FreePlayDef Loaded => _loaded ??= Load();

	public static FreePlayDef Load(string path = DefaultPath) =>
		DataJson.Parse<FreePlayDef>(DataJson.ReadText(path), "вільна гра");

	/// <summary>Сторона карти в клітинках для цього розміру (немає в даних — 40, як у кампанії).</summary>
	public int MapTiles(MapSize size) => MapSizes.GetValueOrDefault(size, 40);

	/// <summary>Скільки воїнів можна послати в один напад: з балансу, а з великими боями — більше.</summary>
	public int MaxPerAttack(int baseValue, GameRules rules) =>
		rules.HasBigBattles ? Mathf.RoundToInt(baseValue * BigBattles.MaxPerAttack) : baseValue;

	/// <summary>
	/// Коронне військо за правилами: складність міняє дні й кількість, великі бої — ще й кількість, табір і залоги.
	/// Звичайна складність без великих боїв повертає той самий об'єкт.
	/// </summary>
	public RoyalDef Apply(RoyalDef royal, GameRules rules)
	{
		var difficulty = Difficulty.GetValueOrDefault(rules.Difficulty) ?? new DifficultyDef();
		bool big = rules.HasBigBattles;
		if (!big && difficulty.Days == 1f && difficulty.Troops == 1f && difficulty.OutpostLevel <= 1)
			return royal;

		float troops = difficulty.Troops * (big ? BigBattles.Troops : 1f);
		int Scale(int value, int min) => Math.Max(min, Mathf.RoundToInt(value * troops));
		return royal with
		{
			FirstAttackDay = royal.FirstAttackDay * difficulty.Days,
			AttackIntervalDays = royal.AttackIntervalDays * difficulty.Days,
			AttackersPerWave = Scale(royal.AttackersPerWave, 1),
			WaveGrowth = Scale(royal.WaveGrowth, 0),
			TroopLimit = Scale(royal.TroopLimit, 1),
			SpawnIntervalDays = royal.SpawnIntervalDays * difficulty.Days,
			StartTroops = Scale(royal.StartTroops, 0),
			Camp = big ? Enumerable.Repeat(royal.Camp, Math.Max(1, BigBattles.Camp)).SelectMany(c => c).ToList() : royal.Camp,
			GarrisonScale = royal.GarrisonScale * (big ? BigBattles.Garrison : 1f),
			OutpostLevels = royal.OutpostLevels.Select(level => Math.Max(level, difficulty.OutpostLevel)).ToList(),
		};
	}
}
