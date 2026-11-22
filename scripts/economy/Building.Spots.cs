using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.Economy;

/// <summary>Місце біля будівлі у світі: де стати, куди дивитись (поворот навколо Y, перед людини — +Z) і що грати.</summary>
public readonly record struct BuildingSpot(Vector3 Position, float Yaw, string Clip);

/// <summary>
/// Місця з моделі будівлі (вузли Marker3D з spots у models.json): двері й робочі місця у світі, як до них підійти
/// й куди зайти. Спільне для гри (<see cref="Building"/>) і вітрини моделей.
/// </summary>
public static class BuildingSpots
{
	// Скільки метрів між людьми, яким випало одне місце (працівників більше, ніж місць, або черга біля дверей).
	private const float SpotSpacing = 0.35f;
	// Від моделі до точки обходу, м: обходять трохи збоку, не чіпляючи стін.
	public const float Margin = 0.2f;
	// На скільки метрів за двері заходить житель, перш ніж зникнути всередині.
	private const float InsideDepth = 0.45f;

	/// <summary>Двері й робочі місця в моделі (робочі — за номером).</summary>
	public static (Marker3D? Door, List<Marker3D> Work) Find(Node3D model)
	{
		Marker3D? door = null;
		var work = new List<Marker3D>();
		foreach (var marker in model.FindChildren("*", nameof(Marker3D), recursive: true, owned: false).OfType<Marker3D>())
		{
			string name = marker.Name.ToString();
			if (name == ModelLibrary.DoorMarker)
				door = marker;
			else if (name.StartsWith(ModelLibrary.WorkMarker, System.StringComparison.Ordinal))
				work.Add(marker);
		}
		work.Sort((a, b) => string.CompareOrdinal(a.Name.ToString().PadLeft(8), b.Name.ToString().PadLeft(8)));
		return (door, work);
	}

	/// <summary>
	/// Місце в світі за маркером; маркера немає — fallback. Місце й поворот округлено (до 1/256 м і 1/1024 рад):
	/// GlobalTransform маркера Godot рахує з поворотів моделі системним sin/cos, а той на різних телефонах дає різні
	/// останні знаки — без округлення жителі мережевої гри йшли б у трохи різні точки, і копії розійшлися б.
	/// </summary>
	public static BuildingSpot Spot(Marker3D? marker, Vector3 fallback, string? clip = null)
	{
		clip ??= marker is not null && marker.HasMeta("clip") ? (string)marker.GetMeta("clip") : "idle";
		if (marker is null || !marker.IsInsideTree())
			return new BuildingSpot(fallback, 0, clip);
		var transform = marker.GlobalTransform;
		var forward = transform.Basis.Z;
		var origin = transform.Origin;
		return new BuildingSpot(
			new Vector3(Snap(origin.X, 256f), Snap(origin.Y, 256f), Snap(origin.Z, 256f)),
			Snap(DetMath.Atan2(forward.X, forward.Z), 1024f),
			clip);
	}

	private static float Snap(float value, float steps) => Mathf.Round(value * steps) / steps;

	/// <summary>Зсув убік (праворуч-ліворуч від погляду) для n-го, кому випало те саме місце: 0, +1, −1, +2…</summary>
	public static BuildingSpot Shifted(BuildingSpot spot, int nth)
	{
		if (nth == 0)
			return spot;
		int step = (nth + 1) / 2 * (nth % 2 == 1 ? 1 : -1);
		var right = new Vector3(DetMath.Cos(spot.Yaw), 0, -DetMath.Sin(spot.Yaw));
		return spot with { Position = spot.Position + right * step * SpotSpacing };
	}

	/// <summary>Відстань від центру, на якій уже точно поза моделлю (половина діагоналі й трохи).</summary>
	public static float Outside(Vector3 size) => new Vector2(size.X, size.Z).Length() / 2f + Margin;

	/// <summary>Куди від місця назовні (від центру будівлі до місця; місце в центрі — за спину).</summary>
	public static Vector3 Outward(Vector3 centre, BuildingSpot spot)
	{
		var outward = spot.Position - centre;
		outward.Y = 0;
		if (outward.LengthSquared() < 0.0001f)
			outward = -new Vector3(DetMath.Sin(spot.Yaw), 0, DetMath.Cos(spot.Yaw));
		return outward.Normalized();
	}

