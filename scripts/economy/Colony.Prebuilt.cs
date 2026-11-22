using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Готові будівлі: Ратуша одразу на старті, стартові будівлі місії й багатого старту, коронний табір із частоколом чи
/// фортеця, миттєве ставлення будівлі (<see cref="PlaceInstant"/>).
/// </summary>
public partial class Colony
{
	/// <summary>
	/// Тестові карти й готовий табір бойових місій кампанії: Ратуша в центрі (чи на старті карти), навколо — готові
	/// будівлі в порядку зі списку. Хати краще ставити першими: їхні мешканці одразу стають працівниками наступних будівель.
	/// </summary>
	internal void PlacePrebuilt(MissionDef mission)
	{
		// Карта задала старт (Кодак — свій берег) — готове місто там, а не посеред Дніпра.
		var center = mission.Map.Start is not null ? Map.StartTile(0) : new Vector2I(Map.Width / 2, Map.Height / 2);
		var hallDef = Balance.Get(BuildingIds.GuildHall);
		int hallLevel = mission.Prebuilt.FirstOrDefault(p => p.Building == BuildingIds.GuildHall)?.Level ?? 1;
		var hallTile = FindSpot(hallDef, center) ?? center;
		Camera.Target = Map.TileCenter(hallTile);
		OnGuildHallPlaced(PlaceInstant(hallDef, hallTile, hallLevel, Team));

		foreach (var prebuilt in mission.Prebuilt.Where(p => p.Building != BuildingIds.GuildHall))
		{
			var def = Balance.Get(prebuilt.Building);
			for (int i = 0; i < prebuilt.Count; i++)
			{
				if (FindSpot(def, center) is { } tile)
					PlaceInstant(def, tile, prebuilt.Level, Team);
				else
					GD.PushWarning($"Готові будівлі: не знайшлося місця для «{def.Name}»");
			}
		}
	}

	/// <summary>
	/// Ратуша одразу стоїть готова — на найближчому до near придатному місці: мережева гра й багатий старт (Ратуші
	/// всіх — самі, на своїх стартах), міста суперників.
	/// </summary>
	internal void PlaceHallAt(Vector2I near)
	{
		var hallDef = Balance.Get(BuildingIds.GuildHall);
		OnGuildHallPlaced(PlaceInstant(hallDef, FindSpot(hallDef, near) ?? near, 1, Team));
	}

	/// <summary>
	/// «Багатий старт» (<see cref="GameRules.RichStart"/>, для перевірок): наука, Ратуша найвищого рівня, жителі, будівлі
	/// з free_play.json → rich_start довкола Ратуші (найвищого рівня, що дозволяє наука; лише на її суходолі — на
	/// розділеній карті свій берег), загін і запаси. Кожне місто однаково й тим самим порядком — і на кожному пристрої
	/// мережевої гри.
	/// </summary>
	private void ApplyRichStart(Building hall)
	{
		var rich = FreePlayDef.Loaded.RichStart;
		ResearchCap = Balance.MaxResearchLevel;
		ResearchLevel = Mathf.Min(rich.ResearchLevel, Balance.MaxResearchLevel);
		ResearchPoints = 0;
		while (hall.NextLevel is { } next && next.Research <= ResearchLevel)
		{
			hall.StartUpgrade();
			hall.Complete();
		}
		for (int i = 0; i < rich.Townies; i++)
			SpawnTownie(hall.GlobalPosition, null);

		foreach (var building in rich.Buildings)
		{
			var def = Balance.Get(building.Building);
			int level = def.Levels.FindLastIndex(l => l.Research <= ResearchLevel) + 1;
			for (int i = 0; i < building.Count; i++)
			{
				if (FindSpot(def, hall.Tile, land: hall.Tile) is { } tile)
					PlaceInstant(def, tile, level, Team);
				else
					GD.PushWarning($"Багатий старт: не знайшлося місця для «{def.Name}» ({Team})");
			}
		}

		// Ключі словників — за абеткою: порядок появи воїнів (їхні SimIds) має бути однаковим на кожному пристрої.
		foreach (var (unitId, count) in rich.Army.OrderBy(kv => kv.Key, System.StringComparer.Ordinal))
		{
			var home = Own.FirstOrDefault(b => b.LevelDef.Productions.Any(p => p.Unit == unitId)) ?? hall;
			// Чайці потрібна вода біля верфі: верфі немає (берега не знайшлось) — і чайки немає.
			if (Balance.Military.Units[unitId].Domain == UnitDomain.Water && home == hall)
				continue;
			for (int i = 0; i < count; i++)
				Battlefield.SpawnUnit(Team, unitId, home);
		}
		foreach (var (name, amount) in rich.Resources.OrderBy(kv => kv.Key, System.StringComparer.Ordinal))
			Stock.Add(EconomyBalance.ParseResource(name), amount);
	}

