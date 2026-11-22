using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Visual;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Місця біля будівель: spots, front_yaw і enter у models.json посилаються на справжні будівлі й файли,
/// кліпи є в моделі жителя, маркери стають у моделі як задано (з поворотом), і житель обходить будівлю, а не йде крізь неї.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class SpotsTest
{
	[TestCase]
	public void SpotKeysClipsAndEnterPointAtRealModels()
	{
		var def = ModelLibrary.Def;
		var ids = def.Buildings.Keys.ToHashSet();
		var files = def.Buildings.Values.SelectMany(levels => levels).Select(System.IO.Path.GetFileNameWithoutExtension).ToHashSet();
		var clips = Clips(def.Characters["townie"]).Intersect(Clips(def.Characters["townette"])).ToHashSet();
		var problems = new List<string>();
		foreach (string key in def.Spots.Keys.Concat(def.FrontYaw.Keys).Concat(def.Enter))
		{
			if (!ids.Contains(key) && !files.Contains(key))
				problems.Add($"{key}: немає ні такої будівлі, ні файлу моделі");
		}
		foreach (var (key, spots) in def.Spots)
		{
			foreach (var spot in spots.Work.Append(spots.Door).OfType<SpotDef>())
			{
				if (!clips.Contains(spot.Clip))
					problems.Add($"spots {key}: кліпу {spot.Clip} немає в жителя й жительки");
				if (spot.Position is { Count: not (2 or 3) })
					problems.Add($"spots {key}: position — 2 або 3 числа");
			}
		}
		AssertThat(problems).IsEmpty();
	}

	[TestCase]
	public void PerFileFrontYawWinsOverBuildingId()
	{
		// Повернуто лише 2–3 рівень ратуші; рибальня — усі рівні за id.
		AssertThat(ModelLibrary.FrontYaw("guild_hall", "ratusha_1")).IsEqual(0f);
		AssertThat(ModelLibrary.FrontYaw("guild_hall", "ratusha_2")).IsEqual(90f);
		AssertThat(ModelLibrary.FrontYaw("fishing_hut", "fishing_hut_3")).IsEqual(90f);
		AssertThat(ModelLibrary.FrontYaw("school", "church")).IsEqual(-90f);
	}

	[TestCase]
	public void MarkersFollowTheModelTurn()
	{
		var root = new Node3D();
		((SceneTree)Engine.GetMainLoop()).Root.AddChild(root);
		try
		{
			// Кузня не повернута: коваль спереду (+Z), обличчям до будівлі (−Z).
			var forge = ModelLibrary.Building("forge", 1, out _)!;
			root.AddChild(forge);
			var (door, work) = BuildingSpots.Find(forge);
			AssertThat(door).IsNotNull();
			AssertThat(work.Count).IsEqual(1);
			var smith = BuildingSpots.Spot(work[0], Vector3.Zero);
			AssertThat(smith.Clip).IsEqual("chop");
			AssertThat(smith.Position.Z).IsGreater(0.3f);
			AssertThat(Mathf.Abs(Mathf.AngleDifference(smith.Yaw, Mathf.Pi))).IsLess(0.01f);

			// Каменоломня повернута на 90° проти годинникової: місце з рамки моделі (+X) опиняється в −Z світу.
			var quarry = ModelLibrary.Building("quarry", 1, out _)!;
			quarry.Position = new Vector3(10, 0, 0);
			root.AddChild(quarry);
			var (_, rocks) = BuildingSpots.Find(quarry);
			var digger = BuildingSpots.Spot(rocks[0], Vector3.Zero);
			AssertThat(digger.Position.X).IsGreater(10f);
			AssertThat(Mathf.Abs(Mathf.AngleDifference(digger.Yaw, Mathf.Pi))).IsLess(0.01f);

			// Двері за замовчуванням — посередині переду; у склад заходять.
			var storage = ModelLibrary.Building("storage_shed", 1, out _)!;
			root.AddChild(storage);
			AssertThat(storage.HasMeta(ModelLibrary.EnterMeta)).IsTrue();
			var front = BuildingSpots.Spot(BuildingSpots.Find(storage).Door, Vector3.Zero);
			AssertThat(front.Position.Z).IsGreater(0.5f);
			AssertThat(BuildingSpots.Inside(Vector3.Zero, front).Z).IsLess(front.Position.Z);
		}
		finally
		{
			root.Free();
		}
	}

	[TestCase]
	public void ShiftAndWalkAroundStayOutside()
	{
		var spot = new BuildingSpot(new Vector3(0, 0, 1), Mathf.Pi, "idle");
		AssertThat(BuildingSpots.Shifted(spot, 0)).IsEqual(spot);
		float first = BuildingSpots.Shifted(spot, 1).Position.X, second = BuildingSpots.Shifted(spot, 2).Position.X;
		AssertThat(first * second).IsLess(0f); // по різні боки

		// Від переду до заду — по колу, жодна точка не ближча до центру, ніж радіус.
		var around = BuildingSpots.Around(Vector3.Zero, 1.5f, new Vector3(0, 0, 1.5f), new Vector3(0, 0, -1.5f));
		AssertThat(around.Count).IsGreaterEqual(3);
		AssertThat(around.All(p => Mathf.Abs(p.Length() - 1.5f) < 0.01f)).IsTrue();
	}

	private static List<string> Clips(string path)
	{
		var root = GD.Load<PackedScene>(path).Instantiate();
		var clips = root.FindChild("AnimationPlayer", recursive: true, owned: false) is AnimationPlayer player
			? player.GetAnimationList().ToList()
			: new List<string>();
		root.Free();
		return clips;
	}
}
