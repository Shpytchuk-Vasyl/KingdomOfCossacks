using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Випадкові карти вільної гри: з будь-якого зерна, розміру й складності виходить придатна карта —
/// є трава, ліс, скелі й берег, до яких дійти від Ратуші, коронний табір має місце й дорогу; те саме зерно дає ту саму
/// карту (збереження), інше — іншу. Табір Корони — за складністю.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class FreePlayMapTest
{
	[TestCase]
	public void RandomMapsArePlayable()
	{
		var royal = EconomyBalance.Load().Royal;
		var problems = new List<string>();
		foreach (var size in new[] { 32, 40, 52 })
			foreach (var difficulty in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
				for (int seed = 1; seed <= 6; seed++)
				{
					var map = AutoFree(new WorldMap())!;
					var rules = GameRules.FreePlayDefault with { Difficulty = difficulty };
					var crown = RandomMap.Royal(seed, royal, rules);
					map.CampBuildings = crown.Camp.Count;
					map.CampWalled = crown.Palisade;
					bool playable = false;
					for (int attempt = 0; attempt < RandomMap.Attempts && !playable; attempt++)
					{
						map.GenerateTerrain(seed, RandomMap.Options(seed, size, difficulty, attempt));
						playable = map.IsPlayable(out _);
					}
					if (!playable)
					{
						map.IsPlayable(out string why);
						problems.Add($"{size} {difficulty} зерно {seed}: {why}");
						continue;
					}
					var center = new Vector2I(map.Width / 2, map.Height / 2);
					if ((map.CampSlots[0] - center).Length() < 8)
						problems.Add($"{size} {difficulty} зерно {seed}: табір {map.CampSlots[0]} надто близько до Ратуші");
				}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>
	/// Карти протистояння на 2–4 міста — з Короною (і у «Великих боях», де табір удвічі більший) та без — придатні.
	/// Розділені річкою без бродів (перші шість таких зерен кожного розкладу): міста на різних берегах суходолом не
	/// сполучені, але чайка від кожного берега випливе до інших; табір Корони — на своєму березі, теж лише чайкою.
	/// </summary>
	[TestCase]
	public void VersusMapsSplitByRiver()
	{
		var balance = EconomyBalance.Load();
		var problems = new List<string>();
		foreach (int players in new[] { 2, 3, 4 })
			foreach (var rules in new[]
			{
				GameRules.FreePlayDefault with { AiRivals = players - 1 },
				GameRules.FreePlayDefault with { AiRivals = players - 1, UnlimitedBuilding = true, BigBattles = true },
				GameRules.FreePlayDefault with { AiRivals = players - 1, Royals = false },
			})
				for (int seed = 1, split = 0; seed <= 40 && split < 6; seed++)
				{
					int size = players switch { 2 => 40, 3 => 48, _ => 52 };
					var map = AutoFree(new WorldMap())!;
					map.Width = map.Height = size;
					map.StartPoints = WorldMap.StartLayout(players);
					var crown = rules.Royals ? RandomMap.Royal(seed, FreePlayDef.Loaded.Apply(balance.Royal, rules), rules) : null;
					map.CampBuildings = crown?.Camp.Count ?? 0;
					map.CampWalled = crown?.Palisade ?? false;
					map.GenerateRandomTerrain(seed, size, rules.Difficulty);
					string name = $"{players} гравці, табір {map.CampBuildings}, зерно {seed}";
					if (!map.IsPlayable(out string why))
						problems.Add($"{name}: {why}");
					bool planned = RandomMap.Options(seed, size, rules.Difficulty, 0, map.StartPoints, crown is not null).Parts > 0;
					if (planned && map.Parts == 0)
						problems.Add($"{name}: розділення не вдалося");
					if (map.Parts == 0)
						continue;
					split++;
					var shores = Enumerable.Range(0, players).Select(i => map.LandOf(map.StartTile(i))).Distinct().Count();
					if (shores != map.Parts)
						problems.Add($"{name}: берегів з містами {shores}, а мало бути {map.Parts}");
					// Рукави сходяться посередині карти: кожен берег з містом (і табір) має торкатися цієї води.
					var water = WaterFrom(map, new Vector2I(size / 2, size / 2));
					var touching = water.SelectMany(w => Sides.Select(s => map.LandOf(w + s))).ToHashSet();
					for (int i = 0; i < players; i++)
					{
						if (!touching.Contains(map.LandOf(map.StartTile(i))))
							problems.Add($"{name}: від берега міста {i} чайці не випливти до інших");
					}
					if (map.CampBuildings > 0 && !touching.Contains(map.LandOf(map.CampSlots[0])))
						problems.Add($"{name}: до табору Корони чайці не доплисти");
				}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>Річка ділить приблизно третину карт протистояння (на 300 зернах — від 25 до 42 %), а гру наодинці — ніколи.</summary>
	[TestCase]
	public void SplitIsAThird()
	{
		var two = WorldMap.StartLayout(2);
		int split = Enumerable.Range(1, 300).Count(seed => RandomMap.Options(seed, 40, Difficulty.Normal, 0, two).Parts > 0);
		AssertThat(split).IsBetween(75, 126);
		AssertThat(Enumerable.Range(1, 60).Any(seed => RandomMap.Options(seed, 40, Difficulty.Normal).Parts > 0)).IsFalse();
	}

	private static readonly Vector2I[] Sides = { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };

	/// <summary>Вода, куди допливе чайка від найближчої до клітинки води (як шукає шлях чайка — сусіди по сторонах).</summary>
	private static HashSet<Vector2I> WaterFrom(WorldMap map, Vector2I near)
	{
		var seen = new HashSet<Vector2I>();
		if (map.NearestWater(near, 3) is not { } start)
			return seen;
		var queue = new Queue<Vector2I>();
		seen.Add(start);
		queue.Enqueue(start);
		while (queue.Count > 0)
		{
			var tile = queue.Dequeue();
			foreach (var step in Sides)
			{
				if (map.IsSwimmable(tile + step) && seen.Add(tile + step))
					queue.Enqueue(tile + step);
			}
		}
		return seen;
	}

	/// <summary>Те саме зерно — та сама карта (так «Продовжити» відтворює місцевість), інше зерно — інша.</summary>
	[TestCase]
	public void SameSeedSameMap()
	{
		string Picture(int seed)
		{
			var map = AutoFree(new WorldMap())!;
			map.GenerateTerrain(seed, RandomMap.Options(seed, 40, Difficulty.Normal));
			return string.Concat(Enumerable.Range(0, map.Width * map.Height).Select(i => (int)map.TerrainAt(new Vector2I(i % map.Width, i / map.Width))));
		}
		AssertThat(Picture(7)).IsEqual(Picture(7));
		AssertThat(Picture(7)).IsNotEqual(Picture(8));
	}

	/// <summary>Легка Корона — менший табір і далі від міста, важка — більший і ближче; застава лишається завжди.</summary>
	[TestCase]
	public void CrownFollowsDifficulty()
	{
		var royal = EconomyBalance.Load().Royal;
		var easy = RandomMap.Royal(3, royal, GameRules.FreePlayDefault with { Difficulty = Difficulty.Easy });
		var normal = RandomMap.Royal(3, royal, GameRules.FreePlayDefault);
		var hard = RandomMap.Royal(3, royal, GameRules.FreePlayDefault with { Difficulty = Difficulty.Hard });
		AssertThat(easy.Camp.Count).IsLess(royal.Camp.Count);
		AssertThat(normal.Camp.Count).IsEqual(royal.Camp.Count);
		AssertThat(hard.Camp.Count).IsGreater(royal.Camp.Count);
		AssertThat(hard.Palisade).IsTrue();
		foreach (var crown in new[] { easy, normal, hard })
			AssertThat(crown.Camp.Contains(BuildingIds.RoyalBarracks)).IsTrue();

		var center = new Vector2(0.5f, 0.5f);
		float Distance(Difficulty difficulty)
		{
			var camp = RandomMap.Options(3, 40, difficulty).Camp!;
			return new Vector2(camp[0], camp[1]).DistanceTo(center);
		}
		AssertThat(Distance(Difficulty.Easy)).IsGreater(Distance(Difficulty.Hard));
	}
}