	/// <summary>
	/// Найближча до точки придатна клітинка з проходом у клітинку до інших будівель; land — лише на суходолі цієї
	/// клітинки (не за річкою).
	/// </summary>
	private Vector2I? FindSpot(BuildingDef def, Vector2I near, Vector2I? land = null)
	{
		Vector2I? best = null;
		int bestDistance = int.MaxValue;
		for (int x = 0; x < Map.Width; x++)
		{
			for (int y = 0; y < Map.Height; y++)
			{
				var tile = new Vector2I(x, y);
				int distance = (tile - near).LengthSquared();
				if (distance >= bestDistance || !CheckSite(def, tile, out _)
					|| land is { } same && !Map.SameLand(tile, same)
					|| World.ByTile.Keys.Any(o => (o - tile).LengthSquared() < 4))
					continue;
				best = tile;
				bestDistance = distance;
			}
		}
		return best;
	}

	/// <summary>
	/// Королівський табір біля місця, яке задає карта (типово — у протилежному від озера й скель куті):
	/// застава з жовнірами і кілька будівель, які можна захопити.
	/// </summary>
	internal void PlaceRoyalCamp()
	{
		if (Royal is null)
			return;

		if (Map.Fort is { } fort && Royal.Palisade && Map.CampSlots.Count >= Royal.Camp.Count && Royal.Camp.Count > 0)
		{
			PlaceFort(fort);
			return;
		}

		// Місце розчищено при генерації карти: будівлі сіткою, частокіл — рівною рамкою по краю.
		if (Map.CampSlots.Count >= Royal.Camp.Count && Royal.Camp.Count > 0)
		{
			for (int i = 0; i < Royal.Camp.Count; i++)
				PlaceRoyal(Balance.Get(Royal.Camp[i]), Map.CampSlots[i]);
			if (Royal.Palisade)
				EncloseRoyalCamp(Map.CampBox);
			return;
		}

		var anchor = Map.CampAnchor;
		var tiles = new List<Vector2I>();
		for (int x = 0; x < Map.Width; x++)
			for (int y = 0; y < Map.Height; y++)
				tiles.Add(new Vector2I(x, y));
		var candidates = tiles
			.Where(t => Map.TerrainAt(t) == Terrain.Grass)
			.OrderBy(t => (t - anchor).LengthSquared())
			.ToList();

		// Табір ставимо лише там, куди можна дійти з центру карти суходолом (річка не відрізає).
		var mapCenter = Map.TileCenter(new Vector2I(Map.Width / 2, Map.Height / 2));
		bool Reachable(Vector2I t)
		{
			Map.FindPath(mapCenter, Map.TileCenter(t), Team.Royals, out bool complete);
			return complete;
		}

		var camp = new List<Vector2I>();
		foreach (string id in Royal.Camp)
		{
			// Між будівлями табору лишаємо по клітинці, щоб воїни могли пройти.
			var tile = candidates.FirstOrDefault(t => !World.ByTile.Keys.Any(o => (o - t).LengthSquared() < 4) && Reachable(t),
				new Vector2I(-1, -1));
			if (tile.X < 0)
			{
				GD.PushWarning($"Королівський табір: не знайшлося місця для «{id}»");
				continue;
			}

			PlaceRoyal(Balance.Get(id), tile);
			camp.Add(tile);
		}

		if (Royal.Palisade && camp.Count > 0)
			EncloseRoyalCamp(new Rect2I(
				new Vector2I(camp.Min(t => t.X) - 2, camp.Min(t => t.Y) - 2),
				new Vector2I(camp.Max(t => t.X) - camp.Min(t => t.X) + 5, camp.Max(t => t.Y) - camp.Min(t => t.Y) + 5)));
	}

