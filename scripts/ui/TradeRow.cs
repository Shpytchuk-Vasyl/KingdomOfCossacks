using System;
using System.Globalization;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Товар у торгівлі (scenes/ui/trade_row.tscn), карткою як потреби в книзі: значок у кружечку, назва,
/// скільки в нас (смужка до місткості складу), ціна й кнопки «Купити · скільки ще продасть купець» /
/// «Продати · скільки ще купить». Смужка ліворуч — колір товару. Розкладка — у сцені.
/// </summary>
public partial class TradeRow : PanelContainer
{
	public const string ScenePath = "res://scenes/ui/trade_row.tscn";

	public static TradeRow Create() => GD.Load<PackedScene>(ScenePath).Instantiate<TradeRow>();

	/// <summary>
	/// Що роблять кнопки: buy / sell — угода на одну штуку. Підписується раз, а Show далі лише оновлює числа:
	/// рядок не перестворюється, і натиск не губиться, якщо числа змінились між натиском і відпусканням.
	/// </summary>
	public void Bind(Action buy, Action sell)
	{
		GetNode<Button>("%Buy").Pressed += buy;
		GetNode<Button>("%Sell").Pressed += sell;
	}

	/// <summary>Числа рядка товару: скільки в нас, ціна, скільки купець ще продасть і купить.</summary>
	public void Show(ResourceType resource, int have, int cap, int price, int supply, int demand, int gold)
	{
		var color = ResourceInfo.DisplayColor(resource);
		bool full = cap > 0 && have >= cap;
		if (GetThemeStylebox("panel") is StyleBoxFlat panel)
			panel.BorderColor = color.Lightened(0.1f);
		var icon = GetNode<TextureRect>("%Icon");
		icon.Texture = Icons.Get(Icons.IdOf(resource));
		icon.SelfModulate = color.Lightened(0.45f);
		GetNode<Label>("%Name").Text = ResourceInfo.DisplayName(resource);

		var culture = CultureInfo.CurrentCulture;
		var amount = GetNode<Label>("%Amount");
		amount.Text = Text.Tr("у нас {0}/{1}", have.ToString(culture), cap.ToString(culture));
		amount.Modulate = full ? Widgets.Lacking.Lightened(0.35f) : Colors.White;
		var fill = GetNode<ProgressBar>("%Fill");
		fill.Value = (float)have / Math.Max(1, cap);
		if (fill.GetThemeStylebox("fill") is StyleBoxFlat bar)
			bar.BgColor = full ? Widgets.Lacking : color.Lightened(0.25f);
		var priceLabel = GetNode<Label>("%PriceValue");
		priceLabel.Text = price.ToString(culture);
		priceLabel.Modulate = gold < price ? Widgets.Lacking.Lightened(0.35f) : Widgets.Gold;

		var buyButton = GetNode<Button>("%Buy");
		// Без обмежень (питний мед) — без числа.
		buyButton.Text = supply >= Economy.Merchant.Unlimited ? Text.Tr("Купити") : Text.Tr("Купити · {0}", supply);
		buyButton.Disabled = supply <= 0 || gold < price || full;
		var sellButton = GetNode<Button>("%Sell");
		sellButton.Text = demand >= Economy.Merchant.Unlimited ? Text.Tr("Продати") : Text.Tr("Продати · {0}", demand);
		sellButton.Disabled = demand <= 0 || have <= 0;
		// Нічим не торгуємо — тьмяніше, як порожній товар на складі.
		Modulate = supply > 0 || (demand > 0 && have > 0) ? Colors.White : new Color(1, 1, 1, 0.6f);
	}
}
