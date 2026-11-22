using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Вкладка «Склад» книги міста (scenes/ui/stock_page.tscn): угорі золото й місткість складів, нижче товари
/// групами — плитки <see cref="StockTile"/> зі значком, кількістю й смужкою. Групи беруться з даних: товар
/// стоїть у розділі будівлі, що його робить (economy.json, «categories»), тож новий товар з новою будівлею
/// з'явиться сам; товар, якого ніхто не робить (питний мед — лише в купця), — в «Іншому».
/// </summary>
public partial class StockPage : VBoxContainer
{
	public const string ScenePath = "res://scenes/ui/stock_page.tscn";
	public const string GroupScenePath = "res://scenes/ui/stock_group.tscn";

	/// <summary>Група товарів: назва, значок і товари в порядку переліку.</summary>
	public sealed record Group(string Name, string Icon, IReadOnlyList<ResourceType> Goods);

	private readonly List<(ResourceType Resource, StockTile Tile)> _tiles = new();

	public static StockPage Create() => GD.Load<PackedScene>(ScenePath).Instantiate<StockPage>();

	/// <summary>Усі товари, крім золота (воно окремо, угорі), по групах у порядку розділів economy.json.</summary>
	public static List<Group> Groups(EconomyBalance balance)
	{
		var producer = new Dictionary<ResourceType, string>();
		foreach (var building in balance.Buildings.Where(b => !b.RoyalOnly))
		{
			foreach (var production in building.Levels.SelectMany(l => l.Productions).Where(p => !p.IsUnit && !p.IsResearch))
				producer.TryAdd(production.OutputType, building.Category);
		}
		var goods = Enum.GetValues<ResourceType>().Where(r => r != ResourceType.Gold).ToList();
		var groups = balance.Categories
			.Select(c => new Group(c.Name, c.Icon, goods.Where(r => producer.GetValueOrDefault(r) == c.Id).ToList()))
			.ToList();
		var known = balance.Categories.Select(c => c.Id).ToHashSet();
		groups.Add(new Group(Text.Tr("Інше"), "trade", goods.Where(r => !producer.TryGetValue(r, out string? category) || !known.Contains(category)).ToList()));
		return groups.Where(g => g.Goods.Count > 0).ToList();
	}

	/// <summary>
	/// Показати товари; повторний виклик на тій самій сторінці оновлює числа. Групи й плитки будуються при першому
	/// виклику, далі плитки лише оновлюються на місці: склад міняється щосекунди, а плиток — кілька десятків сцен.
	/// </summary>
	/// <param name="stock">Склади міста.</param>
	/// <param name="balance">Баланс: з нього групи товарів.</param>
	/// <param name="scroll">false — без власної прокрутки (у панелі будівлі, що й так прокручується).</param>
	public void Show(Stockpile stock, EconomyBalance balance, bool scroll = true)
	{
		if (!scroll)
		{
			var box = GetNode<ScrollContainer>("%Scroll");
			box.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
			box.CustomMinimumSize = new Vector2(box.CustomMinimumSize.X, 0);
		}
		var culture = CultureInfo.CurrentCulture;
		GetNode<Label>("%Gold").Text = stock.Get(ResourceType.Gold).ToString(culture);
		GetNode<Label>("%Capacity").Text = Text.TrN("до {1} кожного товару · {0} склад", "до {1} кожного товару · {0} склади", stock.GeneralStoreCount, stock.StorageCap);

		if (_tiles.Count == 0)
			BuildGroups(balance);
		bool anyFull = false;
		foreach (var (resource, tile) in _tiles)
		{
			tile.Show(resource, stock.Get(resource), stock.Cap(resource));
			anyFull |= stock.IsFull(resource);
		}
		var note = GetNode<Label>("%FullNote");
		note.Text = Text.Tr("Червоне — склад повний: зайве нікуди класти. Збудуйте комору або продайте купцеві");
		note.Visible = anyFull;
	}

	/// <summary>Плитка товару (для тестів).</summary>
	internal StockTile TileOf(ResourceType resource) => _tiles.First(t => t.Resource == resource).Tile;

	private void BuildGroups(EconomyBalance balance)
	{
		var holder = GetNode<VBoxContainer>("%Groups");
		var scene = GD.Load<PackedScene>(GroupScenePath);
		foreach (var group in Groups(balance))
		{
			var box = scene.Instantiate<Control>();
			holder.AddChild(box);
			box.GetNode<TextureRect>("%Icon").Texture = Icons.Get(group.Icon);
			box.GetNode<Label>("%Name").Text = group.Name;
			var tiles = box.GetNode<HFlowContainer>("%Tiles");
			foreach (var resource in group.Goods)
			{
				var tile = StockTile.Create();
				tiles.AddChild(tile);
				_tiles.Add((resource, tile));
			}
		}
	}
}
