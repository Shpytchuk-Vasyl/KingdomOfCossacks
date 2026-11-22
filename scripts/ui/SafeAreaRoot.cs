using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Корінь інтерфейсу шару: увесь екран мінус безпечна зона. Діти з якорями (кути, краї)
/// тримаються всередині неї — не ховаються під виріз камери чи заокруглений кут.
/// </summary>
public partial class SafeAreaRoot : Control
{
	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		// Якорі — на весь екран, а відступи (безпечну зону) ставить Apply.
		SetAnchorsPreset(LayoutPreset.FullRect);
		GetViewport().SizeChanged += Apply;
		Apply();
	}

	public override void _ExitTree() => GetViewport().SizeChanged -= Apply;

	private void Apply()
	{
		var insets = ScreenSetup.SafeInsets(GetViewport());
		OffsetLeft = insets.Left;
		OffsetTop = insets.Top;
		OffsetRight = -insets.Right;
		OffsetBottom = -insets.Bottom;
	}
}
