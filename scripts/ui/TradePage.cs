using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Вміст панелі торгівлі (scenes/ui/trade_page.tscn), у стилі книги міста: угорі наше золото й хто торгує
/// (купець чи ринок), нижче — картки товарів <see cref="TradeRow"/>, унизу пояснення. Розкладка — у сцені.
/// </summary>
public partial class TradePage : VBoxContainer
{
	public const string ScenePath = "res://scenes/ui/trade_page.tscn";

	public static TradePage Create() => GD.Load<PackedScene>(ScenePath).Instantiate<TradePage>();

	public VBoxContainer Rows => GetNode<VBoxContainer>("%Rows");
	public HBoxContainer Footer => GetNode<HBoxContainer>("%Footer");

	public override void _Ready()
	{
		GetNode<Label>("%Title").Text = Text.Tr("Торгівля");
		GetNode<Label>("%Note").Text = Text.Tr("Ціна однакова на купівлю й продаж. Купець поповнює запас з кожним приїздом");
	}

	public void ShowHeader(int gold, string status)
	{
		GetNode<Label>("%Gold").Text = gold.ToString(System.Globalization.CultureInfo.CurrentCulture);
		GetNode<Label>("%Status").Text = status;
	}
}
