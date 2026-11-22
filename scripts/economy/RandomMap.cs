using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Campaign;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Вільна гра: карта й Корона щоразу інші — із зерна гри, тож збережена гра відтворює ті самі.
/// Місцевість описується тими самими рисами, що й карти кампанії (<see cref="MapOptions.Features"/>): річка з бродами
/// або озеро зі струмком, ставки, плавні, скелі, горби (часто зі скелею на схилі), гаї й поляни — кількість за розміром карти.
/// Табір Корони стає з випадкового боку, на відстані за складністю (легка — далі, важка — ближче), і склад табору
/// теж випадковий: легка — менший, важка — із зайвою заставою чи вежею.
/// Кидки — свій <see cref="RandomNumberGenerator"/> із зерна, а не GD.Rand: решта гри (погода, бій) від карти не залежить.
/// </summary>
public static class RandomMap
{
	/// <summary>Скільки разів пробувати інший розклад рис, якщо карта негодяща (табір відрізано водою, замало лісу чи скель).</summary>
	public const int Attempts = 20;

	/// <summary>
	/// Скільки перших спроб карта протистояння, якій випало розділення, справді розділена. Не вийшла придатною й за
	/// стільки — далі звичайна карта з бродами: краще гра без розділення, ніж місто без каменю.
	/// </summary>
	public const int SplitAttempts = 14;

	/// <summary>
	/// Частка карт протистояння, де річка без бродів ділить міста на частини: суперник на іншому березі, і перемогти без
	/// чайок не можна. Решта — звичайні карти з бродами.
	/// </summary>
	public const float SplitChance = 1f / 3f;

	/// <summary>Частка розділених карт на трьох-чотирьох гравців, де частин три, а не дві.</summary>
	private const float ThreePartsChance = 0.4f;

	/// <summary>
	/// Ближче за стільки клітинок від старту рукав річки не йде: довкола старту карта розчищає траву
	/// (<see cref="WorldMap.StartClearRadius"/>), і ближча річка дістала б перешийок — брід, якого не має бути.
	/// </summary>
	private const float ArmClearTiles = 7f;

