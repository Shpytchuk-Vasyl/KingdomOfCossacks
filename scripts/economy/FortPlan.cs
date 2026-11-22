using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Бастіонна фортеця Корони (місія «Кодак») — замість звичайної прямокутної рамки частоколу.
/// Обрис — за планом Кодака 1639 року (Геткант, Плейтнер): майже квадрат; з боку степу — два повні бастіони,
/// над рікою — два напівбастіони й «кліщі» (вал заломлюється всередину, за кручею). Ріки поруч немає — повні
/// бастіони на всіх чотирьох кутах.
/// Обрис — ламана в клітинках: стіни стають на клітинки, крізь які вона йде (суцільно по чотирьох сусідах — крізь кут
/// ніхто не прослизне), а вал із частоколом малюється точно по ній (<see cref="TraceAt"/>), тож грані бастіонів рівні,
/// а не сходинками. Будує <see cref="WorldMap"/> при генерації — після завантаження збереження фортеця та сама.
/// </summary>
public sealed class FortPlan
{
	// Бастіон (у клітинках від кута куртин): корінь флангу — за Flank уздовж куртини, фланг виходить на Shoulder назовні,
	// вістря — на Salient за кут по обох осях. Вістря ~62°, грань — ~4 клітинки: читається як бастіон, а не як вежа.
	private const int Flank = 2;
	private const int Shoulder = 1;
	private const int Salient = 2;
	// Напівбастіон над рікою: вістря — на лінії кручі, на HalfSalient за куртину.
	private const float HalfSalient = 1.5f;
	// «Кліщі»: на скільки клітинок вал над рікою заломлюється всередину посередині.
	private const float Tenaille = 2f;

	/// <summary>Половина куртин: поперек ріки (X) й уздовж неї (Y); більші — коли будівлі табору не вміщаються.</summary>
	private static readonly Vector2I[] RiverSizes = { new(4, 5), new(4, 6), new(4, 7), new(5, 7), new(5, 8), new(6, 9) };
	private static readonly Vector2I[] SquareSizes = { new(4, 4), new(5, 5), new(6, 6), new(7, 7) };

	/// <summary>Розміри фортеці від найменшої: з рікою — видовжена вздовж берега.</summary>
	public static IEnumerable<Vector2I> Sizes(bool river) => river ? RiverSizes : SquareSizes;

	/// <summary>Клітинка посередині фортеці.</summary>
	public Vector2I Center { get; private set; }

	/// <summary>Бік до ріки (одиничний уздовж осі) або нуль.</summary>
	public Vector2I River { get; private set; }

	/// <summary>Клітинки валу з частоколом і брамою.</summary>
	public HashSet<Vector2I> Walls { get; } = new();

	/// <summary>Брама — посередині прямої куртини з боку міста гравця.</summary>
	public Vector2I Gate { get; private set; }

	/// <summary>Клітинки всередині валу (без самого валу).</summary>
	public HashSet<Vector2I> Inside { get; } = new();

	/// <summary>Смуга в клітинку довкола валу знадвору: суходіл (рів і берег), щоб обійти фортецю й пристати чайкою.</summary>
	public HashSet<Vector2I> Ring { get; } = new();

	/// <summary>Місця під будівлі (через клітинку одне від одного, від валу й від брами), від середини назовні.</summary>
	public List<Vector2I> Slots { get; } = new();

	/// <summary>Ламана обрису (замкнена) у клітинках: середина клітинки (x, y) — точка (x, y).</summary>
	public List<Vector2> Outline { get; } = new();

	// Шматки обрису в кожній клітинці валу: пари точок (кінці відрізка) у клітинках.
	private readonly Dictionary<Vector2I, List<Vector2>> _pieces = new();
	// Можливі брами: клітинка посередині куртини й напрям назовні.
	private readonly List<(Vector2I Tile, Vector2I Out)> _gates = new();

	/// <summary>Усе, що займає фортеця: вал, нутро й смуга довкола.</summary>
	public IEnumerable<Vector2I> Footprint => Walls.Concat(Inside).Concat(Ring);

	/// <summary>
	/// Фортеця з серединою в (0, 0): river — бік до ріки (нуль — бастіони з усіх боків), half — половина куртин
	/// (X — поперек ріки, Y — уздовж). null — менше місць під будівлі, ніж buildings.
	/// </summary>
	public static FortPlan? Local(Vector2I river, Vector2I half, int buildings)
	{
		var plan = new FortPlan { River = river };
		bool hasRiver = river != Vector2I.Zero;
		var turn = hasRiver ? river : Vector2I.Right;
		plan.Outline.AddRange(Canonical(half.X, half.Y, hasRiver).Select(p => Turn(p, turn)));
		foreach (var (tile, outward) in CanonicalGates(half.X, half.Y, hasRiver))
			plan._gates.Add((Turn(tile, turn), Turn(outward, turn)));
		plan.Trace();
		plan.Fill();
		plan.PickSlots();
		return plan.Slots.Count >= buildings ? plan : null;
	}

