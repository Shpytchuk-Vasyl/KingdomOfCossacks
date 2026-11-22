using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Книга міста, як журнал у референсі: цілі місії, настрій (загальний і потреби — <see cref="MoodPage"/>)
/// і склад (товари групами — <see cref="StockPage"/>). Закривається тапом повз неї, «Назад» чи Esc — кнопки ✓ немає.
/// Сторінка вкладки будується, коли вкладку відкрили, а далі оновлюється на місці: економіка міняє числа
/// щосекунди, і перебудова щоразу скидала б прокрутку цілей і складу вгору.
/// </summary>
public partial class BookPanel : CartouchePanel
{
	public enum Tab
	{
		Goals,
		Mood,
		Stock,
	}

	private const float RefreshSeconds = 0.5f;
	private const float BodyWidth = 680f;
	private static readonly Color Good = new(0.55f, 0.95f, 0.45f);
	private static readonly Color Muted = new(0.85f, 0.85f, 0.75f);

	private readonly Colony _colony;
	private readonly Dictionary<Tab, Button> _tabButtons = new();
	private readonly List<GoalRow> _goalRows = new();
	private Tab _tab;
	private VBoxContainer _body = null!;
	private string _signature = "";
	private RealTimer _refresh;

	// Сторінка відкритої вкладки; решта — null.
	private MoodPage? _mood;
	private StockPage? _stock;
	private GoalsPage? _goals;

	/// <summary>Вкладка «Цілі»: заголовок, прокрутка зі списком, опис над рядками й рядок під ними.</summary>
	private sealed record GoalsPage(Label Title, ScrollContainer Scroll, VBoxContainer List, Label Description, Label Footer);

	/// <summary>Рядок цілі: значок «виконано», текст і поступ.</summary>
	private sealed record GoalRow(HBoxContainer Row, TextureRect Icon, Label Text, Label Progress);

	public BookPanel(Colony colony, Tab tab) : base("book")
	{
		_colony = colony;
		_tab = tab == Tab.Goals && colony.Goals is null ? Tab.Mood : tab;
	}

	/// <summary>Для Godot (гаряче перезавантаження скриптів); у грі не використовується.</summary>
	public BookPanel() : base("book")
	{
		_colony = null!;
	}

	/// <summary>Прокрутка відкритої вкладки — цілей чи складу; на вкладці настрою її немає (для тестів).</summary>
	internal ScrollContainer? Scroll => _tab switch
	{
		Tab.Goals => _goals?.Scroll,
		Tab.Stock => _stock?.GetNode<ScrollContainer>("%Scroll"),
		_ => null,
	};

	/// <summary>Сторінка складу, коли відкрита вкладка «Склад» (для тестів).</summary>
	internal StockPage? ShownStock => _stock;

	public override void _Ready()
	{
		base._Ready();
		var tabs = new HBoxContainer();
		tabs.AddThemeConstantOverride("separation", 8);
		Content.AddChild(tabs);
		if (_colony.Goals is not null)
			AddTab(tabs, Tab.Goals, "book", Text.Tr("Цілі"));
		AddTab(tabs, Tab.Mood, "happiness", Text.Tr("Настрій"));
		AddTab(tabs, Tab.Stock, "house", Text.Tr("Склад"));
		// Кнопки ✓ немає — книгу закриває тап повз неї.

		_body = new VBoxContainer { CustomMinimumSize = new Vector2(BodyWidth, 0) };
		_body.AddThemeConstantOverride("separation", 6);
		Content.AddChild(_body);
		OpenTab();
	}

	public override void _Process(double delta)
	{
		if (!_refresh.Tick(delta, RefreshSeconds))
			return;
		if (Signature() != _signature)
			Refresh();
	}

	private void AddTab(HBoxContainer tabs, Tab tab, string icon, string caption)
	{
		var button = Widgets.IconButton(icon, caption, () =>
		{
			_tab = tab;
			Callable.From(() => OpenTab()).CallDeferred();
		});
		tabs.AddChild(button);
		_tabButtons[tab] = button;
	}

