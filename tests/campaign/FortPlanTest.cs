using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Бастіонна фортеця Корони (<see cref="FortPlan"/>, Кодак): вал замкнений за будь-якого розміру й повороту —
/// знадвору всередину не дійти інакше, ніж крізь браму (і не прослизнути між клітинками валу по діагоналі);
/// від брами — до кожного місця під будівлю; кожна клітинка валу має свій шматок обрису. На карті Кодака фортеця стає
/// (і для «Великих боїв»), без води під валом, з берегом під кручею, де пристати чайкою.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class FortPlanTest
{
	private static readonly Vector2I[] Steps = { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };

	[TestCase]
	public void EveryFortIsClosed()
	{
		var problems = new List<string>();
		foreach (var river in new[] { Vector2I.Zero, Vector2I.Right, Vector2I.Down, Vector2I.Left, Vector2I.Up })
			foreach (var half in FortPlan.Sizes(river != Vector2I.Zero))
			{
				string name = $"ріка {river}, куртини {half}";
				var center = new Vector2I(40, 40);
				var fort = FortPlan.Local(river, half, 0)!.Placed(center, new Vector2I(40, 0));
				var area = new Rect2I(0, 0, 80, 80);

				// Знадвору, оминаючи вал (брама для чужих — теж вал), не дійти до жодної клітинки нутра.
				var outside = Flood(Vector2I.Zero, t => area.HasPoint(t) && !fort.Walls.Contains(t));
				if (outside.Overlaps(fort.Inside))
					problems.Add($"{name}: знадвору можна зайти всередину повз браму");

				// Брама — між нутром і смугою довкола; від брами нутром — до кожного місця під будівлю.
				var entry = Steps.Select(s => fort.Gate + s).Where(fort.Inside.Contains).ToList();
				if (entry.Count != 1 || !Steps.Any(s => outside.Contains(fort.Gate + s)))
				{
					problems.Add($"{name}: брама {fort.Gate} не веде знадвору всередину");
					continue;
				}
				var court = Flood(entry[0], fort.Inside.Contains);
				foreach (var slot in fort.Slots.Where(s => !court.Contains(s)))
					problems.Add($"{name}: від брами не дійти до місця {slot}");
				foreach (var wall in fort.Walls.Where(w => fort.TraceAt(w, 2f) is not { Length: >= 2 }))
					problems.Add($"{name}: у клітинці валу {wall} немає обрису");
			}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	[TestCase]
	public void FortStandsOnMissionMap()
	{
		var problems = new List<string>();
		int bigBattles = FreePlayDef.Load().BigBattles.Camp;
		foreach (var region in CampaignDef.Load().Regions.Where(r => r.Mission.Royal is { Palisade: true, Bastions: true }))
			foreach (int buildings in new[] { region.Mission.Royal!.Camp.Count, region.Mission.Royal.Camp.Count * bigBattles })
			{
				string name = $"{region.Id} ({buildings} будівель)";
				var map = AutoFree(new WorldMap())!;
				map.CampBuildings = buildings;
				map.CampWalled = true;
				map.CampBastions = true;
				map.GenerateTerrain(1, region.Mission.Map);
				if (map.Fort is not { } fort)
				{
					problems.Add($"{name}: фортеця не вмістилась — табір став прямокутником");
					continue;
				}
				if (fort.Footprint.Any(t => !map.IsWalkable(t)))
					problems.Add($"{name}: під валом чи довкола нього вода або край карти");
				if (map.CampSlots.Count != buildings || map.CampSlots.Any(s => !fort.Inside.Contains(s)))
					problems.Add($"{name}: будівлі табору не всередині валу");
				if (fort.River != Vector2I.Zero && !fort.Ring.Any(map.IsShore))
					problems.Add($"{name}: під валом над рікою немає берега, де пристати чайкою");
			}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	private static HashSet<Vector2I> Flood(Vector2I start, System.Func<Vector2I, bool> open)
	{
		var reached = new HashSet<Vector2I> { start };
		var queue = new Queue<Vector2I>(reached);
		while (queue.TryDequeue(out var tile))
		{
			foreach (var step in Steps)
			{
				var next = tile + step;
				if (open(next) && reached.Add(next))
					queue.Enqueue(next);
			}
		}
		return reached;
	}
}
