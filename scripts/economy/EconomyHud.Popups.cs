using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Вікна поверх гри: панель будівлі, хрест дій, картка будівництва, торгівля, військо, книга, пауза; кнопка «Назад».
/// </summary>
public partial class EconomyHud
{
	/// <summary>
	/// Закриває відкрите вікно; true — було що закривати (тоді тап більше нічого не робить).
	/// Закрита панель будівлі знімає й вибір будівлі.
	/// </summary>
	public bool ClosePopups() => ClosePopups(deselect: true);

	private bool ClosePopups(bool deselect)
	{
		bool closed = _popup is not null;
		bool wasBuildingPanel = _popup is BuildingPanel;
		_popup?.QueueFree();
		_popup = null;
		_popupHint = null;
		if (GetTree().Paused && closed)
			GetTree().Paused = false;
		if (wasBuildingPanel && deselect)
		{
			_panelFor = null;
			_controls.Select(null);
		}
		return closed;
	}

	/// <summary>«Назад»: закрити вікно → вийти з керування воїном → скасувати будівництво → пауза.</summary>
	public void GoBack()
	{
		if (_popup is SettingsScreen)
		{
			OpenPause();
			return;
		}
		if (ClosePopups())
			return;
		if (_colony.Battlefield.LocalControl.Controlled is not null)
			_colony.Battlefield.LocalControl.ReleaseControl();
		else if (_controls.Placing is not null && _controls.Placing.Id != BuildingIds.GuildHall)
			_controls.CancelPlacing();
		else
			OpenPause();
	}

	/// <summary>Вибрали будівлю (тапом) — відкриваємо її панель посеред екрана: збоку від пальця вона стрибала б то зліва, то справа.</summary>
	private void UpdateBuildingPanel()
	{
		var selected = _controls.Selected is { } building && IsInstanceValid(building) ? building : null;
		if (selected == _panelFor)
			return;
		_panelFor = selected;
		if (selected is null)
		{
			if (_popup is BuildingPanel)
				ClosePopups(deselect: false);
			return;
		}
		ShowPopup(new BuildingPanel(_colony, selected, () => ClosePopups()), selected.LevelDef.Name);
		_advisor.Notify("building_panel");
	}

	/// <summary>Торкнулись своєї чайки — панель посадки, посеред екрана, як і панель будівлі.</summary>
	public void OpenChaikaPanel(Battle.Unit chaika)
	{
		_controls.Select(null);
		ShowPopup(ChaikaPanel.Create(_colony, chaika, () => ClosePopups()), Text.Tr("Чайка «{0}»", Military.Battlefield.ShipTitle(chaika)));
	}

	/// <summary>Показує вікно по центру або (docked) уздовж низу, не виходячи за безпечну зону.</summary>
	private void ShowPopup(Control popup, string hint, bool docked = false)
	{
		ClosePopups(deselect: false);
		_popup = popup;
		_popupHint = hint;
		_root.AddChild(popup);
		// Розмір контейнерів стає відомим лише після розкладки й змінюється (інша будівля в картці) —
		// щоразу ставимо вікно заново, щоб не вилазило за край.
		popup.MinimumSizeChanged += () => Place(popup, docked);
		Callable.From(() => Place(popup, docked)).CallDeferred();
	}

	private void Place(Control popup, bool docked)
	{
		if (!IsInstanceValid(popup))
			return;
		popup.Size = popup.GetCombinedMinimumSize();
		// Герб картуша виступає над рамкою — лишаємо йому місце вгорі.
		const float CrestRoom = 24f;
		var area = _root.Size - new Vector2(0, CrestRoom);
		// Запобіжник: вікно, більше за екран (довгий рецепт, мала висота телефона), зменшуємо, а не обрізаємо.
		float scale = Mathf.Min(1f, Mathf.Min(area.X / popup.Size.X, area.Y / popup.Size.Y));
		popup.Scale = new Vector2(scale, scale);
		var size = popup.Size * scale;
		Vector2 position;
		if (docked)
		{
			// Уздовж низу екрана, як смуга будівництва в референсі: місто над нею видно.
			position = new Vector2((area.X - size.X) / 2, area.Y - size.Y);
		}
		else
		{
			position = (area - size) / 2;
		}
		// На цілий піксель: мініатюри будівель (SubViewport) на дробовому зсуві розмиваються й мерехтять.
		// (безпечна зона сама може стояти на дробовому зсуві — округлюємо положення на екрані).
		var topLeft = position.Clamp(Vector2.Zero, (area - size).Max(Vector2.Zero)) + new Vector2(0, CrestRoom);
		popup.Position = (_root.GlobalPosition + topLeft).Round() - _root.GlobalPosition;
	}

