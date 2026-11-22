using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Прогрес кампанії на диску: запис через тимчасовий файл читається назад і не лишає «.tmp»; файл, що не
/// читається (зокрема чужої версії), відкладається як «.bad», а не затирається наступним записом.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class CampaignStateTest
{
	/// <summary>Окремий файл, щоб тести не чіпали прогрес гравця.</summary>
	private const string TestPath = "user://test_campaign.json";

	[BeforeTest]
	public void Clean() => RemoveFiles();

	[After]
	public void Cleanup() => RemoveFiles();

	[TestCase]
	public void SaveWritesReadableFileWithoutLeftovers()
	{
		var state = CampaignState.Load(TestPath);
		state.Conquered.Add("sich");
		state.BonusGold = 20;
		state.RoyalReinforcements["zhovti_vody"] = 1;
		state.Save();
		// Другий запис — поверх уже наявного файла.
		state.Reserve = 2;
		state.Save();

		AssertThat(FileAccess.FileExists(TestPath + ".tmp")).IsFalse();
		var loaded = CampaignState.Load(TestPath);
		AssertThat(loaded.Conquered).ContainsExactly("sich");
		AssertThat(loaded.BonusGold).IsEqual(20);
		AssertThat(loaded.RoyalReinforcements["zhovti_vody"]).IsEqual(1);
		AssertThat(loaded.Reserve).IsEqual(2);
		AssertThat(loaded.Path).IsEqual(TestPath);
	}

	[TestCase]
	public void CorruptSaveIsSetAsideNotOverwritten()
	{
		const string broken = "{ \"Conquered\": [\"sich\", ";
		using (var file = FileAccess.Open(TestPath, FileAccess.ModeFlags.Write))
			file.StoreString(broken);

		var state = CampaignState.Load(TestPath);
		AssertThat(state.Conquered).IsEmpty();
		AssertThat(FileAccess.FileExists(TestPath)).IsFalse();
		AssertThat(FileAccess.GetFileAsString(TestPath + ".bad")).IsEqual(broken);

		// Нова кампанія пише свій файл, а відкладений лишається як був.
		state.Conquered.Add("zhovti_vody");
		state.Save();
		AssertThat(CampaignState.Load(TestPath).Conquered).ContainsExactly("zhovti_vody");
		AssertThat(FileAccess.GetFileAsString(TestPath + ".bad")).IsEqual(broken);
	}

	/// <summary>Файл без поля Version читається як версія 1, а наступний запис ставить поточну версію.</summary>
	[TestCase]
	public void FileWithoutVersionIsReadAsFirstVersion()
	{
		using (var file = FileAccess.Open(TestPath, FileAccess.ModeFlags.Write))
			file.StoreString("{ \"Conquered\": [\"sich\"], \"BonusGold\": 10 }");

		var state = CampaignState.Load(TestPath);
		AssertThat(state.Version).IsEqual(1);
		AssertThat(state.Conquered).ContainsExactly("sich");
		AssertThat(state.BonusGold).IsEqual(10);

		state.Save();
		AssertThat(FileAccess.GetFileAsString(TestPath)).Contains($"\"Version\": {CampaignState.CurrentVersion}");
		AssertThat(CampaignState.Load(TestPath).Version).IsEqual(CampaignState.CurrentVersion);
	}

	/// <summary>Версія, якої гра не читає (новіша за поточну), — як пошкоджений файл: відкладається, прогрес чистий.</summary>
	[TestCase]
	public void UnknownVersionIsSetAside()
	{
		string newer = $"{{ \"Version\": {CampaignState.CurrentVersion + 1}, \"Conquered\": [\"sich\"] }}";
		using (var file = FileAccess.Open(TestPath, FileAccess.ModeFlags.Write))
			file.StoreString(newer);

		var state = CampaignState.Load(TestPath);
		AssertThat(state.Conquered).IsEmpty();
		AssertThat(FileAccess.FileExists(TestPath)).IsFalse();
		AssertThat(FileAccess.GetFileAsString(TestPath + ".bad")).IsEqual(newer);
	}

	private static void RemoveFiles()
	{
		foreach (string path in new[] { TestPath, TestPath + ".tmp", TestPath + ".bad" })
			SaveFile.Remove(path);
	}
}
