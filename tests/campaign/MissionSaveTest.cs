using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Збереження посеред місії: місто після «зберегти → завантажити» таке саме, а пошкоджений
/// чи старий файл не ламає гру, а відкидається.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class MissionSaveTest
{
	/// <summary>Окремий файл, щоб тести не чіпали збереження гравця.</summary>
	private const string TestPath = "user://test_mission.json";

	[After]
	public void Cleanup()
	{
		MissionSave.Delete(TestPath);
		GameSession.Instance.EndMission();
	}

	[TestCase]
	public void CorruptSaveIsDiscarded()
	{
		using (var file = FileAccess.Open(TestPath, FileAccess.ModeFlags.Write))
			file.StoreString("{ \"version\": 1, \"day\": ");
		AssertThat(MissionSave.Load(TestPath)).IsNull();
		AssertThat(FileAccess.FileExists(TestPath)).IsFalse();
	}

	[TestCase]
	public void OldVersionIsDiscarded()
	{
		new MissionSave { Version = MissionSave.OldestVersion - 1 }.Write(TestPath);
		AssertThat(MissionSave.Load(TestPath)).IsNull();
	}

	/// <summary>
	/// Запис поверх наявного збереження: на місці старого — новий, а тимчасового «.tmp» не лишилося, навіть якщо там
	/// лежав недописаний від запису, який обірвала смерть процесу.
	/// </summary>
	[TestCase]
	public void WriteReplacesOldFileWithoutLeftovers()
	{
		new MissionSave { Day = 3 }.Write(TestPath);
		using (var stale = FileAccess.Open(TestPath + ".tmp", FileAccess.ModeFlags.Write))
			stale.StoreString("{ \"day\": ");
		new MissionSave { Day = 4 }.Write(TestPath);
		AssertThat(MissionSave.Load(TestPath)!.Day).IsEqual(4);
		AssertThat(FileAccess.FileExists(TestPath + ".tmp")).IsFalse();
	}

	[TestCase]
	public void SaveForAnotherBalanceIsInvalid()
	{
		var save = new MissionSave { MapWidth = 40, MapHeight = 40, Wood = new int[40 * 40] };
		save.Buildings.Add(new BuildingSave { Def = "no_such_building" });
		AssertThat(save.IsValid(EconomyBalance.Load(), 40, 40, out string problem)).IsFalse();
		AssertThat(problem).Contains("no_such_building");
	}

	/// <summary>
	/// Облога: готове місто, загін і табір короля. Гра йде кілька секунд (жителі несуть, воїни марширують), гравець
	/// виходить з місії в меню (пауза → «Вийти») — місто збережене, а не стерте. «Продовжити» повертає ту саму місію,
	/// і знімок відновленого міста збігається зі збереженим до останнього поля; після виходу сцена більше нічого не пише.
	/// </summary>
	[TestCase(Timeout = 120000)]
	public async Task LeavingSavesAndContinueRestores()
	{
		var session = GameSession.Instance;
		session.StartTestMap(TestMapsDef.Load().Get("siege"));
		MissionSave? loaded;
		using (var first = ISceneRunner.Load(GameSession.GameScene, autoFree: true))
		{
			// Свій файл замість гравцевого — і для виходу, і для втрати фокуса вікна тесту.
			var colony = first.Scene().GetNode<Colony>("Colony");
			colony.SavePath = TestPath;
			await first.Seconds(12);
			colony.LeaveMission();
			AssertThat(session.TestMap).IsNull();
			loaded = MissionSave.Load(TestPath);

			// Покинута сцена вже не пише (втрата фокуса, кінець доби).
			MissionSave.Delete(TestPath);
			colony.Autosave();
			AssertThat(FileAccess.FileExists(TestPath)).IsFalse();
		}

		AssertThat(loaded).IsNotNull();
		AssertThat(loaded!.Kind).IsEqual(MissionKind.TestMap);
		AssertThat(loaded.MissionId).IsEqual("siege");
		AssertThat(loaded.Units.Count).IsGreater(0);
		AssertThat(loaded.Townies.Count).IsGreater(0);
		// Товари лежать по складах, у спільному Stock — лише скарбниця.
		AssertThat(loaded.Buildings.Any(b => b.Stock.Count > 0)).IsTrue();
		AssertThat(loaded.Stock.Keys.All(r => r == ResourceType.Gold)).IsTrue();
		string json = loaded.ToJson();

		AssertThat(session.ContinueSavedMission(loaded)).IsTrue();
		AssertThat(session.TestMap?.Id).IsEqual("siege");
		using var second = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var restored = second.Scene().GetNode<Colony>("Colony");
		restored.SavePath = TestPath;
		restored.AutosaveEnabled = false;
		AssertThat(restored.CaptureSave().ToJson()).IsEqual(json);
	}

	/// <summary>
	/// Чайки-перевізники: десант посаджено на чайки (як на панелі чайки), чайки послано в напад, вони пливуть.
	/// Після «зберегти → завантажити» ті самі воїни на борту тих самих чайок з тими самими іменами
	/// (нікого не загублено й не подвоєно), і знімок збігається з першим.
	/// </summary>
	[TestCase(Timeout = 120000)]
	public async Task RestoredVoyageMatchesSaved()
	{
		var session = GameSession.Instance;
		session.StartTestMap(TestMapsDef.Load().Get("transport"));
		using (var first = ISceneRunner.Load(GameSession.GameScene, autoFree: true))
		{
			var colony = first.Scene().GetNode<Colony>("Colony");
			colony.AutosaveEnabled = false;
			await first.Seconds(0.5);
			var battlefield = colony.Battlefield;
			var chaikas = battlefield.Chaikas(Team.Cossacks).ToList();
			foreach (var chaika in chaikas)
				battlefield.FillChaika(chaika);
			AssertThat(await first.Until(() => !chaikas.Any(battlefield.IsSeating), 40)).IsTrue();

			var target = colony.Buildings.First(b => b.Faction == Team.Royals && !b.IsStructure);
			AssertThat(battlefield.Dispatch(target, Team.Cossacks, System.Array.Empty<(string, int)>(), chaikas)).IsTrue();
			await first.Seconds(6);
			colony.CaptureSave().Write(TestPath);
		}

		var loaded = MissionSave.Load(TestPath)!;
		AssertThat(loaded.Units.Count(u => u.Aboard)).IsGreater(0);
		AssertThat(loaded.Units.Where(u => u.Carrier >= 0).All(u => loaded.Units[u.Carrier].Type == "chaika")).IsTrue();
		var names = loaded.Units.Where(u => u.Type == "chaika").Select(u => u.Name).ToList();
		AssertThat(names.All(n => !string.IsNullOrEmpty(n))).IsTrue();
		AssertThat(names.Distinct().Count()).IsEqual(names.Count);
		string json = loaded.ToJson();

		AssertThat(session.ContinueSavedMission(loaded)).IsTrue();
		using var second = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var restored = second.Scene().GetNode<Colony>("Colony");
		restored.AutosaveEnabled = false;
		AssertThat(restored.Battlefield.AllUnits.Count()).IsEqual(loaded.Units.Count);
		AssertThat(restored.CaptureSave().ToJson()).IsEqual(json);
	}
}