	/// <summary>Тап по порожній землі: хрест дій під пальцем.</summary>
	public void OpenActionMenu(Vector2I tile, Vector2 screenPosition)
	{
		var actions = new List<MenuAction>
		{
			new("build", Text.Tr("Будувати"), () => OpenBuildPicker(tile)),
			new("trade", Text.Tr("Торгівля"), OpenTrade, _colony.CanTrade ? null
				: Text.Tr("Купця немає — приїде близько {0:0}-го дня. Ринок дає торгувати будь-коли", _colony.Merchant.NextArrivalDay)),
			new("book", Text.Tr("Книга"), () => OpenBook(BookPanel.Tab.Goals)),
			new("flag", Text.Tr("Військо"), OpenArmy),
		};
		var terrain = _controls.TerrainInfo(tile);
		var menu = new ActionMenu(actions, () => ClosePopups(), text => Explain(text))
		{
			Info = terrain is { } t ? (t.Icon, t.Short) : null,
		};
		ClosePopups();
		_popup = menu;
		_popupHint = terrain?.Long ?? Text.Tr("Меню дій");
		_advisor.Notify("action_menu");
		_root.AddChild(menu);
		var local = screenPosition - _root.GlobalPosition;
		float half = menu.Size.X / 2;
		var area = _root.Size;
		menu.Position = local.Clamp(new Vector2(half, half), (area - new Vector2(half, half)).Max(new Vector2(half, half))) - new Vector2(half, half);
	}

	/// <summary>
	/// Меню будівництва — смуга карток уздовж низу екрана, як у референсі.
	/// tile — біля якої клітинки з'явиться привид (null — посеред екрана); select — одразу вибрати будівлю (порадниця).
	/// </summary>
	public void OpenBuildPicker(Vector2I? tile, string? select = null)
	{
		var picker = new BuildPicker(_colony, select, def =>
		{
			ClosePopups();
			_controls.StartPlacing(def, tile);
		})
		{
			// На всю ширину безпечної зони; смуга всередині гортається.
			CustomMinimumSize = new Vector2(_root.Size.X, 0),
		};
		ShowPopup(picker, Text.Tr("Будівництво: виберіть будівлю й натисніть ✓"), docked: true);
	}

	private void OpenTrade()
	{
		if (!_colony.CanTrade)
		{
			Explain(Text.Tr("Купця немає — приїде близько {0:0}-го дня", _colony.Merchant.NextArrivalDay));
			return;
		}
		ShowPopup(new TradePanel(_colony, () => ClosePopups()), Text.Tr("Торгівля з купцем"));
	}

	private void OpenPause()
	{
		var panel = new CartouchePanel("menu") { ProcessMode = ProcessModeEnum.Always };
		panel.Ready += () =>
		{
			panel.Content.AddChild(new Label { Text = Text.Tr("Пауза"), ThemeTypeVariation = "Heading", HorizontalAlignment = HorizontalAlignment.Center });
			AddWideButton(panel.Content, Text.Tr("Продовжити"), () => ClosePopups());
			// Музика, порадниця й графіка — на сторінці налаштувань (та сама, що в головному меню).
			AddWideButton(panel.Content, Text.Tr("Налаштування"), OpenSettings);
			AddWideButton(panel.Content, ExitLabel(), _colony.LeaveToMenu);
		};
		ShowPopup(panel, Text.Tr("Пауза"));
		// У мережевій грі пауза одного зупиняє всіх, і так задумано: його копія не рахує такти й не шле наказів, а
		// lockstep решти чекає його ходу. Хто відійшов від телефона, нічого не пропустить.
		GetTree().Paused = true;
	}

	/// <summary>Налаштування з паузи: гра стоїть, «Назад» повертає до паузи.</summary>
	private void OpenSettings()
	{
		ShowPopup(SettingsScreen.Create(OpenPause), Text.Tr("Налаштування"));
		GetTree().Paused = true;
	}

	private static string ExitLabel() =>
		Campaign.GameSession.Instance.IsCampaignMission ? Text.Tr("Вийти на карту України") : Text.Tr("Вийти в головне меню");

	private static Button AddWideButton(Container parent, string text, System.Action onPressed)
	{
		var button = new Button { Text = text, CustomMinimumSize = new Vector2(300, Widgets.ButtonSize), FocusMode = Control.FocusModeEnum.None };
		button.Pressed += onPressed;
		parent.AddChild(button);
		return button;
	}

	/// <summary>Військо: наші загони, сили Корони, коронні будівлі — показати чи напасти.</summary>
	private void OpenArmy() => ShowPopup(new ArmyPanel(_colony, () => ClosePopups()), Text.Tr("Військо"));
}