	/// <summary>Точка за дверима всередині будівлі: туди житель заходить і там зникає.</summary>
	public static Vector3 Inside(Vector3 centre, BuildingSpot door) =>
		door.Position - Outward(centre, door) * InsideDepth;

	/// <summary>
	/// Обхід будівлі по колу радіуса radius від напрямку from до напрямку to (кроками до 45°), без кінцевих точок:
	/// так людина йде довкола, а не крізь стіни (у вітрині, де немає сусідніх клітинок).
	/// </summary>
	public static List<Vector3> Around(Vector3 centre, float radius, Vector3 from, Vector3 to)
	{
		var points = new List<Vector3>();
		float a = DetMath.Atan2(from.X - centre.X, from.Z - centre.Z);
		float b = DetMath.Atan2(to.X - centre.X, to.Z - centre.Z);
		float turn = Mathf.Wrap(b - a, -Mathf.Pi, Mathf.Pi);
		int steps = Mathf.CeilToInt(Mathf.Abs(turn) / (Mathf.Pi / 4f));
		for (int i = 1; i < steps; i++)
		{
			float angle = a + turn * i / steps;
			points.Add(centre + new Vector3(DetMath.Sin(angle), 0, DetMath.Cos(angle)) * radius);
		}
		return points;
	}
}

/// <summary>
/// Де біля будівлі стоять жителі: двері (склад, дім, майданчик) і робочі місця
/// (пекар біля печі, рибалка на помості…). Місця — вузли Marker3D у моделі з spots у models.json,
/// тож ідуть за масштабом і поворотом моделі. Підходять до місця ззовні: з сусідньої клітинки з того ж боку.
/// У деякі будівлі (enter у models.json: склади, хати, корчма, школа) заходять крізь двері.
/// </summary>
public partial class Building
{
	private readonly List<Marker3D> _workMarkers = new();
	private Marker3D? _doorMarker;

	/// <summary>
	/// Будівлю знесено чи зруйновано: клітинка знову вільна, а земля вертається до природної. Одразу, у тому самому
	/// такті, а не в _ExitTree (кінець кадру): скільки тактів у кадрі, залежить від пристрою, тож у мережевій грі
	/// ті самі такти на швидкому телефоні бачили б клітинку вже вільною, а на повільному — ще зайнятою (будівельники,
	/// ШІ, місце під будівлю), і копії розійшлися б.
	/// </summary>
	internal void ReleaseGround()
	{
		if (GetParent() is not Colony colony)
			return;
		if (!IsWall)
			colony.Map.SetOccupied(Tile, false);
		colony.Map.SetTerrace(Tile, false);
	}

	/// <summary>Чи заходять усередину (склад, хата, корчма…): enter у models.json.</summary>
	public bool IsEnterable => _model is not null && _model.HasMeta(ModelLibrary.EnterMeta);

	/// <summary>Після перебудови моделі: знайти в ній двері й робочі місця (у моделі з коду — лише двері посередині переду).</summary>
	private void FindSpots()
	{
		_workMarkers.Clear();
		_doorMarker = null;
		if (_model is null)
			return;
		var (door, work) = BuildingSpots.Find(_model);
		_workMarkers.AddRange(work);
		_doorMarker = door ?? ModelLibrary.AddDefaultDoor(_model, ModelSize);
	}

	/// <summary>
	/// Розмір моделі (з файлу — справжній, з коду — приблизно клітинка). Округлено до 1/256 м, як і місця
	/// (<see cref="BuildingSpots.Spot"/>): рамку моделі рахують через поворот, тобто системним sin/cos.
	/// </summary>
	private Vector3 ModelSize => _fromFile && _model is not null && _model.HasMeta("size")
		? ((Vector3)_model.GetMeta("size") * 256f).Round() / 256f
		: new Vector3(_tileSize * 0.85f, LevelDef.Height, _tileSize * 0.85f);

	/// <summary>Двері. who — щоб кілька людей не стояли в одній точці (зсув уздовж дверей); хто заходить — точно в двері.</summary>
	public BuildingSpot Door(Node3D? who = null) =>
		BuildingSpots.Shifted(BuildingSpots.Spot(_doorMarker, GlobalPosition, "idle"), who is null || IsEnterable ? 0 : Spread(who, 3));

	/// <summary>Точка всередині за дверима (там житель зникає).</summary>
	public Vector3 Inside(BuildingSpot door) => BuildingSpots.Inside(GlobalPosition, door);

