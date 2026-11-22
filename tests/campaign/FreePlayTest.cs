using System.Collections.Generic;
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
/// Вільна гра: правила зі сторінки «Вільна гра» (розмір карти, складність, необмежене будівництво, великі бої)
/// і шкода своїм — куля б'є першого на шляху, ядро — усіх у радіусі. Правила переживають збереження.
/// Багатий старт для перевірок дає місту одразу все.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class FreePlayTest
{
	private const string TestPath = "user://test_free_play.json";

	[After]
	public void Cleanup()
	{
		MissionSave.Delete(TestPath);
		GameSession.Instance.EndMission();
	}

	[TestCase]
	public void DataHasEverySizeAndDifficulty()
	{
		var def = FreePlayDef.Load();
		AssertThat(def.MapTiles(MapSize.Small)).IsLess(def.MapTiles(MapSize.Medium));
		AssertThat(def.MapTiles(MapSize.Medium)).IsEqual(40);
		AssertThat(def.MapTiles(MapSize.Large)).IsGreater(def.MapTiles(MapSize.Medium));
		foreach (var difficulty in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
			AssertThat(def.Difficulty.ContainsKey(difficulty)).IsTrue();
	}

	/// <summary>
	/// Багатий старт: місто суперника (воно стає одразу) має науку, Ратушу найвищого рівня, будівлі зі списку на своєму
	/// суходолі, загін і запаси.
	/// </summary>
	[TestCase(Timeout = 120000)]
	public async Task RichStartGivesEverything()
	{
		GameSession.Instance.StartFreePlay(GameRules.FreePlayDefault with { AiRivals = 1, Royals = false, RichStart = true });
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.3);

		var rich = FreePlayDef.Loaded.RichStart;
		var rival = colony.World.Colonies[1];
		var hall = rival.GuildHall!;
		AssertThat(rival.ResearchLevel).IsEqual(rich.ResearchLevel);
		AssertThat(hall.NextLevel).IsNull();
		var own = colony.World.Buildings.Where(b => b.Faction == rival.Team).ToList();
		foreach (string id in new[] { "market", "school", "tavern", "forge", "foundry", "powder_mill" })
			AssertThat(own.Any(b => b.Def.Id == id && b.State == BuildingState.Active)).IsTrue();
		AssertThat(own.Count(b => b.Def.Id == "storage_shed")).IsEqual(6);
		AssertThat(own.All(b => colony.Map.SameLand(b.Tile, hall.Tile))).IsTrue();
		var army = rival.Battlefield.AllUnits.Where(u => u.Team == rival.Team).ToList();
		foreach (string unit in new[] { UnitIds.Cossack, UnitIds.Gunner, UnitIds.Cavalry, UnitIds.Kharakternyk, UnitIds.Kobzar })
			AssertThat(army.Count(u => u.Stats.TypeId == unit)).IsEqual(rich.Army[unit]);
		AssertThat(rival.Stock.Get(ResourceType.Gold)).IsGreaterEqual(rich.Resources["gold"]);
		AssertThat(rival.Stock.Get(ResourceType.Bread)).IsGreater(50);
		AssertThat(rival.Townies.Count).IsGreaterEqual(rich.Townies);
	}

	/// <summary>Важкий ворог нападає раніше й більшими загонами, легкий — пізніше й меншими; звичайний — як у балансі.</summary>
	[TestCase]
	public void DifficultyScalesTheCrown()
	{
		var def = FreePlayDef.Load();
		var royal = EconomyBalance.Load().Royal;
		AssertThat(def.Apply(royal, GameRules.Classic)).IsSame(royal);

		var easy = def.Apply(royal, GameRules.Classic with { Difficulty = Difficulty.Easy });
		var hard = def.Apply(royal, GameRules.Classic with { Difficulty = Difficulty.Hard });
		AssertThat(easy.FirstAttackDay).IsGreater(royal.FirstAttackDay);
		AssertThat(hard.FirstAttackDay).IsLess(royal.FirstAttackDay);
		AssertThat(easy.TroopLimit).IsLess(royal.TroopLimit);
		AssertThat(hard.TroopLimit).IsGreater(royal.TroopLimit);
		AssertThat(hard.Camp).IsEqual(royal.Camp);
	}

	/// <summary>Великі бої діють лише з необмеженим будівництвом: тоді більший табір, залоги, хвилі й напади гравця.</summary>
	[TestCase]
	public void BigBattlesNeedUnlimitedBuilding()
	{
		var def = FreePlayDef.Load();
		var balance = EconomyBalance.Load();
		var royal = balance.Royal;
		var withoutUnlimited = GameRules.Classic with { BigBattles = true };
		AssertThat(withoutUnlimited.HasBigBattles).IsFalse();
		AssertThat(def.Apply(royal, withoutUnlimited)).IsSame(royal);

		var big = withoutUnlimited with { UnlimitedBuilding = true };
		var crown = def.Apply(royal, big);
		AssertThat(crown.TroopLimit).IsGreaterEqual(royal.TroopLimit * 2);
		AssertThat(crown.AttackersPerWave).IsGreater(royal.AttackersPerWave);
		AssertThat(crown.Camp.Count).IsEqual(royal.Camp.Count * def.BigBattles.Camp);
		AssertThat(crown.GarrisonScale).IsGreater(1f);
		AssertThat(def.MaxPerAttack(balance.Military.MaxPerAttack, big)).IsGreater(balance.Military.MaxPerAttack);
	}

	/// <summary>
	/// Велика карта з необмеженим будівництвом: карта потрібного розміру, кринички ставляться понад ліміт Ратуші,
	/// а після «зберегти → продовжити» — ті самі правила й та сама карта.
	/// </summary>
	[TestCase(Timeout = 120000)]
	public async Task RulesShapeTheGameAndSurviveSave()
	{
		var session = GameSession.Instance;
		var rules = GameRules.FreePlayDefault with { MapSize = MapSize.Large, UnlimitedBuilding = true, Difficulty = Difficulty.Hard };
		session.StartFreePlay(rules);
		int tiles = FreePlayDef.Loaded.MapTiles(MapSize.Large);
		using (var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true))
		{
			var colony = runner.Scene().GetNode<Colony>("Colony");
			colony.AutosaveEnabled = false;
			AssertThat(colony.Rules).IsEqual(rules);
			AssertThat(colony.Map.Width).IsEqual(tiles);
			AssertThat(colony.Map.Height).IsEqual(tiles);
			AssertThat(colony.TryPlace(colony.Balance.Get(BuildingIds.GuildHall), new Vector2I(tiles / 2, tiles / 2))).IsTrue();

			var well = colony.Balance.Get("well");
			int limit = well.MaxCountAt(colony.GuildLevel);
			AssertThat(colony.MaxCountOf(well)).IsNull();
			AssertThat(colony.MaxCountOf(colony.Balance.Get(BuildingIds.GuildHall)) == 1).IsTrue();
			PlaceAround(colony, well, limit + 2);
			AssertThat(colony.CountOf(well)).IsEqual(limit + 2);
			AssertThat(colony.IsAvailable(well, out _)).IsTrue();

			await runner.Seconds(1.5);
			colony.CaptureSave().Write(TestPath);
		}

		var loaded = MissionSave.Load(TestPath)!;
		AssertThat(loaded.Kind).IsEqual(MissionKind.FreePlay);
		AssertThat(loaded.Rules).IsEqual(rules);
		AssertThat(loaded.MapWidth).IsEqual(tiles);
		string json = loaded.ToJson();

		session.EndMission();
		AssertThat(session.ContinueSavedMission(loaded)).IsTrue();
		AssertThat(session.Rules).IsEqual(rules);
		using var second = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var restored = second.Scene().GetNode<Colony>("Colony");
		restored.AutosaveEnabled = false;
		AssertThat(restored.Map.Width).IsEqual(tiles);
		AssertThat(restored.CaptureSave().ToJson()).IsEqual(json);
	}

	/// <summary>Без правила свої кулі летять крізь своїх; з ним — б'ють першого на шляху, хоч і свого.</summary>
	[TestCase(Timeout = 120000)]
	public async Task BulletHitsFirstUnitOnItsPath()
	{
		var (ownHit, enemyHit) = await ShootThroughAlly(friendlyFire: false);
		AssertThat(ownHit).IsFalse();
		AssertThat(enemyHit).IsTrue();

		(ownHit, enemyHit) = await ShootThroughAlly(friendlyFire: true);
		AssertThat(ownHit).IsTrue();
		AssertThat(enemyHit).IsFalse();
	}

	/// <summary>Вибух ядра з правилом б'є й своїх у радіусі; без нього — лише ворогів.</summary>
	[TestCase(Timeout = 120000)]
	public async Task ExplosionHitsEveryoneInRadius()
	{
		AssertThat(await ShellNextToAlly(friendlyFire: false)).IsFalse();
		AssertThat(await ShellNextToAlly(friendlyFire: true)).IsTrue();
	}

	/// <summary>Козак стріляє в жовніра, а між ними стоїть свій козак. Чи влучили в свого / у ворога.</summary>
	private static async Task<(bool OwnHit, bool EnemyHit)> ShootThroughAlly(bool friendlyFire)
	{
		using var runner = LoadBattle(friendlyFire, out var colony);
		var shooter = Place(colony, Team.Cossacks, UnitIds.Cossack, new Vector3(-12, 0, 12));
		var ally = Place(colony, Team.Cossacks, UnitIds.Cossack, new Vector3(-9, 0, 12));
		var enemy = Place(colony, Team.Royals, UnitIds.Royal, new Vector3(-6, 0, 12));
		await runner.Seconds(0.05);
		colony.Battlefield.SpawnBullet(shooter, shooter.GlobalPosition + new Vector3(0.5f, 0.5f, 0), Vector3.Right);
		await runner.Seconds(0.6);
		return (ally.Hp < ally.Stats.MaxHp, enemy.Hp < enemy.Stats.MaxHp);
	}

	/// <summary>Гармаш б'є ядром у жовніра, поруч з яким стоїть свій козак. Чи зачепило свого.</summary>
	private static async Task<bool> ShellNextToAlly(bool friendlyFire)
	{
		using var runner = LoadBattle(friendlyFire, out var colony);
		var gunner = Place(colony, Team.Cossacks, UnitIds.Gunner, new Vector3(-14, 0, 14));
		var ally = Place(colony, Team.Cossacks, UnitIds.Cossack, new Vector3(-6, 0, 14));
		var enemy = Place(colony, Team.Royals, UnitIds.Royal, new Vector3(-5, 0, 14));
		await runner.Seconds(0.05);
		colony.Battlefield.SpawnShell(gunner, enemy.GlobalPosition);
		await runner.Seconds(1.8);
		AssertThat(enemy.Hp).IsLess(enemy.Stats.MaxHp);
		return ally.Hp < ally.Stats.MaxHp;
	}

	/// <summary>Тестова карта без Корони: лише Ратуша, а воїнів ставить тест.</summary>
	private static ISceneRunner LoadBattle(bool friendlyFire, out Colony colony)
	{
		var map = new TestMapDef
		{
			Id = "friendly_fire_unit",
			Name = "friendly_fire_unit",
			Days = 99,
			Seed = 1648,
			Rules = GameRules.Classic with { FriendlyFire = friendlyFire },
			Mission = new MissionDef { Prebuilt = new() { new PrebuiltDef { Building = BuildingIds.GuildHall } } },
		};
		GameSession.Instance.StartTestMap(map);
		var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		AssertThat(colony.Battlefield.FriendlyFire).IsEqual(friendlyFire);
		return runner;
	}

	private static Unit Place(Colony colony, Team team, string unitId, Vector3 position)
	{
		var unit = colony.Battlefield.SpawnUnit(team, unitId, colony.GuildHall!);
		unit.GlobalPosition = position;
		return unit;
	}

	/// <summary>Ставить count будівель на вільні клітинки довкола Ратуші (без ліміту — бо правило).</summary>
	private static void PlaceAround(Colony colony, BuildingDef def, int count)
	{
		var center = colony.GuildHall!.Tile;
		var tiles = new List<Vector2I>();
		for (int x = -8; x <= 8; x++)
			for (int y = -8; y <= 8; y++)
				tiles.Add(center + new Vector2I(x, y));
		int placed = 0;
		foreach (var tile in tiles.OrderBy(t => (t - center).LengthSquared()))
		{
			if (placed == count)
				break;
			if (colony.Validate(def, tile, out _) && colony.TryPlace(def, tile))
				placed++;
		}
	}
}
