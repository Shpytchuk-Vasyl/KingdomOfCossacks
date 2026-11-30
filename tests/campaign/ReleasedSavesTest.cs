using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Оновлення гри не губить збережень. У tests/campaign/saves/&lt;версія&gt;/ лежать файли, які записала випущена версія
/// (знімає tools/release_saves.ps1): незакінчена місія кожного регіону кампанії, вільна гра й прогрес кампанії.
/// Поточна гра мусить їх прочитати, відновити на тій самій карті (те саме зерно — той самий рельєф) і не загубити
/// жодного поля: усе, що було у файлі, повторний знімок відновленого міста містить з тим самим значенням.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ReleasedSavesTest
{
	private const string Folder = "res://tests/campaign/saves";
	/// <summary>Копія прогресу кампанії: CampaignState пише туди, звідки прочитав, а res:// чіпати не можна.</summary>
	private const string CampaignCopy = "user://test_released_campaign.json";
	/// <summary>Скільки розбіжностей показувати на файл: решта зазвичай наслідок першої.</summary>
	private const int MaxDiffs = 8;

	[After]
	public void Cleanup()
	{
		SaveFile.Remove(CampaignCopy);
		SaveFile.Remove(CampaignCopy + ".bad");
		GameSession.Instance.EndMission();
	}

	[TestCase]
	public void EveryReleaseHasSaves()
	{
		var versions = Versions().ToList();
		AssertThat(versions).IsNotEmpty();
		foreach (string version in versions)
		{
			var files = Files(version).ToList();
			AssertThat(files.Any(f => f.EndsWith("/campaign.json", System.StringComparison.Ordinal))).OverrideFailureMessage($"{version}: немає campaign.json").IsTrue();
			AssertThat(files.Any(f => f.EndsWith("/free_play.json", System.StringComparison.Ordinal))).OverrideFailureMessage($"{version}: немає free_play.json").IsTrue();
			AssertThat(files.Count(f => f.Contains("/mission_", System.StringComparison.Ordinal))).OverrideFailureMessage($"{version}: немає місій").IsGreater(0);
		}
	}

	/// <summary>
	/// Кожна збережена місія й вільна гра: читається, підходить до нинішніх даних, відновлюється на тій самій карті, а
	/// повторний знімок відновленого міста містить усе, що було у файлі.
	/// </summary>
	[TestCase(Timeout = 600000)]
	public void MissionsOfReleasesContinue()
	{
		var campaign = CampaignDef.Load();
		var balance = EconomyBalance.Load();
		var problems = new List<string>();
		foreach (string path in Versions().SelectMany(Files).Where(f => !f.EndsWith("/campaign.json", System.StringComparison.Ordinal)))
		{
			string json = FileAccess.GetFileAsString(path);
			MissionSave save;
			try
			{
				save = MissionSave.FromJson(json);
			}
			catch (System.Text.Json.JsonException error)
			{
				problems.Add($"{path}: не читається — {error.Message}");
				continue;
			}

			// Те, що гра перевіряє перед відновленням, — тут, щоб невдача не стерла чужого файла: ContinueSavedMission і
			// GameLoader видаляють збереження, що не підходить, а в тесті це user://mission.json розробника.
			var region = campaign.Regions.FirstOrDefault(r => r.Id == save.MissionId);
			if (save.Kind == MissionKind.Campaign && region is null)
			{
				problems.Add($"{path}: місії «{save.MissionId}» більше немає");
				continue;
			}
			var (width, height) = MapSize(save, region);
			if (!save.IsValid(balance, width, height, out string problem))
			{
				problems.Add($"{path}: не підходить до нинішніх даних — {problem}");
				continue;
			}

			AssertThat(GameSession.Instance.ContinueSavedMission(save)).IsTrue();
			using (var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true))
			{
				var colony = runner.Scene().GetNode<Colony>("Colony");
				colony.AutosaveEnabled = false;
				var restored = colony.CaptureSave();
				if (save.MapHash != 0 && restored.MapHash != save.MapHash)
					problems.Add($"{path}: те саме зерно дало іншу карту — будівлі гравця стануть не там, де стояли");
				var saved = JsonNode.Parse(json)!.AsObject();
				// Версію формату нова гра пише свою; відбиток карти перевірено вище.
				saved.Remove("version");
				saved.Remove("map_hash");
				problems.AddRange(Diff(saved, JsonNode.Parse(restored.ToJson()), "").Take(MaxDiffs).Select(d => $"{path}: {d}"));
			}
			GameSession.Instance.EndMission();
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Прогрес кампанії: читається з тими самими полями, і всі його регіони ще є в кампанії.</summary>
	[TestCase]
	public void CampaignProgressOfReleasesLoads()
	{
		var campaign = CampaignDef.Load();
		var problems = new List<string>();
		foreach (string path in Versions().SelectMany(Files).Where(f => f.EndsWith("/campaign.json", System.StringComparison.Ordinal)))
		{
			string json = FileAccess.GetFileAsString(path);
			SaveFile.Remove(CampaignCopy);
			AssertThat(SaveFile.Write(CampaignCopy, json)).IsTrue();
			var state = CampaignState.Load(CampaignCopy);
			if (!FileAccess.FileExists(CampaignCopy))
			{
				problems.Add($"{path}: не читається, гра відклала його як .bad");
				continue;
			}
			problems.AddRange(state.Conquered.Concat(state.RoyalReinforcements.Keys)
				.Where(id => campaign.Regions.All(r => r.Id != id))
				.Select(id => $"{path}: регіону «{id}» більше немає"));

			state.Save();
			var saved = JsonNode.Parse(json)!.AsObject();
			saved.Remove("Version");
			problems.AddRange(Diff(saved, JsonNode.Parse(FileAccess.GetFileAsString(CampaignCopy)), "").Take(MaxDiffs).Select(d => $"{path}: {d}"));
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>
	/// Розмір карти, який дасть GameLoader: у місії — з її карти (size, height), у вільній грі — з правил.
	/// Місія без розміру бере його зі сцени — тоді звіряємо з тим, що у файлі.
	/// </summary>
	private static (int Width, int Height) MapSize(MissionSave save, RegionDef? region)
	{
		if (save.Kind == MissionKind.FreePlay)
		{
			int tiles = FreePlayDef.Loaded.MapTiles((save.Rules ?? GameRules.Classic).MapSize);
			return (tiles, tiles);
		}
		return region?.Mission.Map?.Size is { } size ? (size, region.Mission.Map.Height ?? size) : (save.MapWidth, save.MapHeight);
	}

	/// <summary>
	/// Що з expected відновилось не так в actual: поля, яких немає чи які інші (шлях і обидва значення). Нові поля в
	/// actual — не розбіжність: гра могла навчитися зберігати більше.
	/// </summary>
	private static IEnumerable<string> Diff(JsonNode? expected, JsonNode? actual, string path)
	{
		switch (expected)
		{
			case JsonObject fields when actual is JsonObject other:
				foreach (var (key, value) in fields)
				{
					foreach (string diff in Diff(value, other[key], $"{path}.{key}"))
						yield return diff;
				}
				break;
			case JsonArray items when actual is JsonArray other && other.Count == items.Count:
				for (int i = 0; i < items.Count; i++)
				{
					foreach (string diff in Diff(items[i], other[i], $"{path}[{i}]"))
						yield return diff;
				}
				break;
			default:
				if (!JsonNode.DeepEquals(expected, actual))
					yield return $"{path}: було {Short(expected)}, стало {Short(actual)}";
				break;
		}
	}

	private static string Short(JsonNode? node)
	{
		string text = node?.ToJsonString() ?? "немає";
		return text.Length <= 80 ? text : text[..80] + "…";
	}

	private static IEnumerable<string> Versions()
	{
		using var dir = DirAccess.Open(Folder);
		return dir is null ? Enumerable.Empty<string>() : dir.GetDirectories().Order(System.StringComparer.Ordinal).ToList();
	}

	private static IEnumerable<string> Files(string version)
	{
		using var dir = DirAccess.Open($"{Folder}/{version}");
		return dir.GetFiles().Where(f => f.EndsWith(".json", System.StringComparison.Ordinal))
			.Order(System.StringComparer.Ordinal).Select(f => $"{Folder}/{version}/{f}").ToList();
	}
}