	/// <summary>Скільки робочих місць задано в models.json.</summary>
	public int WorkSpotCount => _workMarkers.Count;

	/// <summary>
	/// Робоче місце працівника: n-й з призначених — на n-те місце; місць менше — по колу, трохи збоку.
	/// Місць не задано — біля дверей.
	/// </summary>
	public BuildingSpot WorkSpot(Townie worker) => WorkSpot(Mathf.Max(0, Assigned.IndexOf(worker)));

	/// <summary>Місце для того, хто прийшов ненадовго (по воду до криниці): за ним самим, щоб різні люди стали поруч.</summary>
	public BuildingSpot VisitSpot(Node3D visitor) =>
		WorkSpot(Spread(visitor, Mathf.Max(1, WorkSpotCount) * 2));

	public BuildingSpot WorkSpot(int index)
	{
		if (_workMarkers.Count == 0)
			return BuildingSpots.Shifted(Door(), index);
		var marker = _workMarkers[index % _workMarkers.Count];
		return BuildingSpots.Shifted(BuildingSpots.Spot(marker, GlobalPosition), index / _workMarkers.Count);
	}

	/// <summary>
	/// Будівельник — навколо майданчика: перший спереду, далі з боків і ззаду; обличчям до будови, з молотком.
	/// </summary>
	public BuildingSpot BuildSpot(Townie builder)
	{
		int index = Mathf.Max(0, Assigned.IndexOf(builder));
		var size = ModelSize;
		var forward = GlobalPosition - Door().Position;
		forward.Y = 0;
		float baseYaw = forward.LengthSquared() > 0.0001f ? DetMath.Atan2(forward.X, forward.Z) : Mathf.Pi;
		// Перед, лівий бік, правий, зад; п'ятий і далі — знову, але трохи збоку.
		float[] turns = { 0f, Mathf.Pi / 2f, -Mathf.Pi / 2f, Mathf.Pi };
		float yaw = baseYaw + turns[index % turns.Length];
		var look = new Vector3(DetMath.Sin(yaw), 0, DetMath.Cos(yaw));
		float reach = Mathf.Max(size.X, size.Z) / 2f + BuildingSpots.Margin;
		return BuildingSpots.Shifted(new BuildingSpot(GlobalPosition - look * reach, yaw, "chop"), index / turns.Length);
	}

	/// <summary>
	/// Як підійти до місця ззовні: сусідня клітинка з того боку, де місце (з прохідних — найближча за кутом,
	/// вільна від інших будівель — краща), і, якщо вона збоку, ще точка за рогом моделі. Шлях іде до першої точки, далі — по прямій.
	/// </summary>
	public List<Vector3> Approach(BuildingSpot spot)
	{
		var map = (GetParent() as Colony)?.Map;
		var direction = BuildingSpots.Outward(GlobalPosition, spot);
		float outside = BuildingSpots.Outside(ModelSize);
		var points = new List<Vector3>();
		Vector2I? best = null;
		float bestScore = float.MinValue;
		for (int dx = -1; dx <= 1 && map is not null; dx++)
		{
			for (int dy = -1; dy <= 1; dy++)
			{
				var offset = new Vector2I(dx, dy);
				var tile = Tile + offset;
				if (offset == Vector2I.Zero || !map.IsWalkable(tile))
					continue;
				float score = new Vector3(dx, 0, dy).Normalized().Dot(direction) - (map.IsOccupied(tile) ? 0.6f : 0f);
				if (score > bestScore)
				{
					bestScore = score;
					best = tile;
				}
			}
		}
		if (map is null || best is not { } entry)
		{
			points.Add(GlobalPosition + direction * outside);
			return points;
		}

		var entryPoint = map.TileCenter(entry);
		points.Add(entryPoint);
		var fromEntry = (entryPoint - GlobalPosition).Normalized();
		// Зайшли збоку — обійти ріг: точка між напрямком входу й місця, за межею моделі.
		if (fromEntry.Dot(direction) < 0.85f)
		{
			var between = fromEntry + direction;
			if (between.LengthSquared() < 0.01f)
				between = new Vector3(-direction.Z, 0, direction.X);
			points.Add(GlobalPosition + between.Normalized() * outside);
		}
		return points;
	}

	private static int Spread(Node3D who, int count) => (int)(SimIds.Of(who) % Mathf.Max(1, count));
}
