using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Прохідність і пошук шляхів: сітка на кожну сторону (стіни, брама), зайняті клітинки, вода для чайок.
/// </summary>
public partial class WorldMap
{
	/// <summary>Сітка шляхів на кожну сторону: стіни блокують усіх, брама — усіх, крім своєї сторони.</summary>
	private readonly Dictionary<Team, AStarGrid2D> _grids = Teams.All.ToDictionary(team => team, _ => new AStarGrid2D());
	/// <summary>Сітка для чайок: прохідна лише вода.</summary>
	private readonly AStarGrid2D _waterGrid = new();

	/// <summary>Чи може воїн цієї сторони стояти тут (не вода, не стіна, не чужа брама).</summary>
	public bool IsPassable(Vector2I tile, Team team) =>
		IsWalkable(tile) && !_grids[team].IsPointSolid(tile);

	/// <summary>Частокіл (wall) блокує всі сторони; брама (gateOwner) — усіх, крім своєї; нічого — клітинка вільна.</summary>
	public void SetBlocked(Vector2I tile, bool wall, Team? gateOwner)
	{
		if (!IsWalkable(tile))
			return;
		foreach (var (team, grid) in _grids)
			grid.SetPointSolid(tile, wall || gateOwner is { } owner && owner != team);
	}

	// Клітинка з будівлею для шукача шляху вчетверо «довша»: люди обходять будівлі вулицями, а не йдуть крізь стіни,
	// але, якщо обходу немає, пройдуть (будівлі не стіни — частокіл і брама блокують окремо).
	private const float OccupiedWeight = 4f;
	private readonly HashSet<Vector2I> _occupied = new();

	/// <summary>Чи стоїть у клітинці будівля (не стіна).</summary>
	public bool IsOccupied(Vector2I tile) => _occupied.Contains(tile);

	/// <summary>Будівля стала чи зникла: шляхи обходять клітинку, але пройти крізь неї можна.</summary>
	public void SetOccupied(Vector2I tile, bool occupied)
	{
		if (!InBounds(tile) || (occupied ? !_occupied.Add(tile) : !_occupied.Remove(tile)))
			return;
		foreach (var grid in _grids.Values)
			grid.SetPointWeightScale(tile, occupied ? OccupiedWeight : 1f);
		// Брили на схилі під будівлею ховаються (стискаються в точку), а після знесення вертаються.
		if (_boulders.TryGetValue(tile, out var boulders))
		{
			foreach (var (layer, index, at) in boulders)
				layer.SetInstanceTransform(index, occupied ? at with { Basis = at.Basis.Scaled(Vector3.One * 0.001f) } : at);
		}
	}

	/// <summary>Шлях для жителів міста сторони team (своя брама пропускає).</summary>
	public List<Vector3> FindPath(Vector3 from, Vector3 to, Team team) => FindPath(from, to, team, out _);

	/// <summary>
	/// Шлях по клітинках. Якщо до цілі не дійти (стіни, вода), complete = false
	/// і шлях веде до найближчої досяжної клітинки, а не крізь перешкоду.
	/// </summary>
	public List<Vector3> FindPath(Vector3 from, Vector3 to, Team team, out bool complete)
	{
		var result = new List<Vector3>();
		var fromTile = WorldToTile(from);
		var toTile = WorldToTile(to);
		var grid = _grids[team];
		complete = true;

		// Хто стоїть у непрохідній клітинці (щойно збудована стіна під ногами), виходить по прямій.
		if (!IsPassable(fromTile, team) || !InBounds(toTile) || fromTile == toTile)
		{
			result.Add(to);
			return result;
		}

		var tiles = grid.GetIdPath(fromTile, toTile, true);
		complete = tiles.Count > 0 && tiles[^1] == toTile;
		// Перша клітинка — та, де житель уже стоїть; остання замінюється точною ціллю.
		for (int i = 1; i < tiles.Count - 1; i++)
			result.Add(TileGround(tiles[i]));
		if (complete)
			result.Add(to);
		else if (tiles.Count > 1)
			result.Add(TileGround(tiles[^1]));
		return result;
	}

	/// <summary>Номер суходолу клітинки (<see cref="MarkLands"/>); вода й клітинка за картою — -1.</summary>
	private int[,] _lands = new int[0, 0];

	public int LandOf(Vector2I tile) => InBounds(tile) && tile.X < _lands.GetLength(0) && tile.Y < _lands.GetLength(1) ? _lands[tile.X, tile.Y] : -1;

