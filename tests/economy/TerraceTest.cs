using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Тераса під будівлею: на схилі земля клітинки стає рівною на висоті середини,
/// а після знесення вертається до природної.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class TerraceTest
{
	[TestCase]
	public void TerraceFlattensTileAndRestores()
	{
		var map = AutoFree(new WorldMap())!;
		map.GenerateTerrain(5, RandomMap.Options(5, 40, Difficulty.Normal));
		AssertThat(map.HasHills).IsTrue();

		var tile = Enumerable.Range(0, map.Width * map.Height)
			.Select(i => new Vector2I(i % map.Width, i / map.Width))
			.OrderByDescending(map.SlopeAt)
			.First();
		float center = map.HeightAt(map.TileCenter(tile));
		var corner = map.TileCenter(tile) + new Vector3(0.8f, 0, 0.8f);
		float before = map.HeightAt(corner);
		AssertThat(Mathf.Abs(before - center)).IsGreater(0.05f);

		map.SetTerrace(tile, true);
		AssertThat(map.HasTerrace(tile)).IsTrue();
		AssertThat(map.HeightAt(corner)).IsEqualApprox(center, 0.06f);
		AssertThat(map.HeightAt(map.TileCenter(tile))).IsEqualApprox(center, 0.03f);

		map.SetTerrace(tile, false);
		AssertThat(map.HasTerrace(tile)).IsFalse();
		AssertThat(map.HeightAt(corner)).IsEqualApprox(before, 0.001f);
	}
}