	/// <summary>Та сама фортеця з серединою в center; брама — на куртині, найближчій до toward (міста гравця).</summary>
	public FortPlan Placed(Vector2I center, Vector2I toward)
	{
		var plan = new FortPlan { Center = center, River = River };
		plan.Outline.AddRange(Outline.Select(p => p + center));
		plan.Walls.UnionWith(Walls.Select(t => t + center));
		plan.Inside.UnionWith(Inside.Select(t => t + center));
		plan.Ring.UnionWith(Ring.Select(t => t + center));
		plan.Slots.AddRange(Slots.Select(t => t + center));
		foreach (var (tile, pieces) in _pieces)
			plan._pieces[tile + center] = pieces.Select(p => p + center).ToList();
		plan._gates.AddRange(_gates.Select(g => (g.Tile + center, g.Out)));
		plan.Gate = plan._gates.MinBy(g => (g.Tile + g.Out - toward).LengthSquared()).Tile;
		return plan;
	}

	/// <summary>
	/// Частокіл на валу в клітинці tile: пари точок — кінці відрізків обрису в метрах від середини клітинки
	/// (x — по X, y — по Z); відрізок нульової довжини — кіл на розі сусідніх клітинок. null — тут не вал.
	/// </summary>
	public Vector2[]? TraceAt(Vector2I tile, float tileSize) =>
		_pieces.TryGetValue(tile, out var pieces) ? pieces.Select(p => (p - tile) * tileSize).ToArray() : null;

	/// <summary>
	/// Обрис, коли ріка — на схід (+X), а північ — -Y; за годинниковою стрілкою від вістря північно-західного бастіону.
	/// Кути куртин — (±hx, ±hy); прямі куртини й фланги йдуть серединами клітинок.
	/// </summary>
	private static List<Vector2> Canonical(int hx, int hy, bool river)
	{
		var points = new List<Vector2>
		{
			// Північно-західний бастіон (степ): вістря, плече, корінь флангу.
			new(-hx - Salient, -hy - Salient), new(-hx + Flank, -hy - Shoulder), new(-hx + Flank, -hy),
			// Північна куртина — до флангу північно-східного (напів)бастіону.
			new(hx - Flank, -hy), new(hx - Flank, -hy - Shoulder),
		};
		if (river)
		{
			// Над рікою: вістря напівбастіону на кручі, «кліщі» посередині, вістря другого напівбастіону.
			points.Add(new(hx, -hy - HalfSalient));
			points.Add(new(hx - Tenaille, 0));
			points.Add(new(hx, hy + HalfSalient));
		}
		else
		{
			points.Add(new(hx + Salient, -hy - Salient));
			points.Add(new(hx + Shoulder, -hy + Flank));
			points.Add(new(hx, -hy + Flank));
			points.Add(new(hx, hy - Flank));
			points.Add(new(hx + Shoulder, hy - Flank));
			points.Add(new(hx + Salient, hy + Salient));
		}
		points.AddRange(new Vector2[]
		{
			// Південно-східний фланг, південна куртина, південно-західний бастіон.
			new(hx - Flank, hy + Shoulder), new(hx - Flank, hy),
			new(-hx + Flank, hy), new(-hx + Flank, hy + Shoulder), new(-hx - Salient, hy + Salient),
			new(-hx - Shoulder, hy - Flank), new(-hx, hy - Flank),
			// Західна куртина — до флангу північно-західного бастіону.
			new(-hx, -hy + Flank), new(-hx - Shoulder, -hy + Flank),
		});
		return points;
	}

	/// <summary>Середини прямих куртин, де може стати брама (над рікою — ні: там круча й «кліщі»).</summary>
	private static IEnumerable<(Vector2I Tile, Vector2I Out)> CanonicalGates(int hx, int hy, bool river)
	{
		yield return (new Vector2I(0, -hy), Vector2I.Up);
		yield return (new Vector2I(0, hy), Vector2I.Down);
		yield return (new Vector2I(-hx, 0), Vector2I.Left);
		if (!river)
			yield return (new Vector2I(hx, 0), Vector2I.Right);
	}

	/// <summary>Поворот на кратне 90° так, щоб схід (+X) дивився в бік to — точний для клітинок і половинок.</summary>
	private static Vector2 Turn(Vector2 p, Vector2I to) => new(p.X * to.X - p.Y * to.Y, p.X * to.Y + p.Y * to.X);

	private static Vector2I Turn(Vector2I p, Vector2I to) => new(p.X * to.X - p.Y * to.Y, p.X * to.Y + p.Y * to.X);

