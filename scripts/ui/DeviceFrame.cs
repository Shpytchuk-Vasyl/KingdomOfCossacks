using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Для --phone: малює поверх гри те, що на справжньому телефоні з'їдає екран, —
/// заокруглені кути, виріз камери зліва й смугу жестів знизу. Усе, що під ними, гравець не побачить.
/// </summary>
public partial class DeviceFrame : Control
{
	private const int CornerSegments = 12;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GetViewport().SizeChanged += QueueRedraw;
	}

	public override void _Draw()
	{
		float toCanvas = Size.Y / Mathf.Max(DisplayServer.WindowGetSize().Y, 1);
		var insets = ((ScreenSetup)GetParent()).WindowInsets().Scaled(toCanvas);
		float radius = ScreenSetup.PhoneCornerRadiusInWindow * toCanvas;

		DrawCorner(new Vector2(0, 0), new Vector2(1, 1), radius);
		DrawCorner(new Vector2(Size.X, 0), new Vector2(-1, 1), radius);
		DrawCorner(new Vector2(0, Size.Y), new Vector2(1, -1), radius);
		DrawCorner(new Vector2(Size.X, Size.Y), new Vector2(-1, -1), radius);

		// Виріз камери — «пігулка» біля лівого краю посередині.
		float width = insets.Left * 0.7f;
		float height = Size.Y * 0.16f;
		float round = width / 2;
		float top = (Size.Y - height) / 2;
		DrawRect(new Rect2(0, top, round, height), Colors.Black);
		DrawRect(new Rect2(0, top + round, width, height - 2 * round), Colors.Black);
		DrawCircle(new Vector2(round, top + round), round, Colors.Black);
		DrawCircle(new Vector2(round, top + height - round), round, Colors.Black);

		// Смуга жестів.
		float barWidth = Size.X * 0.22f;
		DrawLine(new Vector2((Size.X - barWidth) / 2, Size.Y - insets.Bottom / 2), new Vector2((Size.X + barWidth) / 2, Size.Y - insets.Bottom / 2),
			new Color(1, 1, 1, 0.8f), Mathf.Max(2f, insets.Bottom * 0.12f), true);
	}

	/// <summary>Чорна ділянка між кутом екрана й дугою заокруглення.</summary>
	private void DrawCorner(Vector2 corner, Vector2 inward, float radius)
	{
		var center = corner + inward * radius;
		var points = new List<Vector2> { corner };
		for (int i = 0; i <= CornerSegments; i++)
		{
			float angle = Mathf.Pi / 2 * i / CornerSegments;
			points.Add(center - new Vector2(Mathf.Cos(angle) * inward.X, Mathf.Sin(angle) * inward.Y) * radius);
		}
		DrawColoredPolygon(points.ToArray(), Colors.Black);
	}
}
