using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Вкладка «Настрій» книги міста (scenes/ui/mood_page.tscn): угорі загальний настрій — обличчя, число, смужка
/// з рискою порогу бунту, що це означає, зміна за добу й скільки бунтує; нижче — картки потреб
/// (<see cref="MoodNeeds"/>): їжа, вода, житло, погода, бої, слово кобзарів. Розкладка — у сцені.
/// </summary>
public partial class MoodPage : VBoxContainer
{
	public const string ScenePath = "res://scenes/ui/mood_page.tscn";

	private static readonly Color Calm = new(1f, 0.85f, 0.3f);

	public static MoodPage Create() => GD.Load<PackedScene>(ScenePath).Instantiate<MoodPage>();

	/// <summary>Колір настрою, як обличчя в правому верхньому куті: зелений від 70, жовтий від 50, червоний нижче.</summary>
	public static Color ColorOf(float happiness) =>
		happiness >= 70 ? MoodNeedCard.Good : happiness >= 50 ? Calm : Widgets.Lacking;

	/// <summary>Від чого залежить сторінка: змінилось — перебудувати (книга міста, Ратуша).</summary>
	public static string Signature(Colony colony) =>
		$"{Mathf.RoundToInt(colony.Happiness)}|{colony.Weather}|{colony.Townies.Count(t => t.Home is null)}|{colony.Townies.Count(t => t.IsStriking)}|{colony.Buildings.Count}|"
		+ string.Join(",", colony.Mood.LastDay(colony.DayFraction).Select(kv => $"{kv.Key}{Mathf.RoundToInt(kv.Value)}")) + "|"
		+ string.Join(",", colony.Balance.Foods.Select(colony.Stock.Get));

	public void Show(Colony colony)
	{
		float happiness = colony.Happiness;
		float threshold = colony.Balance.Happiness.StrikeThreshold;
		var color = ColorOf(happiness);
		GetNode<TextureRect>("%Face").SelfModulate = color;
		var value = GetNode<Label>("%Value");
		value.Text = Mathf.RoundToInt(happiness).ToString(System.Globalization.CultureInfo.CurrentCulture);
		value.AddThemeColorOverride("font_color", color);
		GetNode<Label>("%Status").Text = happiness >= 70 ? Text.Tr("Козаки задоволені")
			: happiness >= threshold ? Text.Tr("Спокійно — усі працюють")
			: Text.Tr("Невдоволення: дехто кидає роботу");

		var bar = GetNode<ProgressBar>("%Bar");
		bar.Value = happiness;
		if (bar.GetThemeStylebox("fill") is StyleBoxFlat fill)
			fill.BgColor = color;
		var mark = GetNode<Control>("%Threshold");
		mark.AnchorLeft = mark.AnchorRight = threshold / 100f;
		mark.TooltipText = Text.Tr("поріг бунту");
		GetNode<Label>("%Note").Text = Text.Tr("Нижче {0} жителі кидають роботу — що нижче, то частіше. Від {0} працюють спокійно.", Mathf.RoundToInt(threshold));

		float day = colony.Mood.LastDay(colony.DayFraction).Values.Sum();
		GetNode<Label>("%TrendCaption").Text = Text.Tr("за добу");
		var trend = GetNode<Label>("%TrendValue");
		trend.Text = MoodNeeds.Change(day);
		trend.AddThemeColorOverride("font_color", day > 0 ? MoodNeedCard.Good : day < 0 ? Widgets.Lacking.Lightened(0.2f) : new Color(1, 1, 1, 0.6f));
		int striking = colony.Townies.Count(t => t.IsStriking);
		var strikes = GetNode<Label>("%Strikes");
		strikes.Text = Text.Tr("бунтують: {0}", striking);
		strikes.Visible = striking > 0;

		var grid = GetNode<GridContainer>("%Needs");
		foreach (var child in grid.GetChildren())
		{
			grid.RemoveChild(child);
			child.QueueFree();
		}
		foreach (var need in MoodNeeds.For(colony))
		{
			var card = MoodNeedCard.Create();
			grid.AddChild(card);
			card.Show(need);
		}
	}
}
