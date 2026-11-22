using System;
using System.Linq;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>Склад для панелей, що його показують: змінився підпис — вміст треба перебудувати.</summary>
public static class StockView
{
	/// <summary>Запас кожного товару й місткість одним рядком: однаковий рядок — нічого не змінилось.</summary>
	public static string Signature(Stockpile stock) =>
		string.Join(",", Enum.GetValues<ResourceType>().Select(r => stock.Get(r))) + $"|{stock.StorageCap}";
}
