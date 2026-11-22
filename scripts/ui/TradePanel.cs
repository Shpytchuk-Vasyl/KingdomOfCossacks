using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Торгівля, як у референсі: угорі наше золото й хто торгує (купець чи ринок), далі картки товарів —
/// скільки в нас (смужка до місткості складу), ціна, скільки купець ще продасть і купить.
/// Ціна однакова в обидва боки; кожна угода — одна штука. Вигляд — сцени <see cref="TradePage"/> і
/// <see cref="TradeRow"/> (у стилі книги міста).
/// Рядки будуються раз (товари купця не міняються), далі оновлюються на місці: економіка міняє числа
/// щосекунди, і перебудова скидала б прокрутку й губила натиск, якщо кнопка зникала до відпускання.
/// </summary>
public partial class TradePanel : CartouchePanel
{
	private const float RefreshSeconds = 0.25f;

	private readonly Colony _colony;
	private readonly Action _close;
	private readonly List<(ResourceType Resource, TradeRow Row)> _rows = new();
	private TradePage _page = null!;
	private string _signature = "";
	private RealTimer _refresh;

	public TradePanel(Colony colony, Action close) : base("trade")
	{
		_colony = colony;
		_close = close;
	}

	/// <summary>Для Godot (гаряче перезавантаження скриптів); у грі не використовується.</summary>
	public TradePanel() : base("trade")
	{
		_colony = null!;
		_close = () => { };
	}

	/// <summary>Рядок товару (для тестів).</summary>
	internal TradeRow RowOf(ResourceType resource) => _rows.First(r => r.Resource == resource).Row;

	/// <summary>Прокрутка карток товарів (для тестів).</summary>
	internal ScrollContainer Scroll => _page.GetNode<ScrollContainer>("%Scroll");

	public override void _Ready()
	{
		base._Ready();
		_page = TradePage.Create();
		Content.AddChild(_page);
		_page.Footer.AddChild(Widgets.IconButton("confirm", "", _close));
		foreach (var resource in _colony.Merchant.Goods)
		{
			var r = resource;
			var row = TradeRow.Create();
			_page.Rows.AddChild(row);
			row.Bind(() => Trade(() => _colony.Buy(r)), () => Trade(() => _colony.Sell(r)));
			_rows.Add((resource, row));
		}
		Refresh();
	}

	public override void _Process(double delta)
	{
		if (!_colony.CanTrade)
		{
			_close();
			return;
		}
		if (!_refresh.Tick(delta, RefreshSeconds))
			return;
		if (Signature() != _signature)
			Refresh();
	}

	private string Signature()
	{
		var merchant = _colony.Merchant;
		var stock = _colony.Stock;
		return $"{stock.Get(ResourceType.Gold)}|{stock.StorageCap}|{merchant.IsPresent}|{merchant.LeaveDay}|{merchant.NextArrivalDay}|{_colony.TradeVolume}|"
			+ string.Join(",", merchant.Goods.Select(r => $"{stock.Get(r)}:{stock.Cap(r)}:{merchant.Supply(r)}:{merchant.Demand(r)}"));
	}

	private void Refresh()
	{
		_signature = Signature();
		var merchant = _colony.Merchant;
		var stock = _colony.Stock;
		int gold = stock.Get(ResourceType.Gold);
		bool empty = merchant.Goods.All(r => merchant.Supply(r) == 0 && merchant.Demand(r) == 0);
		string state = merchant.IsPresent ? Text.Tr("Купець у місті до {0:0}-го дня", merchant.LeaveDay)
			: empty ? Text.Tr("Ринок порожній: купець ще не привіз товару. Приїде близько {0:0}-го дня", merchant.NextArrivalDay)
			: Text.Tr("Ринок: торгуємо тим, що лишилося від купця");
		// Прогрес торгівлі: видно, що вища Ратуша й більші склади дають більше угод.
		_page.ShowHeader(gold, state + " " + Text.Tr("Обсяг торгівлі ×{0:0.0} — більше за вищу Ратушу й більші склади", _colony.TradeVolume));

		foreach (var (resource, row) in _rows)
			row.Show(resource, stock.Get(resource), stock.Cap(resource), merchant.Price(resource), merchant.Supply(resource), merchant.Demand(resource), gold);
	}

	/// <summary>Угода й одразу нові числа: кнопка, якою вже нічого не купиш, стає неактивною без затримки.</summary>
	private void Trade(Action deal)
	{
		deal();
		Refresh();
	}
}
