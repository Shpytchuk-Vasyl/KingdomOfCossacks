using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Military;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Панель чайки: посадка на конкретну чайку, місця, висадка, імена; посаджені не вільні для інших справ
/// і лишаються на борту після «зберегти → завантажити».
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ChaikaTest
{
	private const string TestPath = "user://test_chaika.json";

	[After]
	public void Cleanup()
	{
		MissionSave.Delete(TestPath);
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 120000)]
	public async Task SeatingFillsSeatsAndSurvivesLoad()
	{
		var session = GameSession.Instance;
		session.StartTestMap(TestMapsDef.Load().Get("transport"));
		string json;
		string[] names;
		using (var first = ISceneRunner.Load(GameSession.GameScene, autoFree: true))
		{
			var colony = first.Scene().GetNode<Colony>("Colony");
			colony.AutosaveEnabled = false;
			await first.Seconds(0.5);
			var battlefield = colony.Battlefield;
			var chaikas = battlefield.Chaikas(Team.Cossacks).ToList();
			AssertThat(chaikas.Count).IsEqual(2);
			names = chaikas.Select(c => c.ShipName).ToArray();
			AssertThat(names.All(n => n != "")).IsTrue();
			AssertThat(names[0]).IsNotEqual(names[1]);

			var chaika = chaikas[0];
			// Торкання чайки на екрані знаходить саме її (панель посадки відкриває ColonyControls).
			var camera = battlefield.Camera;
			var center = chaika.GlobalPosition + Godot.Vector3.Up * 0.5f;
			if (!camera.IsPositionBehind(center))
				AssertThat(battlefield.PickChaika(camera.UnprojectPosition(center)) is { } picked && picked.Team == Team.Cossacks && picked.IsNaval).IsTrue();
			int freeCossacks = battlefield.Available(Team.Cossacks, UnitIds.Cossack).Count();
			// Вершник не сідає; гармаш займає два місця; більше чотирьох місць не буває.
			AssertThat(battlefield.Seat(chaika, UnitIds.Cavalry)).IsNotNull();
			AssertThat(battlefield.Seat(chaika, UnitIds.Gunner)).IsNull();
			AssertThat(battlefield.Seat(chaika, UnitIds.Cossack)).IsNull();
			AssertThat(battlefield.Seat(chaika, UnitIds.Kobzar)).IsNull();
			AssertThat(Battlefield.UsedSeats(chaika)).IsEqual(4);
			AssertThat(battlefield.Seat(chaika, UnitIds.Cossack)).IsNotNull();
			// Посаджені вже не вільні: у панелі нападу їх немає.
			AssertThat(battlefield.Available(Team.Cossacks, UnitIds.Cossack).Count()).IsEqual(freeCossacks - 1);

			// Висадити й посадити знову.
			AssertThat(battlefield.Unseat(chaika, UnitIds.Kobzar)).IsTrue();
			AssertThat(Battlefield.UsedSeats(chaika)).IsEqual(3);
			AssertThat(battlefield.Seat(chaika, UnitIds.Kobzar)).IsNull();

			AssertThat(await first.Until(() => !battlefield.IsSeating(chaika), 40)).IsTrue();
			AssertThat(chaika.Passengers.All(u => u.IsAboard)).IsTrue();
			AssertThat(battlefield.DutyOf(chaika)).IsEqual(ChaikaDuty.Docked);
			// Чайка з десантом — вільна: її можна послати.
			AssertThat(battlefield.Available(Team.Cossacks).Contains(chaika)).IsTrue();

			var save = colony.CaptureSave();
			save.Write(TestPath);
			json = save.ToJson();
		}

		var loaded = MissionSave.Load(TestPath)!;
		AssertThat(session.ContinueSavedMission(loaded)).IsTrue();
		using var second = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var restored = second.Scene().GetNode<Colony>("Colony");
		restored.AutosaveEnabled = false;
		var restoredChaikas = restored.Battlefield.Chaikas(Team.Cossacks).ToList();
		AssertThat(restoredChaikas.Select(c => c.ShipName).OrderBy(n => n).ToArray()).IsEqual(names.OrderBy(n => n).ToArray());
		var full = restoredChaikas.Single(c => c.Passengers.Count > 0);
		AssertThat(full.Passengers.Count).IsEqual(3);
		AssertThat(full.Passengers.All(u => u.IsAboard)).IsTrue();
		AssertThat(restored.Battlefield.DutyOf(full)).IsEqual(ChaikaDuty.Docked);
		AssertThat(restored.CaptureSave().ToJson()).IsEqual(json);

		// Висадити всіх: чайка стає носом до берега, і вони по одному сходять сходнями — не миттю.
		restored.Battlefield.UnseatAll(full);
		AssertThat(Battlefield.UsedSeats(full)).IsEqual(0);
		AssertThat(full.Passengers.Count).IsEqual(3);
		AssertThat(await second.Until(() => full.Passengers.Count == 0, 60)).IsTrue();
		AssertThat(restored.Battlefield.AllUnits.Count(u => u.IsAboard)).IsEqual(0);
	}

	/// <summary>Затонула чайка — гине й десант на борту: ніхто не випливає на берег.</summary>
	[TestCase(Timeout = 120000)]
	public async Task SunkChaikaDrownsThoseAboard()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("transport"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var battlefield = colony.Battlefield;
		var chaika = battlefield.Chaikas(Team.Cossacks).First();
		AssertThat(battlefield.Seat(chaika, UnitIds.Cossack)).IsNull();
		AssertThat(battlefield.Seat(chaika, UnitIds.Kobzar)).IsNull();
		// Сідають сходнями: чайка стає носом до берега.
		bool moored = false;
		bool Seated()
		{
			moored |= battlefield.IsMoored(chaika);
			return !battlefield.IsSeating(chaika);
		}
		AssertThat(await runner.Until(Seated, 60)).IsTrue();
		AssertThat(moored).IsTrue();
		AssertThat(chaika.Passengers.Count(u => u.IsAboard)).IsEqual(2);

		int before = battlefield.AllUnits.Count();
		chaika.TakeDamage(chaika.Hp);
		await runner.Seconds(0.15);
		AssertThat(battlefield.AllUnits.Count()).IsEqual(before - 3);
		AssertThat(battlefield.AllUnits.Count(u => u.IsAboard)).IsEqual(0);
	}

	/// <summary>
	/// Ціль за річкою без бродів (Кодак): пішки туди не дійти — піших не посилають (стояли б на березі), а суходіл
	/// розрізняється: місто й фортеця — на різних берегах.
	/// </summary>
	[TestCase(Timeout = 120000)]
	public async Task NoWalkingAcrossTheRiver()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("kodak"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.3);
		var battlefield = colony.Battlefield;
		var fort = colony.Buildings.First(b => b.Faction == Team.Royals && b.Def.Id == BuildingIds.RoyalBarracks);
		AssertThat(colony.Map.SameLand(colony.GuildHall!.GlobalPosition, fort.GlobalPosition)).IsFalse();

		var counts = new[] { (UnitIds.Cossack, 2) };
		AssertThat(battlefield.Dispatch(fort, Team.Cossacks, counts)).IsFalse();
		AssertThat(battlefield.FightAt(fort)).IsNull();
		AssertThat(battlefield.Units.Where(u => u.Team == Team.Cossacks).All(u => u.Fight is null)).IsTrue();
	}

	/// <summary>
	/// Сама на захист чайка стає, лише коли допливе ближче за 0,9 дальності пострілу від будівлі. Інакше вона стоїть на
	/// далекій воді, нікого не дістає, а шабля не дістає її — бій висить вічно. Ратушу далеко від води не боронить,
	/// хоч чайки й приписані до неї, а верф на березі — боронить.
	/// </summary>
	[TestCase(Timeout = 120000)]
	public async Task ChaikaDefendsOnlyWithinShot()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("transport"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var battlefield = colony.Battlefield;
		var chaikas = battlefield.Chaikas(Team.Cossacks).ToList();
		var shipyard = colony.Buildings.First(b => b.Def.Id == "shipyard");
		float reach = chaikas[0].Stats.Range * 0.9f;

		var inland = colony.GuildHall!;
		AssertThat(WaterWithin(colony.Map, inland.GlobalPosition, reach)).IsFalse();
		foreach (var chaika in chaikas)
			chaika.Home = inland;
		battlefield.Attack(inland, Team.Royals, new[] { battlefield.SpawnAt(Team.Royals, UnitIds.Royal, inland.GlobalPosition) });
		AssertThat(chaikas.Any(battlefield.FightAt(inland)!.Defenders.Contains)).IsFalse();
		AssertThat(chaikas.All(c => c.Fight is null)).IsTrue();

		AssertThat(WaterWithin(colony.Map, shipyard.GlobalPosition, reach)).IsTrue();
		foreach (var chaika in chaikas)
			chaika.Home = shipyard;
		battlefield.Attack(shipyard, Team.Royals, new[] { battlefield.SpawnAt(Team.Royals, UnitIds.Royal, shipyard.GlobalPosition) });
		AssertThat(chaikas.All(battlefield.FightAt(shipyard)!.Defenders.Contains)).IsTrue();
	}

	/// <summary>Чи є вода ближче за reach до точки.</summary>
	private static bool WaterWithin(WorldMap map, Godot.Vector3 point, float reach)
	{
		int tiles = Godot.Mathf.CeilToInt(reach / map.TileSize) + 1;
		var center = map.WorldToTile(point);
		for (int x = -tiles; x <= tiles; x++)
			for (int y = -tiles; y <= tiles; y++)
			{
				var tile = center + new Godot.Vector2I(x, y);
				var at = map.TileCenter(tile);
				if (map.IsSwimmable(tile) && new Godot.Vector2(at.X - point.X, at.Z - point.Z).Length() <= reach)
					return true;
			}
		return false;
	}
}