	/// <summary>
	/// Риси місцевості й місце табору для цієї спроби (attempt — яка за ліком, кожна з іншими кидками).
	/// starts — місця старту гравців (частки карти; без них — один посередині). У протистоянні (кілька стартів)
	/// табір Корони — посередині, між гравцями; на розділеній карті (<see cref="SplitChance"/>) — у своєму клині між
	/// рукавами річки. crown — чи є Корона на карті.
	/// </summary>
	public static MapOptions Options(int seed, int size, Difficulty difficulty, int attempt = 0, IReadOnlyList<Vector2>? starts = null, bool crown = true)
	{
		var rng = new RandomNumberGenerator { Seed = (ulong)(uint)seed * 31 + (ulong)attempt };
		var features = new List<MapFeature>();
		var center = new Vector2(0.5f, 0.5f);
		starts ??= new[] { center };
		bool versus = starts.Count > 1;
		var split = versus && attempt < SplitAttempts ? PlanSplit(seed, size, starts, crown) : null;
		// Табір Корони: з випадкового боку, за складністю далі чи ближче (у частках карти від центру).
		float campDistance = difficulty switch { Difficulty.Easy => 0.42f, Difficulty.Hard => 0.3f, _ => 0.36f };
		float campAngle = rng.RandfRange(0f, Mathf.Tau);
		var camp = split?.Camp ?? (versus ? center
			: (center + new Vector2(DetMath.Cos(campAngle), DetMath.Sin(campAngle)) * campDistance).Clamp(new Vector2(0.12f, 0.12f), new Vector2(0.88f, 0.88f)));
		// Річка, ставки й скелі тримаються осторонь від місць старту й від табору.
		var keepOut = new List<(Vector2 At, float Radius)> { (camp, 0.14f) };
		foreach (var start in starts)
			keepOut.Add((start, versus ? 0.16f : 0.22f));
		float scale = size / 40f;

		// Рукави розділеної карти — останніми рисами: скеля не має лягти на воду перешийком.
		var arms = new List<MapFeature>();
		if (split is not null)
		{
			foreach (float angle in split.Arms)
			{
				var path = ArmPath(rng, angle);
				arms.Add(new MapFeature
				{
					Terrain = Terrain.Water,
					Path = path.Select(p => new List<float> { p.X, p.Y }).ToList(),
					// Ширина й нерівність — такі, щоб суцільна вода була щонайменше 2 клітинки: ні перешийка, ні мілини
					// для чайки.
					Width = rng.RandfRange(2.4f, 2.8f) * Mathf.Sqrt(scale),
					Wobble = 0.3f,
				});
				for (int i = 1; i < path.Count; i++)
					for (int k = 0; k < 4; k++)
						keepOut.Add((path[i - 1].Lerp(path[i], k / 4f), 0.05f));
			}
			// Кожній частині з містом — своя скеля й свій гай: камінь і дерево мають бути на кожному березі.
			foreach (var (from, to) in split.Shores)
			{
				var rock = SpotBetween(rng, from, to, keepOut);
				features.Add(new MapFeature { Terrain = Terrain.Rock, At = Coords(rock), Radius = rng.RandfRange(2.2f, 3.2f), RadiusY = rng.RandfRange(2f, 2.8f), Wobble = rng.RandfRange(1f, 1.5f) });
				keepOut.Add((rock, 0.1f));
				features.Add(new MapFeature { Terrain = Terrain.Forest, At = Coords(SpotBetween(rng, from, to, keepOut)), Radius = rng.RandfRange(3.5f, 5f), RadiusY = rng.RandfRange(3.5f, 5f), Density = 0.85f, Wobble = 1f, Over = new List<Terrain> { Terrain.Grass } });
			}
		}

		// Розділена карта вже має річку — рукави; звичайна — річку з бродами або озеро зі струмком.
		bool river = split is null && rng.Randf() < 0.7f;
		if (river)
		{
			var path = RiverPath(rng, keepOut);
			float width = rng.RandfRange(1.5f, 2.2f) * Mathf.Sqrt(scale);
			features.Add(new MapFeature
			{
				Terrain = Terrain.Water,
				Path = path.Select(p => new List<float> { p.X, p.Y }).ToList(),
				Width = width,
				Wobble = rng.RandfRange(0.4f, 0.9f),
				Fords = new List<float> { rng.RandfRange(0.28f, 0.42f), rng.RandfRange(0.58f, 0.74f) },
			});
			// Плавні на одному з берегів: вода плямами.
			if (rng.Randf() < 0.45f)
			{
				var at = path[rng.RandiRange(1, path.Count - 2)];
				features.Add(new MapFeature { Terrain = Terrain.Water, At = Coords(at), Radius = rng.RandfRange(3f, 4.5f), RadiusY = rng.RandfRange(2.5f, 4f), Density = 0.35f, Wobble = 1f, Over = new List<Terrain> { Terrain.Grass } });
			}
		}
		else if (split is null)
		{
			// Озеро зі струмком до краю карти: чайкам є де плавати, а між берегами — брід.
			var lake = Spot(rng, keepOut, 0.1f);
			float radius = rng.RandfRange(3.5f, 5f) * scale;
			features.Add(new MapFeature { Terrain = Terrain.Water, At = Coords(lake), Radius = radius, RadiusY = radius * rng.RandfRange(0.7f, 1f), Wobble = 1.2f });
			var edge = EdgePoint(rng, rng.RandiRange(0, 3));
			features.Add(new MapFeature
			{
				Terrain = Terrain.Water,
				Path = new List<List<float>> { Coords(lake), Coords((lake + edge) / 2f + Jitter(rng, 0.08f)), Coords(edge) },
				Width = 1.5f,
				Wobble = 0.5f,
				Fords = new List<float> { rng.RandfRange(0.45f, 0.7f) },
			});
			keepOut.Add((lake, radius / size + 0.06f));
		}

		// Ставки.
		int ponds = rng.RandiRange(size < 36 ? 0 : 1, size > 48 ? 3 : 2);
		for (int i = 0; i < ponds; i++)
		{
			var at = Spot(rng, keepOut, 0.1f);
			features.Add(new MapFeature { Terrain = Terrain.Water, At = Coords(at), Radius = rng.RandfRange(1.6f, 2.6f), RadiusY = rng.RandfRange(1.4f, 2.2f), Wobble = 0.8f });
			keepOut.Add((at, 0.09f));
		}

		// Скелі й горби: частина горбів — зі скелею на схилі (каменоломня стає на схилі), решта трав'яні.
		int rocks = Mathf.RoundToInt(2 + size / 18f);
		var rockSpots = new List<Vector2>();
		for (int i = 0; i < rocks; i++)
		{
			var at = Spot(rng, keepOut, 0.08f);
			features.Add(new MapFeature { Terrain = Terrain.Rock, At = Coords(at), Radius = rng.RandfRange(2f, 3.2f), RadiusY = rng.RandfRange(1.8f, 2.8f), Wobble = rng.RandfRange(1f, 1.5f) });
			keepOut.Add((at, 0.1f));
			rockSpots.Add(at);
		}
		int hills = rng.RandiRange(2, size > 44 ? 5 : 4);
		for (int i = 0; i < hills; i++)
		{
			bool rocky = i < rockSpots.Count && rng.Randf() < 0.6f;
			var at = rocky ? rockSpots[i] + Jitter(rng, 0.05f) : Spot(rng, keepOut.Take(2).ToList(), 0.12f);
			features.Add(new MapFeature { Hill = rng.RandfRange(1.4f, 3.4f), At = Coords(at), Radius = rng.RandfRange(4f, 7f), RadiusY = rng.RandfRange(4f, 7f), Wobble = 1.2f });
		}

		// Гаї й поляни поверх лісу з шуму.
		int groves = rng.RandiRange(1, 2);
		for (int i = 0; i < groves; i++)
			features.Add(new MapFeature { Terrain = Terrain.Forest, At = Coords(Spot(rng, keepOut.Take(2).ToList(), 0.1f)), Radius = rng.RandfRange(4f, 6f), RadiusY = rng.RandfRange(4f, 7f), Density = 0.85f, Wobble = 1f, Over = new List<Terrain> { Terrain.Grass } });
		int clearings = rng.RandiRange(1, 2);
		for (int i = 0; i < clearings; i++)
			features.Add(new MapFeature { Terrain = Terrain.Grass, At = Coords(Spot(rng, new List<(Vector2, float)>(), 0.1f)), Radius = rng.RandfRange(3f, 5f), RadiusY = rng.RandfRange(3f, 5f), Density = 0.8f, Wobble = 1f, Over = new List<Terrain> { Terrain.Forest } });

		features.AddRange(arms);
		return new MapOptions
		{
			Size = size,
			Forest = rng.RandfRange(0.02f, 0.16f),
			Camp = Coords(camp),
			Features = features,
			Parts = split?.Parts ?? 0,
		};
	}