	/// <summary>
	/// Частокіл по периметру табору (з відступом у клітинку від будівель) і брама
	/// з боку, найближчого до центру карти, — звідти король і виходить у похід.
	/// </summary>
	private void EncloseRoyalCamp(Rect2I box)
	{
		int minX = box.Position.X, maxX = box.End.X - 1;
		int minY = box.Position.Y, maxY = box.End.Y - 1;
		var ring = new List<Vector2I>();
		for (int x = minX; x <= maxX; x++)
			for (int y = minY; y <= maxY; y++)
			{
				var tile = new Vector2I(x, y);
				bool border = x == minX || x == maxX || y == minY || y == maxY;
				if (border && Map.IsWalkable(tile) && !World.ByTile.ContainsKey(tile))
					ring.Add(tile);
			}
		if (ring.Count == 0)
			return;

		// Брама — не в куті: у кутової клітинки обидва сусіди теж частокіл, а по діагоналі
		// крізь перешкоди не ходять, тож з табору через неї не вийти.
		var center = new Vector2I(Map.Width / 2, Map.Height / 2);
		bool IsCorner(Vector2I t) => (t.X == minX || t.X == maxX) && (t.Y == minY || t.Y == maxY);
		var gateTile = ring.Where(t => !IsCorner(t)).DefaultIfEmpty(ring[0]).MinBy(t => (t - center).LengthSquared());
		foreach (var tile in ring)
			PlaceRoyal(Balance.Get(tile == gateTile ? BuildingIds.Gate : BuildingIds.Palisade), tile);
	}

	/// <summary>
	/// Бастіонна фортеця (<see cref="FortPlan"/>): вежі — на місцях, найближчих до ріки (б'ють по десанту під кручею),
	/// решта будівель — від середини; вал із частоколом точно по обрису, брама — на куртині з боку міста.
	/// </summary>
	private void PlaceFort(FortPlan fort)
	{
		var slots = Map.CampSlots.Take(Royal!.Camp.Count).ToList();
		int TowardRiver(Vector2I s) => (s.X - fort.Center.X) * fort.River.X + (s.Y - fort.Center.Y) * fort.River.Y;
		var free = slots.OrderByDescending(TowardRiver).ToList();
		foreach (var def in Royal.Camp.Select(Balance.Get).OrderByDescending(d => d.Levels[0].Tower is not null))
		{
			var tile = def.Levels[0].Tower is not null ? free[0] : free.MinBy(slots.IndexOf);
			free.Remove(tile);
			PlaceRoyal(def, tile);
		}
		foreach (var tile in fort.Walls.OrderBy(t => t.Y).ThenBy(t => t.X))
		{
			bool gate = tile == fort.Gate;
			PlaceInstant(Balance.Get(gate ? BuildingIds.Gate : BuildingIds.Palisade), tile, 1, Team.Royals,
				gate ? null : fort.TraceAt(tile, Map.TileSize));
		}
	}

	/// <summary>Будівля табору Корони: застави — на рівнях з місії по черзі, решта — 1-го рівня.</summary>
	private void PlaceRoyal(BuildingDef def, Vector2I tile)
	{
		int level = def.Id == BuildingIds.RoyalBarracks
			? Royal!.OutpostLevel(World.Buildings.Count(b => b.Def.Id == BuildingIds.RoyalBarracks))
			: 1;
		PlaceInstant(def, tile, level, Team.Royals);
	}

	/// <summary>
	/// Будівля, що одразу стоїть готова на потрібному рівні (табір короля, тестові карти).
	/// trace — частокіл на валу фортеці по обрису (<see cref="FortPlan.TraceAt"/>), а не до сусідніх клітинок.
	/// </summary>
	private Building PlaceInstant(BuildingDef def, Vector2I tile, int level, Team faction, Vector2[]? trace = null)
	{
		var building = NewBuilding(def, tile, faction, trace);
		RegisterBuilding(building, readyLevel: level);
		RefreshWalls(tile);
		// Один раз, уже на кінцевому рівні: житло, працівники, склад, прохідність.
		HandleCompleted(building);
		return building;
	}
}
