using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>Ліс на карті: вирубка й відростання після поділу лісу на квадрати (окремі MultiMesh).</summary>
[TestSuite]
[RequireGodotRuntime]
public class NatureTest
{
	/// <summary>Пеньки малюються лише у вирубаних клітинках, по три на клітинку, і зникають, коли ліс відростає.</summary>
	[TestCase]
	public void CutForestShowsStumpsUntilItRegrows()
	{
		var map = AutoFree(new WorldMap())!;
		map.Generate(1648);
		var forest = Forest(map).Take(2).ToList();
		AssertThat(VisibleStumps(map)).IsEqual(0);

		map.TakeWood(forest[0], map.MaxWood);
		AssertThat(map.WoodAt(forest[0])).IsEqual(0);
		AssertThat(VisibleStumps(map)).IsEqual(3);
		map.TakeWood(forest[1], map.MaxWood);
		AssertThat(VisibleStumps(map)).IsEqual(6);

		// Відросла лише перша клітинка (сусідня, у тому ж квадраті): її пеньки зникають, пеньки другої лишаються.
		var wood = map.WoodSnapshot();
		wood[forest[0].X + forest[0].Y * map.Width] = 5;
		map.RestoreWood(wood);
		AssertThat(VisibleStumps(map)).IsEqual(3);
		map.TakeWood(forest[0], map.MaxWood);
		AssertThat(VisibleStumps(map)).IsEqual(6);

		// Неповна вирубка — ще не пеньки.
		var third = Forest(map).Skip(2).First();
		map.TakeWood(third, map.MaxWood - 1);
		AssertThat(VisibleStumps(map)).IsEqual(6);

		map.DailyTick();
		AssertThat(map.WoodAt(forest[0])).IsEqual(1);
		AssertThat(VisibleStumps(map)).IsEqual(0);
	}

	/// <summary>Збереження відновлює і запас дерева, і пеньки.</summary>
	[TestCase]
	public void RestoredWoodRestoresStumps()
	{
		var map = AutoFree(new WorldMap())!;
		map.Generate(1648);
		var wood = map.WoodSnapshot();
		var tile = Forest(map).First();
		wood[tile.X + tile.Y * map.Width] = 0;

		var restored = AutoFree(new WorldMap())!;
		restored.Generate(1648);
		restored.RestoreWood(wood);
		AssertThat(VisibleStumps(restored)).IsEqual(3);
	}

	/// <summary>Де ходять — протоптується стежка: слід росте з кожним проходом до 1 і щодня блякне, а збоку його немає.</summary>
	[TestCase]
	public void WalkingWearsPathThatFadesDaily()
	{
		var map = AutoFree(new WorldMap())!;
		map.Generate(1648);
		var spot = map.TileCenter(new Vector2I(map.Width / 2, map.Height / 2));
		AssertThat(map.WearAt(spot)).IsEqual(0f);

		for (int pass = 0; pass < 10; pass++)
			map.Trample(spot, 1f);
		float worn = map.WearAt(spot);
		AssertThat(worn).IsGreater(0f);
		AssertThat(map.WearAt(spot + new Vector3(map.TileSize * 3, 0, 0))).IsEqual(0f);

		for (int pass = 0; pass < 10000; pass++)
			map.Trample(spot, 1f);
		AssertThat(map.WearAt(spot)).IsEqualApprox(1f, 0.001f);

		map.DailyTick();
		AssertThat(map.WearAt(spot)).IsEqualApprox(WorldMap.WearFade, 0.001f);
	}

	private static System.Collections.Generic.IEnumerable<Vector2I> Forest(WorldMap map) =>
		from x in Enumerable.Range(0, map.Width)
		from y in Enumerable.Range(0, map.Height)
		let tile = new Vector2I(x, y)
		where map.TerrainAt(tile) == Terrain.Forest
		select tile;

	/// <summary>Шари пеньків — єдині, де малюється не все (VisibleInstanceCount ≥ 0).</summary>
	private static int VisibleStumps(WorldMap map) =>
		map.GetChildren().OfType<MultiMeshInstance3D>()
			.Select(m => m.Multimesh.VisibleInstanceCount)
			.Where(count => count >= 0)
			.Sum();
}
