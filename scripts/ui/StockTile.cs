using System;
using System.Globalization;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Товар у вкладці «Склад» (scenes/ui/stock_tile.tscn): назва, значок, «скільки/місткість», смужка заповнення.
/// Тло — колір групи товару, як картки в референсі; повне — червона рамка, порожнє — тьмяне.
/// </summary>
public partial class StockTile : PanelContainer
{
	public const string ScenePath = "res://scenes/ui/stock_tile.tscn";

	public static StockTile Create() => GD.Load<PackedScene>(ScenePath).Instantiate<StockTile>();

	public void Show(ResourceType resource, int amount, int cap)
	{
		var color = ResourceInfo.DisplayColor(resource);
		bool full = cap > 0 && amount >= cap;
		if (GetThemeStylebox("panel") is StyleBoxFlat panel)
		{
			panel.BgColor = color.Darkened(0.62f);
			panel.BorderColor = full ? Widgets.Lacking : color.Darkened(0.1f);
			panel.SetBorderWidthAll(full ? 3 : 2);
		}
		string name = ResourceInfo.DisplayName(resource);
		GetNode<Label>("%Name").Text = name;
		TooltipText = name;
		var icon = GetNode<TextureRect>("%Icon");
		string id = Icons.IdOf(resource);
		icon.Texture = Icons.Get(ResourceLoader.Exists($"{Icons.Folder}{id}.svg") ? id : "missing");
		icon.SelfModulate = color.Lightened(0.45f);
		var culture = CultureInfo.CurrentCulture;
		var number = GetNode<Label>("%Amount");
		number.Text = amount.ToString(culture);
		number.Modulate = full ? Widgets.Lacking.Lightened(0.35f) : Colors.White;
		GetNode<Label>("%Cap").Text = $"/{cap.ToString(culture)}";
		var fill = GetNode<ProgressBar>("%Fill");
		fill.Value = (float)amount / Math.Max(1, cap);
		if (fill.GetThemeStylebox("fill") is StyleBoxFlat bar)
			bar.BgColor = full ? Widgets.Lacking : color.Lightened(0.25f);
		// Чого немає — тьмяніше: око одразу бачить, що є.
		Modulate = amount > 0 ? Colors.White : new Color(1, 1, 1, 0.55f);
	}

	/// <summary>Плитка-лічильник без місткості (люди в Ратуші): назва, значок, число; warning — червона рамка.</summary>
	public void ShowCount(string name, string icon, Color color, int amount, bool warning)
	{
		if (GetThemeStylebox("panel") is StyleBoxFlat panel)
		{
			panel.BgColor = color.Darkened(0.7f);
			panel.BorderColor = warning ? Widgets.Lacking : color.Darkened(0.1f);
			panel.SetBorderWidthAll(warning ? 3 : 2);
		}
		GetNode<Label>("%Name").Text = name;
		TooltipText = name;
		var image = GetNode<TextureRect>("%Icon");
		image.Texture = Icons.Get(icon);
		image.SelfModulate = warning ? Widgets.Lacking.Lightened(0.3f) : color.Lightened(0.3f);
		var number = GetNode<Label>("%Amount");
		number.Text = amount.ToString(CultureInfo.CurrentCulture);
		number.Modulate = warning ? Widgets.Lacking.Lightened(0.35f) : Colors.White;
		GetNode<Label>("%Cap").Visible = false;
		GetNode<ProgressBar>("%Fill").Visible = false;
		Modulate = amount > 0 ? Colors.White : new Color(1, 1, 1, 0.55f);
	}
}
