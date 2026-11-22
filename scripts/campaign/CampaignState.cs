using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Прогрес кампанії між місіями: звільнені регіони, наука, бонус золота від монети долі,
/// посилення коронних залог і козаки, що йдуть у наступну місію. Зберігається в user://campaign.json.
/// </summary>
public sealed class CampaignState
{
	/// <summary>
	/// Версія формату. Змінив поля несумісно — збільш: файл поза межами <see cref="OldestVersion"/>…CurrentVersion
	/// не читається й відкладається як «.bad», як пошкоджений.
	/// </summary>
	public const int CurrentVersion = 1;
	/// <summary>Найстаріша версія, яку ще можна прочитати.</summary>
	public const int OldestVersion = 1;
	/// <summary>Версія файлу без поля Version.</summary>
	private const int UnversionedFile = 1;
	public const string DefaultPath = "user://campaign.json";
	private const int MaxReserve = 3;
	private const float FateFavourChance = 0.7f;
	private const int FateGold = 10;
	private static readonly JsonSerializerOptions SaveOptions = new() { WriteIndented = true };

	/// <summary>
	/// Версія формату у файлі: без поля — <see cref="UnversionedFile"/>, а не CurrentVersion, щоб після нової версії
	/// файл без поля не видавав себе за новий. <see cref="Save"/> пише CurrentVersion.
	/// </summary>
	public int Version { get; set; } = UnversionedFile;
	public List<string> Conquered { get; set; } = new();
	public int ResearchLevel { get; set; }
	public int ResearchPoints { get; set; }
	/// <summary>Монета долі: золото, яке додається на старті кожної наступної місії.</summary>
	public int BonusGold { get; set; }
	/// <summary>Монета долі: скільки додаткових жовнірів Корона поставила в регіоні.</summary>
	public Dictionary<string, int> RoyalReinforcements { get; set; } = new();
	/// <summary>Козаки, що вижили в попередній місії й прийдуть на старт наступної.</summary>
	public int Reserve { get; set; }

	/// <summary>false — тимчасовий прогрес (автотести), який ніколи не пишеться на диск.</summary>
	[System.Text.Json.Serialization.JsonIgnore]
	public bool Persistent { get; init; } = true;

	/// <summary>Звідки прочитано й куди пишеться; не <see cref="DefaultPath"/> — лише в тестах.</summary>
	[System.Text.Json.Serialization.JsonIgnore]
	public string Path { get; private set; } = DefaultPath;

	/// <summary>Як у референсі: максимальний рівень науки росте на 1 за кожну звільнену область.</summary>
	[System.Text.Json.Serialization.JsonIgnore]
	public int ResearchCap => Conquered.Count;

	public bool IsConquered(string regionId) => Conquered.Contains(regionId);

	public bool IsAvailable(RegionDef region, CampaignDef campaign) =>
		!IsConquered(region.Id)
		&& (region.Start || campaign.Regions.Any(r => IsConquered(r.Id) && campaign.AreNeighbors(r, region)));

	public bool IsFinished(CampaignDef campaign) => campaign.Regions.Where(r => r.Final).All(r => IsConquered(r.Id));

	/// <summary>
	/// Прогрес з файлу; файлу немає — чистий. Файл, що не читається, відкладається поруч як «.bad»
	/// (<see cref="SaveFile.SetAside"/>) з попередженням, і кампанія починається заново: наступний запис тоді
	/// не затре єдину копію прогресу гравця.
	/// </summary>
	public static CampaignState Load(string path = DefaultPath)
	{
		if (!Godot.FileAccess.FileExists(path))
			return new CampaignState { Path = path };

		try
		{
			var state = JsonSerializer.Deserialize<CampaignState>(Godot.FileAccess.GetFileAsString(path))
				?? throw new JsonException("Порожнє збереження");
			if (state.Version < OldestVersion || state.Version > CurrentVersion)
				throw new JsonException($"Збереження кампанії версії {state.Version}, а гра читає {OldestVersion}–{CurrentVersion}");
			state.Path = path;
			return state;
		}
		catch (Exception error) when (error is JsonException or NotSupportedException or InvalidOperationException)
		{
			string bad = SaveFile.SetAside(path);
			GD.PushWarning($"Збереження кампанії не читається, його відкладено в {bad}, кампанія починається заново: {error.Message}");
			return new CampaignState { Path = path };
		}
	}

	/// <summary>Пише через тимчасовий файл (<see cref="SaveFile.Write"/>); не вдалося — помилка в журналі.</summary>
	public void Save()
	{
		if (!Persistent)
			return;
		Version = CurrentVersion;
		SaveFile.Write(Path, JsonSerializer.Serialize(this, SaveOptions));
	}

	/// <summary>«Нова кампанія»: файл прогресу видаляється; відкладений «.bad» лишається.</summary>
	public static void Reset(string path = DefaultPath) => SaveFile.Remove(path);

	/// <summary>Записує перемогу, кидає монету долі й зберігає. Повертає текст про монету.</summary>
	public string RecordVictory(RegionDef region, CampaignDef campaign, int researchLevel, int researchPoints, int survivingCossacks)
	{
		if (!IsConquered(region.Id))
			Conquered.Add(region.Id);
		if (researchLevel > ResearchLevel || researchLevel == ResearchLevel && researchPoints > ResearchPoints)
		{
			ResearchLevel = researchLevel;
			ResearchPoints = researchPoints;
		}
		Reserve = Math.Min(MaxReserve, survivingCossacks);

		string fate;
		var unsolved = campaign.Regions.Where(r => !IsConquered(r.Id) && r.Mission.Royal is not null).ToList();
		if (GD.Randf() < FateFavourChance || unsolved.Count == 0)
		{
			BonusGold += FateGold;
			fate = Text.Tr("Монета долі — орел! +{0} золота на початку кожної наступної місії (разом +{1}).", FateGold, BonusGold);
		}
		else
		{
			var reinforced = unsolved[GD.RandRange(0, unsolved.Count - 1)];
			RoyalReinforcements[reinforced.Id] = RoyalReinforcements.GetValueOrDefault(reinforced.Id) + 1;
			fate = Text.Tr("Монета долі: на боці шляхти. Корона посилила залогу в регіоні «{0}».", reinforced.Name);
		}

		Save();
		return fate;
	}
}
