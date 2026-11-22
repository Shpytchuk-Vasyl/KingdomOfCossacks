using Godot;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Де поставити будівлю — однаково для Ратуші й решти: привид будівлі (напівпрозора модель на зеленій
/// чи червоній плиті) з'являється біля потрібного місця, його тягнуть пальцем або переносять тапом,
/// а ставить будівлю лише ✓ у смужці-підказці (<see cref="Colony.TryPlace"/>). Випадковий дотик нічого не будує.
/// </summary>
public partial class ColonyControls
{
	/// <summary>Наскільки далеко від привида ще можна його вхопити — частка висоти екрана.</summary>
	private const float GhostGrabScreenFraction = 0.12f;
	/// <summary>Де шукати придатну клітинку для привида довкола бажаної.</summary>
	private const int SuggestRadius = 12;
	/// <summary>
	/// Частина екрана, де привида видно й до нього легко дотягнутися: без країв, верхніх кутів (день, настрій) і низу
	/// (смужка-підказка, порадниця, кнопки) — частки ширини й висоти.
	/// </summary>
	private static readonly Rect2 GhostViewArea = new(0.1f, 0.15f, 0.8f, 0.6f);
	private const float GhostTransparency = 0.35f;
	private static readonly Color GhostGood = new(0.3f, 1f, 0.3f, 0.45f);
	private static readonly Color GhostBad = new(1f, 0.25f, 0.2f, 0.45f);

	/// <summary>Яку будівлю ставимо; null — нічого.</summary>
	public BuildingDef? Placing { get; private set; }
	/// <summary>Клітинка, де стоїть привид; null — нічого не ставимо.</summary>
	public Vector2I? PlacingTile { get; private set; }

	private Node3D? _ghost;
	private BuildingDef? _ghostDef;
	private StandardMaterial3D? _ghostPlate;
	private bool _draggingGhost;
	/// <summary>Куди йшла стіна: наступний привид частоколу стає далі в тому ж напрямку.</summary>
	private Vector2I _wallStep = Vector2I.Right;

	/// <summary>Почати ставити будівлю: привид — на найближчій придатній клітинці біля near (або посеред екрана).</summary>
	public void StartPlacing(BuildingDef def, Vector2I? near = null)
	{
		Select(null);
		Placing = def;
		_draggingGhost = false;
		var map = _colony.Map;
		var from = near ?? (TryGetTile(GetViewport().GetVisibleRect().Size / 2, out var center) ? center : new Vector2I(map.Width / 2, map.Height / 2));
		PlacingTile = SuggestSite(def, from);
	}

	public void CancelPlacing()
	{
		// Без Ратуші гра не починається, тож її розміщення скасувати не можна.
		if (Placing?.Id == BuildingIds.GuildHall)
			return;
		Placing = null;
		PlacingTile = null;
		_draggingGhost = false;
	}

	/// <summary>✓: поставити будівлю там, де привид. Стіни й брами ставляться підряд — привид іде далі.</summary>
	public bool ConfirmPlacing()
	{
		if (Placing is not { } def || PlacingTile is not { } tile || !_colony.TryPlace(def, tile))
			return false;
		if (Placing is null)
		{
			PlacingTile = null;
			return true;
		}
		PlacingTile = NextWallTile(def, tile);
		return true;
	}

	/// <summary>
	/// Місто поставило будівлю чи віддало наказ поставити (<see cref="Colony.TryPlace"/>) — хоч з ✓, хоч бот чи наказ
	/// мережі. Звичайна будівля знімає режим будівництва; частокіл і браму зручно ставити підряд, тож для них привид
	/// лишається.
	/// </summary>
	internal void OnPlaced(BuildingDef def)
	{
		if (!def.Levels[0].Blocking && !def.Levels[0].Gate)
			Placing = null;
	}

	/// <summary>
	/// Чи можна поставити будівлю там, де зараз привид, а якщо ні — чому. Ціну не перевіряємо:
	/// як у референсі, ставити можна й без матеріалів на складі — будівельники донесуть їх потім.
	/// </summary>
	public bool CanPlaceHere(out string reason)
	{
		reason = "";
		return Placing is { } def && PlacingTile is { } tile && _colony.Validate(def, tile, out reason);
	}

	private void MoveGhost(Vector2I tile)
	{
		if (_colony.Map.InBounds(tile))
			PlacingTile = tile;
	}

	private void DragGhost(Vector2 screenPosition)
	{
		if (TryGetTile(screenPosition, out var tile))
			MoveGhost(tile);
	}

	/// <summary>Палець на привиді чи поруч — на телефоні клітинка дрібна, тож хапаємо з запасом.</summary>
	private bool IsOnGhost(Vector2 screenPosition)
	{
		if (PlacingTile is not { } tile)
			return false;
		if (TryGetTile(screenPosition, out var under) && under == tile)
			return true;
		var ghost = _colony.Map.TileCenter(tile) + Vector3.Up * 0.5f;
		var camera = _colony.Camera;
		if (camera.IsPositionBehind(ghost))
			return false;
		float reach = GetViewport().GetVisibleRect().Size.Y * GhostGrabScreenFraction;
		return camera.UnprojectPosition(ghost).DistanceTo(screenPosition) <= reach;
	}

	/// <summary>
	/// Сама клітинка (куди торкнувся гравець), якщо підходить за місцевістю, інакше найближча придатна поруч — спершу
	/// серед видимих на екрані поза панелями, щоб привид (скажімо, рибальня) не ховався в куті під панеллю. Видимої
	/// немає (берег далеко) — камера летить до привида, щоб гравець його побачив.
	/// </summary>
	private Vector2I SuggestSite(BuildingDef def, Vector2I near)
	{
		if (_colony.CheckSite(def, near, out _))
			return near;
		var camera = _colony.Camera;
		var map = _colony.Map;
		// Поки камера ще летить (початок гри), що буде на екрані, невідомо, — тоді просто найближча.
		bool knowView = camera.IsSettled;
		Vector2I? best = null, seen = null;
		int bestDistance = int.MaxValue, seenDistance = int.MaxValue;
		for (int dx = -SuggestRadius; dx <= SuggestRadius; dx++)
		{
			for (int dy = -SuggestRadius; dy <= SuggestRadius; dy++)
			{
				var tile = near + new Vector2I(dx, dy);
				int distance = dx * dx + dy * dy;
				// Не ближча ні за найкращу, ні (коли екран відомий) за найкращу видиму — далі не дивимось.
				bool farther = distance >= bestDistance && (!knowView || distance >= seenDistance);
				if (farther || !_colony.CheckSite(def, tile, out _))
					continue;
				if (distance < bestDistance)
				{
					best = tile;
					bestDistance = distance;
				}
				if (knowView && distance < seenDistance && IsInGhostView(tile))
				{
					seen = tile;
					seenDistance = distance;
				}
			}
		}
		if (seen is { } visible)
			return visible;
		if (best is not { } site)
			return new Vector2I(Mathf.Clamp(near.X, 0, map.Width - 1), Mathf.Clamp(near.Y, 0, map.Height - 1));
		if (knowView)
			camera.Target = map.TileCenter(site);
		return site;
	}

	/// <summary>Клітинка на екрані у <see cref="GhostViewArea"/> — привида там видно, і панелі його не закривають.</summary>
	private bool IsInGhostView(Vector2I tile)
	{
		var point = _colony.Map.TileCenter(tile) + Vector3.Up * 0.5f;
		var camera = _colony.Camera;
		if (camera.IsPositionBehind(point))
			return false;
		var size = GetViewport().GetVisibleRect().Size;
		var area = new Rect2(GhostViewArea.Position * size, GhostViewArea.Size * size);
		return area.HasPoint(camera.UnprojectPosition(point));
	}

	/// <summary>Наступна клітинка стіни: далі в тому ж напрямку, інакше будь-яка вільна сусідня.</summary>
	private Vector2I NextWallTile(BuildingDef def, Vector2I placed)
	{
		Vector2I[] directions = { _wallStep, Vector2I.Right, Vector2I.Down, Vector2I.Left, Vector2I.Up };
		foreach (var step in directions)
		{
			if (_colony.CheckSite(def, placed + step, out _))
			{
				_wallStep = step;
				return placed + step;
			}
		}
		return placed;
	}

	/// <summary>Привид іде за клітинкою; плита зелена — можна ставити, червона — ні (причина в смужці-підказці).</summary>
	private void UpdateGhost()
	{
		if (Placing is not { } def || PlacingTile is not { } tile)
		{
			if (_ghost is not null)
				_ghost.Visible = false;
			return;
		}

		if (_ghost is null || _ghostDef != def)
			BuildGhost(def);
		_ghost!.Visible = true;
		_ghost.Position = _colony.Map.TileGround(tile);
		_ghostPlate!.AlbedoColor = _colony.Validate(def, tile, out _) ? GhostGood : GhostBad;
	}

	private void BuildGhost(BuildingDef def)
	{
		_ghost?.QueueFree();
		_ghostDef = def;
		_ghost = new Node3D { Name = "PlacingGhost" };
		AddChild(_ghost);

		var model = ModelLibrary.Building(def.Id, 1, out _)
			?? BuildingModels.Build(def.Id, new Color(def.ColorHex));
		_ghost.AddChild(model);
		foreach (var node in model.FindChildren("*", nameof(GeometryInstance3D), true, false))
		{
			var geometry = (GeometryInstance3D)node;
			geometry.Transparency = GhostTransparency;
			geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		}

		float tileSize = _colony.Map.TileSize;
		_ghostPlate = new StandardMaterial3D
		{
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = GhostGood,
		};
		_ghost.AddChild(new MeshInstance3D
		{
			Mesh = new BoxMesh { Size = new Vector3(tileSize * 0.95f, 0.06f, tileSize * 0.95f) },
			MaterialOverride = _ghostPlate,
			Position = Vector3.Up * 0.04f,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		});
	}
}
