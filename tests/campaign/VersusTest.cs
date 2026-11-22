using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Military;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Протистояння: у вільній грі з суперниками на карті кілька козацьких міст — кожне своєї сторони, зі своєю Ратушею
/// на своєму старті, складом і жителями; будівля, яку ставить суперник, — його; брама пускає лише свою сторону;
/// узята Ратуша вибиває місто з гри.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class VersusTest
{
	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	[TestCase(Timeout = 120000)]
	public async Task RivalCitiesAreSeparateSides()
	{
		GameSession.Instance.StartFreePlay(GameRules.FreePlayDefault with { AiRivals = 2, Royals = false });
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		var world = colony.World;
		AssertThat(world.Colonies.Count).IsEqual(3);
		AssertThat(world.Colonies.Select(c => c.Team).ToArray()).IsEqual(new[] { Team.Cossacks, Team.Rival1, Team.Rival2 });
		// Без Корони: жодної коронної будівлі.
		AssertThat(world.Buildings.Any(b => b.Faction == Team.Royals)).IsFalse();

		var rival = world.Colonies[1];
		AssertThat(rival.GuildHall).IsNotNull();
		AssertThat(rival.GuildHall!.Faction).IsEqual(Team.Rival1);
		AssertThat(rival.IsAlive).IsTrue();
		// Ратуша — біля свого старту, далеко від місця гравця.
		AssertThat((rival.GuildHall.Tile - colony.Map.StartTile(1)).Length()).IsLess(4f);
		AssertThat((colony.Map.StartTile(1) - colony.Map.StartTile(0)).Length()).IsGreater(15f);
		// Свій склад і свої жителі.
		AssertThat(rival.Stock).IsNotSame(colony.Stock);
		AssertThat(rival.Townies.Count).IsGreater(0);
		AssertThat(rival.Townies.All(t => !colony.Townies.Contains(t))).IsTrue();

		// Будівля, яку ставить суперник, — його.
		var house = rival.Balance.Get("settlement");
		var spot = Enumerable.Range(2, 6).SelectMany(r => new[] { new Vector2I(r, 0), new Vector2I(0, r), new Vector2I(-r, 0), new Vector2I(0, -r) })
			.Select(o => rival.GuildHall.Tile + o).First(t => rival.Validate(house, t, out _));
		AssertThat(rival.TryPlace(house, spot)).IsTrue();
		AssertThat(world.ByTile[spot].Faction).IsEqual(Team.Rival1);

		// Брама суперника пропускає лише його сторону.
		var gateTile = Enumerable.Range(3, 8).Select(r => rival.GuildHall.Tile + new Vector2I(0, r)).First(t => colony.Map.IsWalkable(t) && !world.ByTile.ContainsKey(t));
		colony.Map.SetBlocked(gateTile, wall: false, gateOwner: Team.Rival1);
		AssertThat(colony.Map.IsPassable(gateTile, Team.Rival1)).IsTrue();
		AssertThat(colony.Map.IsPassable(gateTile, Team.Cossacks)).IsFalse();
		AssertThat(colony.Map.IsPassable(gateTile, Team.Rival2)).IsFalse();
		colony.Map.SetBlocked(gateTile, wall: false, gateOwner: null);

		// Узяли Ратушу — місто вибуло, Ратуша тепер того, хто взяв, разом з товарами, що в ній лежали.
		var loot = rival.GuildHall.Goods.Amounts.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
		AssertThat(loot).IsNotEmpty();
		var before = loot.Keys.ToDictionary(r => r, colony.Stock.Get);
		world.OnSiteCaptured(rival.GuildHall, Team.Cossacks, propaganda: false);
		AssertThat(rival.IsAlive).IsFalse();
		AssertThat(rival.GuildHall.Faction).IsEqual(Team.Cossacks);
		AssertThat(colony.Captures).IsEqual(1);
		foreach (var (resource, amount) in loot)
		{
			AssertThat(colony.Stock.Get(resource)).IsEqual(before[resource] + amount);
			AssertThat(rival.Stock.Get(resource)).IsEqual(0);
		}
	}

	/// <summary>
	/// Хвиля Корони йде на одне з міст, до яких дійти з табору: одне — на нього; кілька — не на те, що минулого разу
	/// (двоє міст — по черзі), а не завжди на найближче.
	/// </summary>
	[TestCase]
	public void CrownWavesTakeTurns()
	{
		AssertThat(RoyalAi.PickCity(new() { Team.Cossacks }, Team.Cossacks)).IsEqual(Team.Cossacks);
		AssertThat(RoyalAi.PickCity(new(), null)).IsNull();
		Team? last = null;
		for (int wave = 0; wave < 6; wave++)
		{
			var city = RoyalAi.PickCity(new() { Team.Cossacks, Team.Rival1 }, last);
			AssertThat(city).IsNotEqual(last);
			last = city;
		}
		var three = Enumerable.Range(0, 60).Select(_ => RoyalAi.PickCity(new() { Team.Cossacks, Team.Rival1, Team.Rival2 }, Team.Rival1)).ToList();
		AssertThat(three.Contains(Team.Rival1)).IsFalse();
		AssertThat(three.Distinct().Count()).IsEqual(2);
	}

	/// <summary>
	/// Гетьманська підмога: на звичайній складності — козак раз на 3 дні, але водночас не більше двох;
	/// загинув — приходить новий.
	/// </summary>
	[TestCase(Timeout = 120000)]
	public async Task HetmanAidHasACap()
	{
		GameSession.Instance.StartFreePlay(GameRules.FreePlayDefault with { AiRivals = 1, Royals = false, Difficulty = Difficulty.Normal });
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		var rival = colony.World.Colonies[1];
		var hall = rival.GuildHall!;
		int Aid() => rival.Battlefield.AllUnits.Count(u => u.Team == rival.Team && u.IsWarrior && u.Home == hall);
		AssertThat(Aid()).IsEqual(0);
		foreach (int day in new[] { 3, 6, 9, 12, 15 })
			rival.EmitSignal(Colony.SignalName.DayPassed, day);
		AssertThat(Aid()).IsEqual(2);
		// Не день підмоги — нікого.
		var fallen = rival.Battlefield.AllUnits.First(u => u.Team == rival.Team && u.Home == hall);
		fallen.TakeDamage(100_000);
		AssertThat(Aid()).IsEqual(1);
		rival.EmitSignal(Colony.SignalName.DayPassed, 16);
		AssertThat(Aid()).IsEqual(1);
		rival.EmitSignal(Colony.SignalName.DayPassed, 18);
		AssertThat(Aid()).IsEqual(2);
	}
}
