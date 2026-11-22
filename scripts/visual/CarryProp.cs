using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Що несе житель: модель вантажу з файлу (carry у models.json: колоди, мішок, бочка…) у руках перед грудьми,
/// а поки моделі немає — значок ресурсу над головою на темному кружечку. Де саме — у сцені scenes/people/carry.tscn
/// (вузли Icon і Hands для людини 0,7 м; людям, зібраним кодом, сцену збільшує Walker).
/// </summary>
public partial class CarryProp : Node3D
{
	public const string ScenePath = "res://scenes/people/carry.tscn";

	/// <summary>Розмір значка над головою, м.</summary>
	[Export] public float IconSize { get; set; } = 0.24f;

	/// <summary>У скільки разів кружечок під значком більший за значок.</summary>
	[Export] public float BackScale { get; set; } = 1.45f;

	private Node3D _icon = null!;
	private Sprite3D _picture = null!;
	private Sprite3D _back = null!;
	private Node3D _hands = null!;
	private Node3D? _load;
	private string? _shown;

	public static CarryProp Create() => GD.Load<PackedScene>(ScenePath).Instantiate<CarryProp>();

	public override void _Ready()
	{
		_icon = GetNode<Node3D>("Icon");
		_picture = GetNode<Sprite3D>("Icon/Picture");
		_back = GetNode<Sprite3D>("Icon/Back");
		_hands = GetNode<Node3D>("Hands");
		_icon.Visible = false;
	}

	/// <summary>Показати вантаж за id ресурсу (wood, water…, як значки в assets/icons); null — руки порожні.</summary>
	public void Carry(string? id)
	{
		if (id == _shown)
			return;
		_shown = id;
		_load?.QueueFree();
		_load = null;
		_icon.Visible = false;
		if (id is null)
			return;

		if (ModelLibrary.CarryModel(id) is { } load)
		{
			_load = load;
			_hands.AddChild(load);
			return;
		}

		var texture = UI.Icons.Get(id);
		_picture.Texture = texture;
		_picture.PixelSize = IconSize / Mathf.Max(texture.GetWidth(), 1);
		_back.PixelSize = IconSize * BackScale / Mathf.Max(_back.Texture?.GetWidth() ?? 1, 1);
		_icon.Visible = true;
	}
}
