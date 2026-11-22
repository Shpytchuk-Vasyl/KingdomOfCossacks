using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Карти місій кампанії (риси місцевості з campaign.json): кожна стала й придатна до гри —
/// з місця Ратуші суходолом можна дійти до лісу, скель, берега й коронного табору, і є де будуватися.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class MissionMapsTest
{
	private const int MinGrass = 300;
	private const int MinForest = 60;
	private const int MinRock = 8;
	private const int MinShore = 8;
	/// <summary>Трави біля коронного табору (у радіусі CampRadius): будівлі табору, проходи між ними й частокіл.</summary>
	private const int MinCampGrass = 30;
	private const int CampRadius = 6;
	/// <summary>Місії, де до коронного табору можна й попливти чайками (річка веде від міста до табору).</summary>
	private static readonly string[] NavalMissions = { "korsun", "pyliavtsi", "kyiv", "kodak" };
	/// <summary>Місії, де табір навмисно за річкою без бродів: дістатися можна лише чайкою (Кодак).</summary>
	private static readonly string[] CrossingMissions = { "kodak" };
	/// <summary>Наскільки близько до місця табору має підходити вода, щоб чайка дістала його пострілом чи висадила десант.</summary>
	private const int CampWaterRadius = 6;
	/// <summary>Верф ставлять на березі не далі за стільки клітинок від Ратуші.</summary>
	private const int ShipyardRadius = 12;

	[TestCase]
	public void EveryMissionMapIsPlayable()
	{
		var problems = new List<string>();
		foreach (var region in CampaignDef.Load().Regions)
		{
			var options = region.Mission.Map;
			var map = AutoFree(new WorldMap())!;
			map.GenerateTerrain(1, options);
			// Місія може задати старт (Кодак — на своєму березі); інакше Ратуша посередині.
			var center = options.Start is not null ? map.StartTile(0) : new Vector2I(map.Width / 2, map.Height / 2);
			var land = LandFrom(map, center);
			int Count(System.Func<Vector2I, bool> what) => land.Count(what);
			void Need(string what, int have, int need)
			{
				if (have < need)
					problems.Add($"{region.Id}: {what} {have} < {need}");
			}

			if (options.Seed is null)
				problems.Add($"{region.Id}: немає власного зерна карти (seed) — карта щоразу інша");
			Need("трави", Count(t => map.TerrainAt(t) == Terrain.Grass), MinGrass);
			Need("лісу", Count(t => map.TerrainAt(t) == Terrain.Forest), MinForest);
			Need("скель", Count(t => map.TerrainAt(t) == Terrain.Rock), MinRock);
			Need("берега", Count(map.IsShore), MinShore);

			// Бот і гравець ставлять каменоломню й рибальню якнайближче до Ратуші — туди має бути дорога.
			foreach (var (what, accept) in new (string, System.Func<Vector2I, bool>)[]
				{ ("скеля", t => map.TerrainAt(t) == Terrain.Rock), ("берег", map.IsShore) })
			{
				var nearest = AllTiles(map).Where(accept).OrderBy(t => (t - center).LengthSquared()).FirstOrDefault(new Vector2I(-1, -1));
				if (!land.Contains(nearest))
					problems.Add($"{region.Id}: найближча до Ратуші {what} {nearest} відрізана водою");
			}

			if (region.Mission.Royal is not null)
			{
				var camp = map.CampAnchor;
				bool crossing = CrossingMissions.Contains(region.Id);
				// За річкою табір стоїть на іншому березі — траву біля нього рахуємо там.
				var campLand = crossing ? LandFrom(map, camp) : land;
				Need("трави біля коронного табору", campLand.Count(t => map.TerrainAt(t) == Terrain.Grass && (t - camp).LengthSquared() <= CampRadius * CampRadius), MinCampGrass);
				if (crossing && land.Contains(camp))
					problems.Add($"{region.Id}: до коронного табору {camp} можна дійти пішки, а мав би бути за річкою");
				if ((camp - center).Length() < 10)
					problems.Add($"{region.Id}: коронний табір {camp} надто близько до Ратуші");
				if (NavalMissions.Contains(region.Id) && !WaterFrom(map, land, center).Any(t => (t - camp).LengthSquared() <= CampWaterRadius * CampWaterRadius))
					problems.Add($"{region.Id}: чайки від берега біля Ратуші не допливуть до коронного табору {camp}");
			}
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Збережена місія відтворює карту із зерна гри; у місій своє зерно карти, тож місцевість та сама за будь-якого.</summary>
	[TestCase]
	public void MissionMapDoesNotDependOnGameSeed()
	{
		var problems = new List<string>();
		foreach (var region in CampaignDef.Load().Regions)
		{
			var first = AutoFree(new WorldMap())!;
			first.GenerateTerrain(1, region.Mission.Map);
			var second = AutoFree(new WorldMap())!;
			second.GenerateTerrain(987654, region.Mission.Map);
			int differs = AllTiles(first).Count(t => first.TerrainAt(t) != second.TerrainAt(t));
			if (differs > 0 || first.CampAnchor != second.CampAnchor)
				problems.Add($"{region.Id}: карта залежить від зерна гри ({differs} клітинок)");
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Усі клітинки, куди можна дійти пішки (без води) від start.</summary>
	private static HashSet<Vector2I> LandFrom(WorldMap map, Vector2I start)
	{
		var reached = new HashSet<Vector2I> { start };
		var queue = new Queue<Vector2I>(reached);
		while (queue.TryDequeue(out var tile))
		{
			foreach (var step in new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right })
			{
				var next = tile + step;
				if (map.IsWalkable(next) && reached.Add(next))
					queue.Enqueue(next);
			}
		}
		return reached;
	}

	/// <summary>Уся вода, куди може випливти чайка з верфі на досяжному березі недалеко від Ратуші.</summary>
	private static HashSet<Vector2I> WaterFrom(WorldMap map, HashSet<Vector2I> land, Vector2I center)
	{
		var steps = new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };
		var reached = land
			.Where(t => map.IsShore(t) && (t - center).LengthSquared() <= ShipyardRadius * ShipyardRadius)
			.SelectMany(t => steps.Select(s => t + s))
			.Where(map.IsSwimmable)
			.ToHashSet();
		var queue = new Queue<Vector2I>(reached);
		while (queue.TryDequeue(out var tile))
		{
			foreach (var step in steps)
			{
				var next = tile + step;
				if (map.IsSwimmable(next) && reached.Add(next))
					queue.Enqueue(next);
			}
		}
		return reached;
	}

	private static IEnumerable<Vector2I> AllTiles(WorldMap map) =>
		Enumerable.Range(0, map.Width).SelectMany(x => Enumerable.Range(0, map.Height).Select(y => new Vector2I(x, y)));
}