	/// <summary>
	/// Чи дійти пішки від однієї клітинки до іншої, не перетинаючи води (стіни не рахуються: їх ламають). Розділена
	/// річкою карта вільної гри — на різних берегах лише чайкою.
	/// </summary>
	public bool SameLand(Vector2I a, Vector2I b) => LandOf(a) is >= 0 and var land && land == LandOf(b);

	public bool SameLand(Vector3 a, Vector3 b) => LandAt(a) is >= 0 and var land && land == LandAt(b);

	/// <summary>Суходіл під точкою; воїн, що стоїть на самому краю берега (точка вже над водою), — суходіл поруч.</summary>
	private int LandAt(Vector3 position)
	{
		var tile = WorldToTile(position);
		if (LandOf(tile) is >= 0 and var land)
			return land;
		for (int dx = -1; dx <= 1; dx++)
			for (int dy = -1; dy <= 1; dy++)
			{
				if (LandOf(tile + new Vector2I(dx, dy)) is >= 0 and var near)
					return near;
			}
		return -1;
	}

	public bool IsSwimmable(Vector2I tile) => InBounds(tile) && TerrainAt(tile) == Terrain.Water;

	public Vector2I? NearestWater(Vector2I around, int radius) => NearestTile(around, radius, IsSwimmable);

	/// <summary>Найближча до точки клітинка суходолу, де може стати воїн цієї сторони (для висадки десанту).</summary>
	public Vector3? NearestLand(Vector3 near, Team team, int radius) =>
		NearestTile(WorldToTile(near), radius, t => IsPassable(t, team)) is { } tile ? TileGround(tile) : null;

	/// <summary>
	/// Шлях водою для чайки. Ціль на суходолі замінюється найближчою водою в межах snapRadius;
	/// якщо такої немає або вона не з'єднана з водою, де чайка зараз, — complete = false.
	/// </summary>
	public List<Vector3> FindWaterPath(Vector3 from, Vector3 to, int snapRadius, out bool complete)
	{
		var result = new List<Vector3>();
		complete = false;
		var fromTile = WorldToTile(from);
		if (!IsSwimmable(fromTile) && NearestWater(fromTile, 3) is { } launch)
			fromTile = launch;
		var toTile = WorldToTile(to);
		bool exact = IsSwimmable(toTile);
		if (!exact && NearestWater(toTile, snapRadius) is { } shore)
			toTile = shore;
		if (!IsSwimmable(fromTile) || !IsSwimmable(toTile))
			return result;

		if (fromTile == toTile)
		{
			complete = true;
			result.Add(exact ? to : TileCenter(toTile));
			return result;
		}

		var tiles = _waterGrid.GetIdPath(fromTile, toTile, true);
		complete = tiles.Count > 0 && tiles[^1] == toTile;
		for (int i = 1; i < tiles.Count; i++)
			result.Add(TileCenter(tiles[i]));
		if (complete && exact)
			result[^1] = to;
		return result;
	}

	private static Vector2I? NearestTile(Vector2I around, int radius, System.Func<Vector2I, bool> accept)
	{
		Vector2I? best = null;
		int bestDistance = int.MaxValue;
		for (int x = around.X - radius; x <= around.X + radius; x++)
			for (int y = around.Y - radius; y <= around.Y + radius; y++)
			{
				var tile = new Vector2I(x, y);
				int distance = (tile - around).LengthSquared();
				if (distance < bestDistance && accept(tile))
				{
					best = tile;
					bestDistance = distance;
				}
			}
		return best;
	}

	private void BuildPathfinding()
	{
		foreach (var grid in _grids.Values)
		{
			grid.Region = new Rect2I(0, 0, Width, Height);
			grid.CellSize = Vector2.One;
			grid.DiagonalMode = AStarGrid2D.DiagonalModeEnum.OnlyIfNoObstacles;
			grid.Update();
			for (int x = 0; x < Width; x++)
				for (int y = 0; y < Height; y++)
				{
					if (_terrain[x, y] == Terrain.Water)
						grid.SetPointSolid(new Vector2I(x, y), true);
				}
			foreach (var tile in _occupied)
				grid.SetPointWeightScale(tile, OccupiedWeight);
		}

		_waterGrid.Region = new Rect2I(0, 0, Width, Height);
		_waterGrid.CellSize = Vector2.One;
		_waterGrid.DiagonalMode = AStarGrid2D.DiagonalModeEnum.OnlyIfNoObstacles;
		_waterGrid.Update();
		for (int x = 0; x < Width; x++)
			for (int y = 0; y < Height; y++)
			{
				if (_terrain[x, y] != Terrain.Water)
					_waterGrid.SetPointSolid(new Vector2I(x, y), true);
			}
	}
}
