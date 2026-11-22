using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Книга міста, торгівля й військо оновлюють числа на місці: прокрутка складу й товарів переживає зміну даних,
/// рядки й кнопки торгівлі не перестворюються (натиск не губиться, угода одна на натиск), рядки коронних
/// будівель лишаються ті самі, коли починається бій. Тест-карти «Пісочниця» (ринок, багато товарів) і
/// «Бій за заставу».
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class PanelRefreshTest
{
	/// <summary>Панель оновлюється раз на 0,5 с; чекаємо з запасом.</summary>
	private const double RefreshWait = 2;

	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	[TestCase(Timeout = 120000)]
	public async Task BookStockKeepsScrollWhenStockChanges()
	{
		using var runner = await Start("sandbox");
		var colony = runner.Scene().GetNode<Colony>("Colony");
		var book = new BookPanel(colony, BookPanel.Tab.Stock);
		Open(runner, book);
		await runner.Seconds(0.3);

		var scroll = book.Scroll!;
		int scrolled = await ScrollDown(runner, scroll);
		var tile = book.ShownStock!.TileOf(ResourceType.Wood);
		colony.Stock.Add(ResourceType.Wood, 1);
		AssertThat(await runner.Until(() => Amount(tile) == colony.Stock.Get(ResourceType.Wood), RefreshWait)).IsTrue();

		AssertThat(book.ShownStock!.TileOf(ResourceType.Wood)).IsSame(tile);
		AssertThat(book.Scroll).IsSame(scroll);
		AssertThat(scroll.ScrollVertical).IsEqual(scrolled);
	}

	[TestCase(Timeout = 120000)]
	public async Task TradeRowsStayWhileNumbersChange()
	{
		using var runner = await Start("sandbox");
		var colony = runner.Scene().GetNode<Colony>("Colony");
		var goods = colony.Merchant.Goods.ToList();
		colony.Merchant.Restore(new MerchantSave
		{
			IsPresent = true,
			LeaveDay = colony.Day + 99,
			Supply = new SortedDictionary<ResourceType, int>(goods.ToDictionary(r => r, _ => 50)),
			Demand = new SortedDictionary<ResourceType, int>(goods.ToDictionary(r => r, _ => 50)),
		});
		var trade = new TradePanel(colony, () => { });
		Open(runner, trade);
		await runner.Seconds(0.3);

		var scroll = trade.Scroll;
		int scrolled = await ScrollDown(runner, scroll);
		var row = trade.RowOf(ResourceType.Wood);
		var buy = row.GetNode<Button>("%Buy");
		int wood = colony.Stock.Get(ResourceType.Wood);
		buy.EmitSignal(BaseButton.SignalName.Pressed);
		AssertThat(colony.Stock.Get(ResourceType.Wood)).IsEqual(wood + 1);

		// Числа змінились — рядок і кнопка ті самі, і натиск і далі дає рівно одну угоду.
		colony.Stock.Add(ResourceType.Gold, 7);
		int gold = colony.Stock.Get(ResourceType.Gold);
		var amount = row.GetNode<Label>("%Amount");
		string before = amount.Text;
		colony.Stock.Add(ResourceType.Wood, 1);
		AssertThat(await runner.Until(() => amount.Text != before, RefreshWait)).IsTrue();
		AssertThat(trade.RowOf(ResourceType.Wood)).IsSame(row);
		AssertThat(scroll.ScrollVertical).IsEqual(scrolled);

		wood = colony.Stock.Get(ResourceType.Wood);
		buy.EmitSignal(BaseButton.SignalName.Pressed);
		AssertThat(colony.Stock.Get(ResourceType.Wood)).IsEqual(wood + 1);
		AssertThat(colony.Stock.Get(ResourceType.Gold)).IsEqual(gold - colony.Merchant.Price(ResourceType.Wood));
	}

	[TestCase(Timeout = 120000)]
	public async Task ArmyRowsStayWhenFightStarts()
	{
		using var runner = await Start("field_battle");
		var colony = runner.Scene().GetNode<Colony>("Colony");
		var army = new ArmyPanel(colony, () => { });
		Open(runner, army);
		await runner.Seconds(0.3);

		var rows = army.TargetRows.ToList();
		var camp = colony.Buildings.First(b => b.Faction == Team.Royals && b.Def.Id == BuildingIds.RoyalBarracks);
		AssertThat(rows.Select(r => r.Building)).Contains(camp);
		var battlefield = colony.Battlefield;
		battlefield.Attack(camp, colony.Team, battlefield.Units.Where(u => u.Team == colony.Team && u.IsWarrior && !u.IsNaval).ToList());
		var icon = (TextureRect)rows.Single(r => r.Building == camp).Row.GetChild(0);
		AssertThat(await runner.Until(() => icon.Texture == Icons.Get("battle"), RefreshWait)).IsTrue();

		AssertThat(army.TargetRows.Select(r => r.Row).ToList()).IsEqual(rows.Select(r => r.Row).ToList());
	}

	private static async Task<ISceneRunner> Start(string map)
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get(map));
		var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		runner.Scene().GetNode<Colony>("Colony").AutosaveEnabled = false;
		await runner.Seconds(0.5);
		return runner;
	}

	private static void Open(ISceneRunner runner, Control panel)
	{
		var layer = new CanvasLayer();
		runner.Scene().AddChild(layer);
		layer.AddChild(panel);
	}

	/// <summary>
	/// Гортає вміст на 40 пікселів униз; повертає, куди догорнуло. Прокрутка нижча, ніж у грі: як на малому екрані
	/// телефона, вміст тоді напевно вищий за неї, хоч би скільки товарів чи рядків було в даних.
	/// </summary>
	private static async Task<int> ScrollDown(ISceneRunner runner, ScrollContainer scroll)
	{
		scroll.CustomMinimumSize = new Vector2(scroll.CustomMinimumSize.X, 120);
		await runner.AwaitIdleFrame();
		await runner.AwaitIdleFrame();
		var bar = scroll.GetVScrollBar();
		// Вміст має бути вищим за прокрутку, інакше гортати нічого й тест нічого не перевіряє.
		AssertThat(bar.MaxValue - bar.Page).IsGreater(40.0);
		scroll.ScrollVertical = 40;
		await runner.AwaitIdleFrame();
		AssertThat(scroll.ScrollVertical).IsEqual(40);
		return scroll.ScrollVertical;
	}

	private static int Amount(StockTile tile) => int.Parse(tile.GetNode<Label>("%Amount").Text, System.Globalization.CultureInfo.CurrentCulture);
}
