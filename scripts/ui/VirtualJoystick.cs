using System;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Віртуальний джойстик. Кожен джойстик тримає свій палець (мультитач), тож обидва працюють
/// одночасно. На ПК з аргументом --touch ним можна керувати мишею.
/// </summary>
public partial class VirtualJoystick : Control
{
	private const int MouseIndex = -100;

	[Export] public float Radius { get; set; } = 90f;

	public Vector2 Value { get; private set; }
	public bool Active { get; private set; }

	/// <summary>Палець відпущено; передається останнє положення ручки.</summary>
	public event Action<Vector2>? Released;

	private int _touchIndex = -1;

	public override void _Ready()
	{
		// Stop: дотики до джойстика не стають «кліками» по карті під ним.
		MouseFilter = MouseFilterEnum.Stop;
		CustomMinimumSize = new Vector2(Radius, Radius) * 2.4f;
	}

	public override void _Input(InputEvent @event)
	{
		if (!IsVisibleInTree())
			return;

		switch (@event)
		{
			case InputEventScreenTouch { Pressed: true } touch when _touchIndex < 0 && GetGlobalRect().HasPoint(touch.Position):
				Begin(touch.Index, touch.Position);
				break;
			case InputEventScreenTouch { Pressed: false } touch when touch.Index == _touchIndex:
				End();
				break;
			case InputEventScreenDrag drag when drag.Index == _touchIndex:
				Track(drag.Position);
				break;
			case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click
				when !DisplayServer.IsTouchscreenAvailable() && _touchIndex < 0 && GetGlobalRect().HasPoint(click.Position):
				Begin(MouseIndex, click.Position);
				break;
			case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _touchIndex == MouseIndex:
				End();
				break;
			case InputEventMouseMotion motion when _touchIndex == MouseIndex:
				Track(motion.Position);
				break;
			default:
				return;
		}
		GetViewport().SetInputAsHandled();
	}

	public override void _Draw()
	{
		var center = Size / 2f;
		DrawCircle(center, Radius, new Color(1f, 1f, 1f, Active ? 0.22f : 0.12f));
		DrawArc(center, Radius, 0, Mathf.Tau, 48, new Color(1f, 1f, 1f, 0.5f), 3f, true);
		DrawCircle(center + Value * Radius, Radius * 0.4f, new Color(1f, 0.85f, 0.2f, Active ? 0.85f : 0.45f));
	}

	private void Begin(int index, Vector2 position)
	{
		_touchIndex = index;
		Active = true;
		Track(position);
	}

	private void Track(Vector2 position)
	{
		var offset = (position - GetGlobalRect().GetCenter()) / Radius;
		Value = offset.Length() > 1f ? offset.Normalized() : offset;
		QueueRedraw();
	}

	private void End()
	{
		var last = Value;
		_touchIndex = -1;
		Active = false;
		Value = Vector2.Zero;
		QueueRedraw();
		Released?.Invoke(last);
	}
}
