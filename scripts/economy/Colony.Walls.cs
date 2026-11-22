using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>Стіни: що блокує шлях (частокіл, брама — своїм), чи замкнене місто, як змикаються сусідні секції.</summary>
public partial class Colony
{
	/// <summary>Частокіл і вежа перекривають прохід усім, брама — лише чужим.</summary>
	internal void UpdateBlocking(Building building)
	{
		var level = building.LevelDef;
		bool standing = building.IsStanding;
		bool blockAll = standing && level.Blocking;
		bool gate = standing && level.Gate;
		Map.SetBlocked(building.Tile, wall: blockAll, gateOwner: gate ? building.Faction : null);
		if (blockAll || gate)
		{
			Battlefield?.PathsChanged();
			CheckEnclosure();
		}
	}

	/// <summary>
	/// Частокіл замкнувся: хтось із жителів чи якась своя будівля опинилися по той бік стіни від Ратуші.
	/// Рахується лише тоді, коли стіна чи брама стає, падає або її зносять, — не щотику. Порадниця радить браму.
	/// </summary>
	public bool WallEnclosed { get; private set; }

	private void CheckEnclosure()
	{
		WallEnclosed = false;
		if (GuildHall is null || !IsInstanceValid(GuildHall))
			return;

		// Куди дійти від Ратуші суходолом повз стіни (свою браму відчиняють, будівлі обходять, але пройти крізь них можна).
		var reachable = new HashSet<Vector2I>();
		var queue = new Queue<Vector2I>();
		var start = GuildHall.Tile;
		reachable.Add(start);
		queue.Enqueue(start);
		Vector2I[] steps = { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };
		while (queue.Count > 0)
		{
			var tile = queue.Dequeue();
			foreach (var step in steps)
			{
				var next = tile + step;
				if (Map.IsPassable(next, Team) && reachable.Add(next))
					queue.Enqueue(next);
			}
		}

		bool CutOff(Vector3 position)
		{
			var tile = Map.WorldToTile(position);
			// Хто стоїть на самій стіні (щойно збудованій під ногами), вийде з неї по прямій — не рахуємо.
			return Map.IsPassable(tile, Team) && !reachable.Contains(tile);
		}
		WallEnclosed = Own.Any(b => !b.IsWall && !reachable.Contains(b.Tile))
			|| _townies.Any(t => CutOff(t.GlobalPosition))
			|| _townettes.Any(t => CutOff(t.GlobalPosition));
	}

	/// <summary>Частокіл і брама на клітинці й довкола змикаються з сусідами-стінами (частокіл, брама, вежа).</summary>
	private void RefreshWalls(Vector2I tile)
	{
		foreach (var t in new[] { tile, tile + Vector2I.Up, tile + Vector2I.Right, tile + Vector2I.Down, tile + Vector2I.Left })
		{
			if (World.ByTile.TryGetValue(t, out var building) && building.IsWall)
				building.SetLinks(Visual.BuildingModels.LinksAt(t, IsWallAt));
		}
	}

	private bool IsWallAt(Vector2I tile) => World.ByTile.TryGetValue(tile, out var building) && building.IsWall;
}