	private string Signature() => _tab switch
	{
		Tab.Goals => string.Join("|", _colony.Goals?.Goals.Select(g => g.Text + g.Progress + g.Done) ?? Enumerable.Empty<string>()) + _colony.Goals?.Footer,
		Tab.Mood => MoodPage.Signature(_colony),
		Tab.Stock => StockView.Signature(_colony.Stock),
		_ => "",
	};

	/// <summary>Відкрили вкладку: нова сторінка (і прокрутка з початку), одразу з числами.</summary>
	private void OpenTab()
	{
		foreach (var (tab, button) in _tabButtons)
			button.Modulate = tab == _tab ? Widgets.Gold : new Color(1, 1, 1, 0.7f);
		foreach (var child in _body.GetChildren())
		{
			_body.RemoveChild(child);
			child.QueueFree();
		}
		_mood = null;
		_stock = null;
		_goals = null;
		_goalRows.Clear();
		switch (_tab)
		{
			case Tab.Goals:
				_goals = BuildGoals();
				break;
			case Tab.Mood:
				_mood = MoodPage.Create();
				_body.AddChild(_mood);
				break;
			case Tab.Stock:
				_stock = StockPage.Create();
				_body.AddChild(_stock);
				break;
		}
		Refresh();
	}

	/// <summary>Нові числа на ту саму сторінку.</summary>
	private void Refresh()
	{
		_signature = Signature();
		if (_goals is not null)
			ShowGoals(_goals);
		_mood?.Show(_colony);
		_stock?.Show(_colony.Stock, _colony.Balance);
	}

	private GoalsPage BuildGoals()
	{
		var title = new Label { ThemeTypeVariation = "Heading" };
		_body.AddChild(title);
		var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(BodyWidth, 260), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
		_body.AddChild(scroll);
		var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		list.AddThemeConstantOverride("separation", 6);
		scroll.AddChild(list);
		var description = Note("", Muted);
		list.AddChild(description);
		var footer = Note("", Widgets.Gold);
		list.AddChild(footer);
		return new GoalsPage(title, scroll, list, description, footer);
	}

	private void ShowGoals(GoalsPage page)
	{
		var goals = _colony.Goals!;
		page.Title.Text = goals.Title;
		page.Description.Text = goals.Description;
		// Кількість цілей за гру не міняється; якщо ж змінилась — рядки нові, а прокрутка та сама.
		if (_goalRows.Count != goals.Goals.Count)
		{
			foreach (var old in _goalRows)
			{
				page.List.RemoveChild(old.Row);
				old.Row.QueueFree();
			}
			_goalRows.Clear();
			for (int i = 0; i < goals.Goals.Count; i++)
				_goalRows.Add(AddGoalRow(page.List));
			page.List.MoveChild(page.Footer, -1);
		}
		for (int i = 0; i < goals.Goals.Count; i++)
		{
			var goal = goals.Goals[i];
			var row = _goalRows[i];
			row.Icon.Texture = Icons.Get(goal.Done ? "confirm" : "missing");
			row.Icon.SelfModulate = goal.Done ? Good : Muted;
			row.Text.Text = goal.Text;
			row.Progress.Text = goal.Progress;
			row.Progress.AddThemeColorOverride("font_color", goal.Done ? Good : Widgets.Gold);
		}
		page.Footer.Text = goals.Footer ?? "";
		page.Footer.Visible = goals.Footer is not null;
	}

	private static GoalRow AddGoalRow(VBoxContainer list)
	{
		var row = Widgets.Row(8);
		list.AddChild(row);
		var icon = Icons.Make("missing", 26, Muted);
		row.AddChild(icon);
		var text = new Label();
		row.AddChild(text);
		var progress = new Label();
		row.AddChild(progress);
		return new GoalRow(row, icon, text, progress);
	}

	private static Label Note(string text, Color color, float width = BodyWidth)
	{
		var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(width, 0) };
		label.AddThemeFontSizeOverride("font_size", 15);
		label.AddThemeColorOverride("font_color", color);
		return label;
	}
}
