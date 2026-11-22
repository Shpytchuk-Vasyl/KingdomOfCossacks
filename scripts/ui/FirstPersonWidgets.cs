using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Від першої особи на телефоні: права половина екрана — «тягни, щоб дивитися». Пальці, що торкнулися кнопок,
/// сюди не доходять (кнопки лежать вище в дереві); погляд іде в <see cref="PlayerControls.AddLook"/>.
/// </summary>
public partial class LookPad : Control
{
	private int _finger = -1;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		// На ПК мишею погляд крутить камера (курсор захоплено), тож панель потрібна лише для дотиків.
		MouseForcePassScrollEvents = false;
	}

	public override void _GuiInput(InputEvent @event)
	{
		switch (@event)
		{
			case InputEventScreenTouch touch:
				if (touch.Pressed && _finger < 0)
					_finger = touch.Index;
				else if (!touch.Pressed && touch.Index == _finger)
					_finger = -1;
				AcceptEvent();
				break;
			case InputEventScreenDrag drag when drag.Index == _finger:
				PlayerControls.AddLook(drag.Relative);
				AcceptEvent();
				break;
		}
	}

	public override void _Notification(int what)
	{
		if (what == NotificationVisibilityChanged && !Visible)
			_finger = -1;
	}
}

/// <summary>Хрестик посеред екрана від першої особи: біла риска з темною обводкою, щоб видно і на небі, і на траві.</summary>
public partial class Crosshair : Control
{
	private const float Arm = 9f;
	private const float Gap = 4f;
	private static readonly Color Outline = new(0f, 0f, 0f, 0.6f);

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		CustomMinimumSize = Vector2.One * (Arm + Gap) * 2f;
	}

	public override void _Draw()
	{
		var center = Size / 2f;
		foreach (var (width, color) in new[] { (4f, Outline), (2f, Colors.White) })
		{
			foreach (var direction in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
				DrawLine(center + direction * Gap, center + direction * (Gap + Arm), color, width, true);
		}
		DrawCircle(center, 1.5f, Colors.White);
	}
}
