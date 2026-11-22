using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Керування містом на цьому пристрої: тап по землі чи будівлі, вибрана будівля, привид будівлі, яку ставлять
/// (<c>ColonyControls.Placement.cs</c>), клітинка під пальцем і що в ній. Є лише в міста своєї сторони, поруч з
/// <see cref="EconomyHud"/>; ставить обох <c>GameLoader</c>.
/// <para>
/// Межа з симуляцією: тут лише стан цього пристрою, якого інші пристрої мережевої гри не мають і не рахують. Гру
/// змінюють тільки публічні методи <see cref="Colony"/> (<see cref="Colony.TryPlace"/>, <see cref="Colony.SetSpeed"/>…),
/// які в мережевій грі стають наказами. Місто ж лише повідомляє сюди про своє (<see cref="OnPlaced"/>,
/// <see cref="Forget"/>) і нічого звідси не читає.
/// </para>
/// </summary>
public partial class ColonyControls : Node3D
{
	private const float TapSlopPixels = 14f;

	private Colony _colony = null!;
	private EconomyHud _hud = null!;
	private Vector2? _pressPosition;

	/// <summary>Будівля, чию панель відкрито (вибрана тапом, з порадниці чи панелі війська); null — жодна.</summary>
	public Building? Selected { get; private set; }

	public void Setup(Colony colony, EconomyHud hud)
	{
		_colony = colony;
		_hud = hud;
	}

	/// <summary>
	/// Привид іде за клітинкою щотакту, одразу після такту міста (керування — перша дитина міста); мережева гра чекає
	/// наказів — стоїть і він, як і місто.
	/// </summary>
	public override void _PhysicsProcess(double delta)
	{
		if (Sim.Stalled)
			return;
		UpdateGhost();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		switch (@event)
		{
			// Дія — на відпускання і лише без перетягування: так рух карти пальцем
			// не відкриває меню там, де почався жест.
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press:
				_pressPosition = press.Position;
				// Палець на привиді будівлі — тягнемо привид, а не карту.
				if (Placing is not null && IsOnGhost(press.Position))
				{
					_draggingGhost = true;
					GetViewport().SetInputAsHandled();
				}
				break;
			case InputEventMouseMotion motion when _draggingGhost:
				// Відпустили над кнопкою інтерфейсу — відпускання сюди не дійшло; кнопки вже не тримають.
				if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
					_draggingGhost = false;
				else
					DragGhost(motion.Position);
				GetViewport().SetInputAsHandled();
				break;
			case InputEventScreenDrag when _draggingGhost:
				// Поки тягнемо привид, камера стоїть.
				GetViewport().SetInputAsHandled();
				break;
			case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } when _draggingGhost:
				// Відпустили привид — він лишається там; ставить будівлю лише ✓.
				_draggingGhost = false;
				_pressPosition = null;
				GetViewport().SetInputAsHandled();
				break;
			case InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } release:
				if (_pressPosition is not { } start || start.DistanceTo(release.Position) > TapSlopPixels)
				{
					_pressPosition = null;
					return;
				}
				_pressPosition = null;
				// Тап повз відкрите вікно закриває його; тап по іншій будівлі ще й відкриває її панель.
				// Смугу будівництва тап повз неї лише закриває (хрестика в ній немає) — без дії на карті.
				bool pickerWasOpen = _hud.IsBuildPickerOpen;
				bool closedPopup = _hud.ClosePopups();
				if (pickerWasOpen || !TryGetTile(release.Position, out var tile))
					return;
				if (Placing is not null)
				{
					// Тап лише переносить привид сюди: випадковий дотик нічого не будує.
					if (!closedPopup)
						MoveGhost(tile);
				}
				else if (_colony.World.ByTile.GetValueOrDefault(tile) is { } building)
				{
					Select(building);
				}
				else if (_colony.Battlefield.PickChaika(release.Position) is { } chaika)
				{
					// Своя чайка (не в бою) — панель посадки десанту. Будівля під пальцем важить більше (верф поруч).
					_hud.OpenChaikaPanel(chaika);
				}
				else
				{
					// Порожня земля — хрест дій під пальцем, як у референсі.
					Select(null);
					if (_colony.GuildHall is not null && !closedPopup)
						_hud.OpenActionMenu(tile, release.Position);
				}
				break;
			case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
			case InputEventKey { Pressed: true, Keycode: Key.Escape }:
				if (_hud.ClosePopups())
					return;
				if (Placing is not null)
					CancelPlacing();
				else
					Select(null);
				break;
			case InputEventKey { Pressed: true, Keycode: Key.Key1 }:
				_colony.SetSpeed(1);
				break;
			case InputEventKey { Pressed: true, Keycode: Key.Key2 }:
				_colony.SetSpeed(2);
				break;
			case InputEventKey { Pressed: true, Keycode: Key.Key3 }:
				_colony.SetSpeed(3);
				break;
		}
	}

	/// <summary>Клітинка під точкою екрана (тап чи курсор).</summary>
	public bool TryGetTile(Vector2 screenPosition, out Vector2I tile)
	{
		tile = default;
		var map = _colony.Map;
		var camera = _colony.Camera;
		if (!map.RayToGround(camera.ProjectRayOrigin(screenPosition), camera.ProjectRayNormal(screenPosition), out var point))
			return false;

		tile = map.WorldToTile(point);
		return map.InBounds(tile);
	}

	/// <summary>Вибрати будівлю (або нічого) — інтерфейс відкриє чи закриє її панель.</summary>
	public void Select(Building? building)
	{
		Selected?.SetSelected(false);
		Selected = building;
		Selected?.SetSelected(true);
	}

	/// <summary>Будівля зійшла з карти (знесли, зруйнували): була вибрана — вибору більше немає.</summary>
	internal void Forget(Building building)
	{
		if (Selected == building)
			Select(null);
	}

	/// <summary>Що в клітинці, для підказки при тапі: значок, коротко (чип) і докладно (смужка).</summary>
	public (string Icon, string Short, string Long)? TerrainInfo(Vector2I tile)
	{
		var map = _colony.Map;
		if (!map.InBounds(tile))
			return null;
		return map.TerrainAt(tile) switch
		{
			Terrain.Forest => ("wood", Text.TrN("{0} дерево", "{0} дерева", map.WoodAt(tile)), Text.TrN("Ліс: {0} дерево. Лісоруб рубає ліс поруч; вирубаний — відростає", "Ліс: {0} дерева. Лісоруб рубає ліс поруч; вирубаний — відростає", map.WoodAt(tile))),
			Terrain.Rock => ("stone", Text.Tr("камінь, залізо"), Text.Tr("Скеля: камінь, а з Рудні — ще й залізо. Каменоломню ставлять тільки тут")),
			Terrain.Water => ("fish", Text.Tr("риба"), Text.Tr("Вода: риба. Рибальську хату й верф ставлять на березі")),
			_ when map.IsShore(tile) => ("fish", Text.Tr("берег"), Text.Tr("Берег: тут ставлять рибальську хату й верф")),
			_ => null,
		};
	}
}