	/// <summary>
	/// Корона цієї гри: табір з основи (після складності й великих боїв) у випадковому порядку; легка — без однієї-двох
	/// будівель і часом без частоколу, важка — із зайвою заставою чи вежею. Застава лишається завжди.
	/// </summary>
	public static RoyalDef Royal(int seed, RoyalDef royal, GameRules rules)
	{
		var rng = new RandomNumberGenerator { Seed = (ulong)(uint)seed * 97 + 5 };
		var camp = royal.Camp.ToList();
		Shuffle(rng, camp);
		bool palisade = royal.Palisade;
		switch (rules.Difficulty)
		{
			case Difficulty.Easy:
				for (int i = rng.RandiRange(1, 2); i > 0 && camp.Count > 1; i--)
				{
					// Прибираємо що завгодно, крім останньої застави (без неї Корона нічого не набирає).
					int at = camp.FindLastIndex(id => id != BuildingIds.RoyalBarracks || camp.Count(c => c == BuildingIds.RoyalBarracks) > 1);
					if (at >= 0)
						camp.RemoveAt(at);
				}
				palisade = royal.Palisade && rng.Randf() < 0.5f;
				break;
			case Difficulty.Hard:
				for (int i = rng.RandiRange(1, 2); i > 0; i--)
					camp.Add(rng.Randf() < 0.5f ? BuildingIds.RoyalBarracks : BuildingIds.Watchtower);
				palisade = true;
				break;
		}
		// Випадкова карта не будує бастіонної фортеці (FortPlan — лише в Кодаку).
		return royal with { Camp = camp, Palisade = palisade, Bastions = false };
	}

	/// <summary>
	/// Розділена карта: кути рукавів річки (від середини карти до краю), місце табору Корони, скільки частин з містами
	/// і в яких межах кутів лежить кожна така частина (там стає її скеля й гай).
	/// </summary>
	private sealed record SplitPlan(List<float> Arms, Vector2? Camp, int Parts, List<(float From, float To)> Shores);

