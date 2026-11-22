using System.Linq;
using Godot;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Кути екрана: день і погода, гість-купець, цілі; настрій, без роботи, без даху, жителі; швидкість і меню.
/// </summary>
public partial class EconomyHud
{
	private void BuildTopLeft()
	{
		var row = Widgets.Row(8);
		_root.AddChild(row);
		row.Position = Vector2.Zero;

		var dayPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		row.AddChild(dayPanel);
		var dayRow = Widgets.Row(4);
		dayPanel.AddChild(dayRow);
		dayRow.AddChild(Icons.Make("day", 24, Widgets.Gold));
		_day = new Label();
		_day.AddThemeFontSizeOverride("font_size", 20);
		dayRow.AddChild(_day);

		_weather = Icons.Make("sun", CornerIcon);
		row.AddChild(_weather);

		_merchant = Widgets.IconButton("trade", "", OpenTrade, 44);
		_merchant.TooltipText = Text.Tr("Купець у місті — торгувати");
		row.AddChild(_merchant);

		// Цілі місії чи тестової карти — маленька кнопка, як журнал у референсі; повний список — у книзі.
		_goals = new Button { Icon = Icons.Get("book"), ExpandIcon = false, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 44) };
		_goals.AddThemeConstantOverride("icon_max_width", 26);
		_goals.Pressed += () => OpenBook(BookPanel.Tab.Goals);
		row.AddChild(_goals);
	}

	/// <summary>Книга міста на потрібній вкладці.</summary>
	private void OpenBook(BookPanel.Tab tab)
	{
		ShowPopup(new BookPanel(_colony, tab), Text.Tr("Книга міста"));
		_advisor.Notify("book");
	}

	private void BuildTopRight()
	{
		// Настрій, бездіяльні, безхатні, населення — тап відкриває книгу з поясненням.
		var button = new Button { FocusMode = Control.FocusModeEnum.None, Flat = false };
		_root.AddChild(button);
		button.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
		button.GrowHorizontal = Control.GrowDirection.Begin;
		button.Pressed += () => OpenBook(BookPanel.Tab.Mood);

		var row = Widgets.Row(6);
		button.AddChild(row);
		row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		row.OffsetLeft = 10;
		row.OffsetRight = -10;

		_mood = Icons.Make("happiness", CornerIcon);
		row.AddChild(_mood);
		_moodValue = new Label();
		row.AddChild(_moodValue);

		_homeless = Widgets.Row(2);
		_homeless.AddChild(Icons.Make("house", 26, Widgets.Lacking));
		_homelessValue = new Label();
		_homeless.AddChild(_homelessValue);
		row.AddChild(_homeless);

		_idle = Widgets.Row(2);
		_idle.AddChild(Icons.Make("sleep", 26));
		_idleValue = new Label();
		_idle.AddChild(_idleValue);
		row.AddChild(_idle);

		row.AddChild(Icons.Make("townies", 28));
		_population = new Label();
		_population.AddThemeFontSizeOverride("font_size", 20);
		row.AddChild(_population);

		_status = button;
		_statusRow = row;
	}

	private void BuildBottom()
	{
		_bottomCorners = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		_root.AddChild(_bottomCorners);
		_bottomCorners.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

		_speed = Widgets.IconButton("speed", "1×", CycleSpeed);
		_bottomCorners.AddChild(_speed);
		_speed.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
		_speed.GrowVertical = Control.GrowDirection.Begin;

		// Порадниця — над кнопкою швидкості.
		_advisor = new Advisor(_colony, id => OpenBuildPicker(null, id));
		_bottomCorners.AddChild(_advisor);
		_advisor.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft);
		_advisor.GrowVertical = Control.GrowDirection.Begin;
		_advisor.OffsetBottom = -(Widgets.ButtonSize + 26);

		var menu = Widgets.IconButton("menu", "", OpenPause);
		_bottomCorners.AddChild(menu);
		menu.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
		menu.GrowHorizontal = Control.GrowDirection.Begin;
		menu.GrowVertical = Control.GrowDirection.Begin;

		// Смужка-підказка: що вибрано / що робити далі / чому не можна.
		// Поки ставимо будівлю: ✓ — поставити там, де привид, ✗ — передумати.
		_hintBar = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		_bottomCorners.AddChild(_hintBar);
		_hintBar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom);
		_hintBar.GrowHorizontal = Control.GrowDirection.Both;
		_hintBar.GrowVertical = Control.GrowDirection.Begin;
		var hintRow = Widgets.Row(10);
		hintRow.MouseFilter = Control.MouseFilterEnum.Pass;
		_hintBar.AddChild(hintRow);
		_hint = new Label { VerticalAlignment = VerticalAlignment.Center };
		_hint.AddThemeFontSizeOverride("font_size", 17);
		hintRow.AddChild(_hint);
		// Під час бою своїх: глянути на бій і взяти найближчого воїна, а не ловити пальцем цятку.
		_hintShowFight = HintButton(Text.Tr("Показати бій"), ShowFight);
		hintRow.AddChild(_hintShowFight);
		_hintControl = HintButton(Text.Tr("Керувати"), ControlInFight);
		hintRow.AddChild(_hintControl);
		_hintCancel = Widgets.IconButton("close", "", _controls.CancelPlacing, 48);
		hintRow.AddChild(_hintCancel);
		_hintConfirm = Widgets.IconButton("confirm", "", ConfirmPlacing);
		hintRow.AddChild(_hintConfirm);
	}

	/// <summary>Кнопка смужки-підказки з підписом, на висоту смужки.</summary>
	private static Button HintButton(string caption, System.Action onPressed)
	{
		var button = new Button
		{
			Text = caption,
			CustomMinimumSize = new Vector2(0, 48),
			FocusMode = Control.FocusModeEnum.None,
			Visible = false,
		};
		button.AddThemeFontSizeOverride("font_size", 17);
		button.Pressed += onPressed;
		return button;
	}

	private void UpdateCorners()
	{
		_day.Text = _colony.Day.ToString(System.Globalization.CultureInfo.CurrentCulture);
		_weather.Texture = Icons.Get(_colony.Weather switch
		{
			Weather.Rain => "rain",
			Weather.Storm => "storm",
			_ => "sun",
		});
		_merchant.Visible = _colony.Merchant.IsPresent;
		if (_colony.Goals is { } goals)
			_goals.Text = Text.Tr("Цілі {0}/{1}", goals.Goals.Count(g => g.Done), goals.Goals.Count);
		_goals.Visible = _colony.Goals is not null;

		float happiness = _colony.Happiness;
		_mood.SelfModulate = happiness >= 70 ? new Color(0.55f, 0.95f, 0.45f)
			: happiness >= 50 ? new Color(1f, 0.85f, 0.3f)
			: Widgets.Lacking;
		_moodValue.Text = Mathf.RoundToInt(happiness).ToString(System.Globalization.CultureInfo.CurrentCulture);

		var townies = _colony.Townies;
		int idle = townies.Count(t => t.IsFree);
		int homeless = townies.Count(t => t.Home is null);
		_idle.Visible = idle > 0;
		_idleValue.Text = idle.ToString(System.Globalization.CultureInfo.CurrentCulture);
		_homeless.Visible = homeless > 0;
		_homelessValue.Text = homeless.ToString(System.Globalization.CultureInfo.CurrentCulture);
		_population.Text = townies.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
		// Ширина кнопки — за вмістом (значки бездіяльних і безхатніх з'являються й зникають).
		_status.CustomMinimumSize = new Vector2(_statusRow.GetCombinedMinimumSize().X + 20, 48);
		_speed.Text = $"{_colony.Speed}×";
	}

	private void CycleSpeed() => _colony.SetSpeed(_colony.Speed % 3 + 1);
}