	/// <summary>
	/// Клітинка точки; точка рівно на межі клітинок відходить до середини фортеці (однаково для всіх відрізків).
	/// </summary>
	private static Vector2I TileOf(Vector2 p) => new(
		Mathf.FloorToInt(p.X + 0.5f - Mathf.Sign(p.X) * 0.001f),
		Mathf.FloorToInt(p.Y + 0.5f - Mathf.Sign(p.Y) * 0.001f));

	/// <summary>
	/// Клітинки валу вздовж обрису й шматок обрису в кожній. Де ламана переходить у сусідню клітинку по діагоналі,
	/// стає ще одна — та, що ближче до середини фортеці (з колом на розі): вал суцільний по чотирьох сусідах.
	/// </summary>
	private void Trace()
	{
		const float Step = 0.02f;
		static int Steps(Vector2 a, Vector2 b) => Mathf.Max(1, Mathf.CeilToInt(a.DistanceTo(b) / Step));
		// Клітинка, де скінчився попередній відрізок (для першого — останній відрізок ламаної).
		var last = TileOf(Outline[^1].Lerp(Outline[0], 1f - 0.5f / Steps(Outline[^1], Outline[0])));
		for (int i = 0; i < Outline.Count; i++)
		{
			var a = Outline[i];
			var b = Outline[(i + 1) % Outline.Count];
			int steps = Steps(a, b);
			var runStart = a;
			var runTile = TileOf(a.Lerp(b, 0.5f / steps));
			Connect(last, runTile, a);
			for (int s = 1; s < steps; s++)
			{
				var from = a.Lerp(b, (float)s / steps);
				var tile = TileOf(a.Lerp(b, (s + 0.5f) / steps));
				if (tile == runTile)
					continue;
				AddPiece(runTile, runStart, from);
				Connect(runTile, tile, from);
				runTile = tile;
				runStart = from;
			}
			AddPiece(runTile, runStart, b);
			last = runTile;
		}
	}

	/// <summary>Сусідні клітинки валу по діагоналі — між ними ще одна, ближча до середини фортеці, з колом на розі.</summary>
	private void Connect(Vector2I from, Vector2I to, Vector2 at)
	{
		if (from.X == to.X || from.Y == to.Y)
			return;
		var side = new Vector2I(from.X, to.Y);
		var other = new Vector2I(to.X, from.Y);
		AddPiece(side.LengthSquared() <= other.LengthSquared() ? side : other, at, at);
	}

	private void AddPiece(Vector2I tile, Vector2 from, Vector2 to)
	{
		Walls.Add(tile);
		if (!_pieces.TryGetValue(tile, out var pieces))
			_pieces[tile] = pieces = new List<Vector2>();
		pieces.Add(from);
		pieces.Add(to);
	}

	/// <summary>Нутро — клітинки, чия середина всередині обрису; смуга — сусіди валу знадвору (і по діагоналі).</summary>
	private void Fill()
	{
		var polygon = Outline.ToArray();
		int reach = Walls.Max(t => Mathf.Max(Mathf.Abs(t.X), Mathf.Abs(t.Y))) + 1;
		for (int x = -reach; x <= reach; x++)
			for (int y = -reach; y <= reach; y++)
			{
				var tile = new Vector2I(x, y);
				if (!Walls.Contains(tile) && Geometry2D.IsPointInPolygon(tile, polygon))
					Inside.Add(tile);
			}
		foreach (var wall in Walls)
			for (int dx = -1; dx <= 1; dx++)
				for (int dy = -1; dy <= 1; dy++)
				{
					var tile = wall + new Vector2I(dx, dy);
					if (!Walls.Contains(tile) && !Inside.Contains(tile))
						Ring.Add(tile);
				}
	}

	/// <summary>
	/// Місця під будівлі: у нутрі, через клітинку від валу (довкола лишається прохід) і від проходу за кожною можливою
	/// брамою; між собою — не ближче, ніж через клітинку. Від середини назовні.
	/// </summary>
	private void PickSlots()
	{
		var entries = _gates.Select(g => g.Tile - g.Out).ToList();
		static bool Near(Vector2I a, Vector2I b) => Mathf.Abs(a.X - b.X) <= 1 && Mathf.Abs(a.Y - b.Y) <= 1;
		var candidates = Inside
			.Where(t => !Walls.Any(w => Near(w, t)) && !entries.Any(e => Near(e, t)))
			.OrderBy(t => t.LengthSquared()).ThenBy(t => t.Y).ThenBy(t => t.X);
		foreach (var tile in candidates)
		{
			if (Slots.TrueForAll(s => (s - tile).LengthSquared() >= 4))
				Slots.Add(tile);
		}
	}
}
