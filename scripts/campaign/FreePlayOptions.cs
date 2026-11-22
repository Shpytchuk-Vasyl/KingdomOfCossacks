using System;
using Godot;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Що гравець вибрав на сторінці «Вільна гра»: розмір карти, складність, необмежене будівництво, великі бої
/// (шкода своїм у вільній грі завжди ввімкнена, <see cref="GameRules.FreePlayDefault"/>). Пам'ятається між запусками в user://free_play.cfg (ConfigFile), як і налаштування.
/// Автотести, знімки й тестові карти файл не читають і не пишуть (<see cref="Settings.Persistent"/>) —
/// для них діють <see cref="GameRules.FreePlayDefault"/> і прапорці запуску.
/// </summary>
public static class FreePlayOptions
{
	public const string FilePath = "user://free_play.cfg";
	private const string Section = "free_play";

	private static GameRules? _rules;

	/// <summary>Останній вибір гравця (або типовий, якщо ще не вибирав).</summary>
	public static GameRules Rules
	{
		get => _rules ??= Read();
		set
		{
			_rules = value;
			Write(value);
		}
	}

	private static GameRules Read()
	{
		var rules = GameRules.FreePlayDefault;
		if (!Settings.Persistent)
			return rules;
		var file = new ConfigFile();
		if (file.Load(FilePath) != Error.Ok)
			return rules;
		return rules with
		{
			MapSize = ReadEnum(file, "map_size", rules.MapSize),
			Difficulty = ReadEnum(file, "difficulty", rules.Difficulty),
			UnlimitedBuilding = file.GetValue(Section, "unlimited_building", rules.UnlimitedBuilding).AsBool(),
			BigBattles = file.GetValue(Section, "big_battles", rules.BigBattles).AsBool(),
			AiRivals = Math.Clamp(file.GetValue(Section, "ai_rivals", rules.AiRivals).AsInt32(), 0, 3),
			Royals = file.GetValue(Section, "royals", rules.Royals).AsBool(),
		};
	}

	private static T ReadEnum<T>(ConfigFile file, string key, T fallback) where T : struct, Enum =>
		Enum.TryParse<T>(file.GetValue(Section, key, "").AsString(), ignoreCase: true, out var value) ? value : fallback;

	private static void Write(GameRules rules)
	{
		if (!Settings.Persistent)
			return;
		var file = new ConfigFile();
		file.SetValue(Section, "map_size", rules.MapSize.ToString().ToLowerInvariant());
		file.SetValue(Section, "difficulty", rules.Difficulty.ToString().ToLowerInvariant());
		file.SetValue(Section, "unlimited_building", rules.UnlimitedBuilding);
		file.SetValue(Section, "big_battles", rules.BigBattles);
		file.SetValue(Section, "ai_rivals", rules.AiRivals);
		file.SetValue(Section, "royals", rules.Royals);
		var error = file.Save(FilePath);
		if (error != Error.Ok)
			GD.PushWarning($"[вільна гра] не вдалося записати {FilePath}: {error}");
	}
}
