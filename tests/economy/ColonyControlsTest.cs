using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Межа між містом і керуванням цього пристрою (<see cref="ColonyControls"/>): керування є лише в міста своєї сторони і
/// стоїть першою дитиною міста (дотики доходять до нього останніми); будь-яка поставлена містом звичайна будівля — хоч
/// з ✓, хоч ботом — знімає режим будівництва, а частокіл ставиться підряд; знесена будівля знімає з себе вибір.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ColonyControlsTest
{
	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	[TestCase(Timeout = 120000)]
	public async Task PlacementEndsWithEveryBuildingButWallsAndRemovedBuildingIsDeselected()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("sandbox"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.3);
		var controls = colony.Controls!;
		AssertThat(controls).IsNotNull();
		AssertThat(colony.GetChild(0)).IsSame(controls);

		var hut = colony.Balance.Get("settlement");
		var palisade = colony.Balance.Get(BuildingIds.Palisade);
		var hall = colony.GuildHall!.Tile;
		var spots = Enumerable.Range(3, 10)
			.SelectMany(r => new[] { new Vector2I(r, 0), new Vector2I(0, r), new Vector2I(-r, 0), new Vector2I(0, -r) })
			.Select(o => hall + o);

		// ✓ ставить хату й знімає режим будівництва.
		var hutSpot = spots.First(t => colony.Validate(hut, t, out _));
		controls.StartPlacing(hut, hutSpot);
		AssertThat(controls.PlacingTile).IsEqual(hutSpot);
		AssertThat(controls.ConfirmPlacing()).IsTrue();
		AssertThat(controls.Placing).IsNull();
		var placed = colony.World.ByTile[hutSpot];
		AssertThat(placed.Def).IsEqual(hut);

		// Частокіл — підряд: після ✓ привид іде на сусідню клітинку.
		var wallSpot = spots.First(t => colony.Validate(palisade, t, out _));
		controls.StartPlacing(palisade, wallSpot);
		AssertThat(controls.ConfirmPlacing()).IsTrue();
		AssertThat(controls.Placing).IsEqual(palisade);
		AssertThat(controls.PlacingTile).IsNotEqual(wallSpot);

		// Будь-яку звичайну будівлю місто ставить — режим будівництва знято, хоч ставив і не гравець (бот, наказ мережі).
		var otherSpot = spots.First(t => colony.Validate(hut, t, out _));
		AssertThat(colony.TryPlace(hut, otherSpot)).IsTrue();
		AssertThat(controls.Placing).IsNull();

		// Вибрана будівля, яку знесли, — вже не вибрана.
		controls.Select(placed);
		AssertThat(colony.Demolish(placed)).IsTrue();
		AssertThat(controls.Selected).IsNull();
	}

	[TestCase(Timeout = 120000)]
	public async Task OnlyTheLocalCityHasControls()
	{
		GameSession.Instance.StartFreePlay(GameRules.FreePlayDefault with { AiRivals = 2, Royals = false });
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.3);

		var cities = colony.World.Colonies;
		AssertThat(cities.Count).IsEqual(3);
		AssertThat(cities[0].Controls).IsNotNull();
		AssertThat(cities.Skip(1).All(c => c.Controls is null)).IsTrue();
		// Перше місто чекає Ратушу від гравця: її привид — у керуванні, а не в місті.
		AssertThat(cities[0].Controls!.Placing?.Id).IsEqual(BuildingIds.GuildHall);
	}
}
