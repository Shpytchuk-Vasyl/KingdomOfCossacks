using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Картка однієї потреби у вкладці «Настрій» (scenes/ui/mood_need.tscn): значок у кружечку, назва, скільки
/// дала за добу, як зараз і що піднімає / опускає. Розкладка й кольори — у сцені; тут лише вміст і
/// колір смужки ліворуч (зелена — добре, червона — тягне настрій униз).
/// </summary>
public partial class MoodNeedCard : PanelContainer
{
	public const string ScenePath = "res://scenes/ui/mood_need.tscn";

	public static readonly Color Good = new(0.55f, 0.95f, 0.45f);
	public static readonly Color Neutral = new(0.72f, 0.55f, 0.28f);

	public static MoodNeedCard Create() => GD.Load<PackedScene>(ScenePath).Instantiate<MoodNeedCard>();

	public void Show(MoodNeed need)
	{
		var color = need.Status switch
		{
			NeedStatus.Good => Good,
			NeedStatus.Bad => Widgets.Lacking,
			_ => Neutral,
		};
		if (GetThemeStylebox("panel") is StyleBoxFlat panel)
			panel.BorderColor = color;
		var icon = GetNode<TextureRect>("%Icon");
		icon.Texture = Icons.Get(need.Icon);
		icon.SelfModulate = need.Status == NeedStatus.Bad ? Widgets.Lacking.Lightened(0.3f) : Widgets.Gold;
		GetNode<Label>("%Title").Text = need.Title;

		var delta = GetNode<Label>("%Delta");
		delta.Text = MoodNeeds.Change(need.LastDay);
		delta.TooltipText = Text.Tr("за останню добу");
		delta.AddThemeColorOverride("font_color", need.LastDay > 0 ? Good : need.LastDay < 0 ? Widgets.Lacking.Lightened(0.2f) : new Color(1, 1, 1, 0.45f));

		var state = GetNode<RichTextLabel>("%State");
		state.Text = need.State;
		state.Visible = need.State != "";
		var effects = GetNode<Label>("%Effects");
		effects.Text = need.Effects;
		effects.Visible = need.Effects != "";
	}
}
