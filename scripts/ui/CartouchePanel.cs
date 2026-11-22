using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Панель-картуш, як панелі будівель у референсі: на верхній облямівці посередині — «герб»
/// (кругле золоте тло зі значком продукції), а вміст починається під ним.
/// У сцені (.tscn) вміст — дочірній VBoxContainer «Content» (або перший VBoxContainer), а значок герба — властивість CrestIcon.
/// </summary>
public partial class CartouchePanel : PanelContainer
{
	private const float CrestSize = 44f;

	public CartouchePanel(string? crestIcon)
	{
		CrestIcon = crestIcon ?? "";
		MouseFilter = MouseFilterEnum.Stop;
	}

	public CartouchePanel() : this(null)
	{
	}

	/// <summary>
	/// Підсумок гри поверх усього на layer: темне тло й картуш із гербом (прапор — перемога, корона — поразка)
	/// і заголовком. Повертає вміст картуша — туди йдуть текст і кнопки.
	/// </summary>
	public static VBoxContainer OpenResult(Node layer, bool victory)
	{
		var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f) };
		layer.AddChild(dim);
		dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		var center = new CenterContainer();
		layer.AddChild(center);
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		var panel = new CartouchePanel(victory ? "flag" : "crown");
		center.AddChild(panel);
		var box = panel.Content;
		box.AddChild(new Label { Text = victory ? Text.Tr("Перемога!") : Text.Tr("Поразка"), ThemeTypeVariation = "Title", HorizontalAlignment = HorizontalAlignment.Center });
		return box;
	}

	/// <summary>Значок герба з assets/icons (без розширення); порожньо — без герба.</summary>
	[Export]
	public string CrestIcon { get; set; }

	/// <summary>Вміст панелі: вертикальний стовпчик з відступом під герб.</summary>
	public VBoxContainer Content { get; private set; } = null!;

	public override void _Ready()
	{
		Content = GetNodeOrNull<VBoxContainer>("Content")
			?? (GetChildCount() > 0 ? GetChild(0) as VBoxContainer : null)
			?? new VBoxContainer();
		if (Content.GetParent() is null)
		{
			Content.AddThemeConstantOverride("separation", 8);
			AddChild(Content);
		}
		if (CrestIcon != "")
		{
			var room = new Control { CustomMinimumSize = new Vector2(0, CrestSize * 0.35f), MouseFilter = MouseFilterEnum.Ignore };
			Content.AddChild(room);
			Content.MoveChild(room, 0);
		}
	}

	public override void _Draw()
	{
		if (CrestIcon == "")
			return;
		var center = new Vector2(Size.X / 2, 0);
		float radius = CrestSize / 2;
		DrawCircle(center, radius + 3, new Color(0.72f, 0.55f, 0.28f));
		DrawCircle(center, radius, new Color(0.3f, 0.12f, 0.08f));
		var icon = Icons.Get(CrestIcon);
		float inner = CrestSize * 0.68f;
		DrawTextureRect(icon, new Rect2(center - new Vector2(inner, inner) / 2, new Vector2(inner, inner)), false, Widgets.Gold);
	}
}