	/// <summary>
	/// Чи ділить річка цю карту протистояння, і як. Кидки — лише із зерна гри (не зі спроби), тож усі спроби однієї гри
	/// ділять карту однаково, а від спроби залежить лише вигин рукавів. Рукави йдуть від середини до краю посередині між
	/// сусідніми стартами — розрізом стає не кожен такий проміжок, а стільки, скільки частин: двоє гравців — дві частини,
	/// троє-четверо — дві, іноді три (четверо на дві — пара проти пари). З Короною один розріз роздвоюється, і між
	/// двома рукавами — клин, де стоїть її табір: Корона нікому не ближча, і до неї теж лише чайкою.
	/// </summary>
	private static SplitPlan? PlanSplit(int seed, int size, IReadOnlyList<Vector2> starts, bool crown)
	{
		var rng = new RandomNumberGenerator { Seed = (ulong)(uint)seed * 53 + 7 };
		if (rng.Randf() >= SplitChance)
			return null;
		var center = new Vector2(0.5f, 0.5f);
		var cities = starts
			.Select(s => (Angle: Mathf.PosMod(DetMath.Atan2(s.Y - center.Y, s.X - center.X), Mathf.Tau), Distance: s.DistanceTo(center) * size))
			.OrderBy(c => c.Angle)
			.ToList();
		int n = cities.Count;
		// Проміжок i — між містом i та наступним за кутом: середина й половина ширини.
		var gaps = Enumerable.Range(0, n).Select(i =>
		{
			float from = cities[i].Angle;
			float to = i + 1 < n ? cities[i + 1].Angle : cities[0].Angle + Mathf.Tau;
			return (Mid: (from + to) / 2f, Half: (to - from) / 2f, Near: Mathf.Min(cities[i].Distance, cities[(i + 1) % n].Distance));
		}).ToList();

		int parts = n == 2 ? 2 : rng.Randf() < ThreePartsChance ? 3 : 2;
		List<int> cuts;
		if (n == 4 && parts == 2)
		{
			int first = rng.RandiRange(0, 1);
			cuts = new List<int> { first, first + 2 };
		}
		else
		{
			var order = Enumerable.Range(0, n).ToList();
			Shuffle(rng, order);
			cuts = order.Take(parts).OrderBy(i => i).ToList();
		}

		// Клин Корони — у найширшому з розрізів: там табору найпросторіше.
		int crownCut = -1;
		if (crown)
		{
			float widest = cuts.Max(g => gaps[g].Half);
			var widestCuts = cuts.Where(g => gaps[g].Half >= widest - 0.01f).ToList();
			crownCut = widestCuts[rng.RandiRange(0, widestCuts.Count - 1)];
		}
		var arms = new List<float>();
		Vector2? camp = null;
		foreach (int g in cuts)
		{
			var (mid, half, near) = gaps[g];
			if (g != crownCut)
			{
				arms.Add(mid);
				continue;
			}
			// Клин якнайширший, але рукав не ближче за ArmClearTiles до сусідніх стартів.
			float sine = Mathf.Min(1f, ArmClearTiles / near);
			float spread = Mathf.Clamp(half - DetMath.Atan2(sine, Mathf.Sqrt(1f - sine * sine)), half * 0.25f, half * 0.6f);
			arms.Add(mid - spread);
			arms.Add(mid + spread);
			camp = (center + new Vector2(DetMath.Cos(mid), DetMath.Sin(mid)) * 0.34f).Clamp(new Vector2(0.12f, 0.12f), new Vector2(0.88f, 0.88f));
		}
		arms.Sort();

		// Береги з містами — проміжки між сусідніми рукавами, крім клину Корони (у ньому стартів немає).
		var shores = new List<(float From, float To)>();
		for (int i = 0; i < arms.Count; i++)
		{
			float from = arms[i];
			float to = i + 1 < arms.Count ? arms[i + 1] : arms[0] + Mathf.Tau;
			if (cities.Exists(c => InArc(c.Angle, from, to)))
				shores.Add((from, to));
		}
		return new SplitPlan(arms, camp, parts, shores);
	}

	private static bool InArc(float angle, float from, float to) => Mathf.PosMod(angle - from, Mathf.Tau) < to - from;

	/// <summary>Рукав річки: від середини карти під кутом angle до краю (трохи за край), з легким вигином.</summary>
	private static List<Vector2> ArmPath(RandomNumberGenerator rng, float angle)
	{
		var center = new Vector2(0.5f, 0.5f);
		var dir = new Vector2(DetMath.Cos(angle), DetMath.Sin(angle));
		const float Beyond = 0.54f;
		float ToEdge(float d) => Mathf.Abs(d) < 0.001f ? float.MaxValue : Beyond / Mathf.Abs(d);
		float length = Mathf.Min(ToEdge(dir.X), ToEdge(dir.Y));
		var side = new Vector2(-dir.Y, dir.X);
		return new List<Vector2>
		{
			center,
			center + dir * (length * 0.5f) + side * rng.RandfRange(-0.025f, 0.025f),
			center + dir * length,
		};
	}

	/// <summary>Випадкове місце між рукавами з кутами from…to (у частках карти від середини) поза зонами keepOut.</summary>
	private static Vector2 SpotBetween(RandomNumberGenerator rng, float from, float to, List<(Vector2 At, float Radius)> keepOut)
	{
		var center = new Vector2(0.5f, 0.5f);
		var best = center;
		float bestClearance = float.MinValue;
		// Не впритул до рукава: кут — із запасом, щоб скеля й гай лягли на свій берег.
		float margin = Mathf.Min(0.2f, (to - from) / 4f);
		for (int attempt = 0; attempt < 40; attempt++)
		{
			float angle = rng.RandfRange(from + margin, to - margin);
			var at = (center + new Vector2(DetMath.Cos(angle), DetMath.Sin(angle)) * rng.RandfRange(0.16f, 0.42f))
				.Clamp(new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f));
			float clearance = keepOut.Min(zone => at.DistanceTo(zone.At) - zone.Radius);
			if (clearance >= 0.05f)
				return at;
			if (clearance > bestClearance)
			{
				best = at;
				bestClearance = clearance;
			}
		}
		return best;
	}

	/// <summary>Річка від краю до іншого краю через дві-три проміжні точки; обминає старт і табір (кілька спроб, далі — як вийде).</summary>
	private static List<Vector2> RiverPath(RandomNumberGenerator rng, List<(Vector2 At, float Radius)> keepOut)
	{
		List<Vector2> best = new();
		for (int attempt = 0; attempt < 24; attempt++)
		{
			int side = rng.RandiRange(0, 3);
			var from = EdgePoint(rng, side);
			var to = EdgePoint(rng, (side + rng.RandiRange(1, 3)) % 4);
			// Річка перетинає карту, а не зрізає кут: між кінцями — хоча б три чверті сторони.
			if (from.DistanceTo(to) < 0.75f)
				continue;
			var path = new List<Vector2> { from };
			int middle = rng.RandiRange(2, 3);
			for (int i = 1; i <= middle; i++)
				path.Add(from.Lerp(to, i / (middle + 1f)) + Jitter(rng, 0.12f));
			path.Add(to);
			bool clear = keepOut.All(zone => Enumerable.Range(0, path.Count - 1).All(i => DistanceToSegment(zone.At, path[i], path[i + 1]) > zone.Radius));
			if (clear)
				return path;
			best = path;
		}
		return best;
	}

	/// <summary>Точка трохи за краєм карти з боку side (0 — північ, 1 — схід, 2 — південь, 3 — захід).</summary>
	private static Vector2 EdgePoint(RandomNumberGenerator rng, int side)
	{
		float along = rng.RandfRange(0.15f, 0.85f);
		return side switch
		{
			0 => new Vector2(along, -0.05f),
			1 => new Vector2(1.05f, along),
			2 => new Vector2(along, 1.05f),
			_ => new Vector2(-0.05f, along),
		};
	}

	/// <summary>Випадкове місце на карті (з відступом від краю) поза зонами keepOut, з запасом margin; не знайшлося — найдальше з пробуваних.</summary>
	private static Vector2 Spot(RandomNumberGenerator rng, List<(Vector2 At, float Radius)> keepOut, float margin)
	{
		var best = new Vector2(0.5f, 0.5f);
		float bestClearance = float.MinValue;
		for (int attempt = 0; attempt < 40; attempt++)
		{
			var at = new Vector2(rng.RandfRange(0.1f, 0.9f), rng.RandfRange(0.1f, 0.9f));
			float clearance = keepOut.Count == 0 ? 1f : keepOut.Min(zone => at.DistanceTo(zone.At) - zone.Radius);
			if (clearance >= margin)
				return at;
			if (clearance > bestClearance)
			{
				best = at;
				bestClearance = clearance;
			}
		}
		return best;
	}

	private static Vector2 Jitter(RandomNumberGenerator rng, float amount) =>
		new(rng.RandfRange(-amount, amount), rng.RandfRange(-amount, amount));

	private static List<float> Coords(Vector2 at) => new() { at.X, at.Y };

	private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b) =>
		p.DistanceTo(Geometry2D.GetClosestPointToSegment(p, a, b));

	private static void Shuffle<T>(RandomNumberGenerator rng, List<T> list)
	{
		for (int i = list.Count - 1; i > 0; i--)
		{
			int j = rng.RandiRange(0, i);
			(list[i], list[j]) = (list[j], list[i]);
		}
	}
}
