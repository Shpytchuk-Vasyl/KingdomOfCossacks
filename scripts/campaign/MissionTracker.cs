using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Місія кампанії: рахує цілі (їх показує книга й значок у кутку), стежить за перемогою (усі цілі виконано)
/// і поразкою (втрачено Ратушу або вийшов час), записує результат у кампанію.
/// Працює й на паузі, бо після кінця місії гра зупиняється.
/// </summary>
public partial class MissionTracker : CanvasLayer, IGoalTracker
{
	/// <summary>Місію виграно (victory) чи програно; гра вже на паузі, результат записано в кампанію.</summary>
	[Signal] public delegate void MissionFinishedEventHandler(bool victory);

	private const float CheckInterval = 0.5f;
	/// <summary>Значення прапорця --finish= для знімка панелі перемоги (будь-яке інше — поразка).</summary>
	private const string FinishVictory = "victory";
	private const float BodyWidth = 520f;
	/// <summary>Скільки висоти екрана забирають заголовок, герб і відступи панелі підсумку (без репліки порадниці й кнопок).</summary>
	private const float PanelChromeHeight = 176f;
	/// <summary>Груба оцінка висоти тексту: рядок шрифту й скільки знаків уміщається в рядок на ширині BodyWidth.</summary>
	private const float LineHeight = 24f;
	private const int CharsPerLine = 55;

	private Colony _colony = null!;
	private RegionDef _region = null!;
	private List<GoalLine> _goals = new();
	private RealTimer _checkTimer;
	private bool _ended;

	public string Title => $"{_region.Name} · {_region.Year}";
	public string Description => _region.Briefing;
	public IReadOnlyList<GoalLine> Goals => _goals;
	public string? Footer => _region.Mission.TimeLimitDays > 0 ? Text.Tr("Час: день {0} з {1}", _colony.Day, _region.Mission.TimeLimitDays) : null;

	public void Setup(Colony colony, RegionDef region)
	{
		_colony = colony;
		_region = region;
	}

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		Layer = 2;


		_colony.Goals = this;
		UpdateGoals();

	}

	public override void _Process(double delta)
	{
		if (_ended)
			return;

		if (!_checkTimer.Tick(delta, CheckInterval))
			return;

		bool allDone = UpdateGoals();
		var mission = _region.Mission;
		// Для знімків панелі підсумку: --mission=sich --finish=victory|defeat (прогрес з --mission не зберігається).
		if (CommandLine.Value("--finish") is { } finish && _colony.Day >= 1 && Time.GetTicksMsec() > 2000)
		{
			Finish(finish == FinishVictory, GuildHallLost());
			return;
		}
		if (_colony.GuildHall is { } hall && hall.Faction != _colony.Team)
			Finish(victory: false, GuildHallLost());
		else if (mission.TimeLimitDays > 0 && _colony.Day > mission.TimeLimitDays && !allDone)
			Finish(victory: false, Join(" ", Text.TrN("Минув {0} день, а наказу гетьмана не виконано.", "Минуло {0} дні, а наказу гетьмана не виконано.", mission.TimeLimitDays), _region.Defeat));
		else if (allDone && _colony.GuildHall is not null)
			Finish(victory: true, "");
	}

	private static string GuildHallLost() => Text.Tr("Коронне військо взяло Ратушу. Сотня відступає — але гетьман кличе знову.");

	/// <summary>Склеює непорожні частини.</summary>
	private static string Join(string separator, params string[] parts) => string.Join(separator, parts.Where(p => p != ""));

	private static float EstimateHeight(string text) =>
		text.Split('\n').Sum(line => Mathf.Max(1, Mathf.CeilToInt(line.Length / (float)CharsPerLine))) * LineHeight;

	/// <summary>Оновлює список цілей; повертає true, якщо всі виконано.</summary>
	private bool UpdateGoals()
	{
		var mission = _region.Mission;
		bool allDone = true;
		_goals = mission.Goals.Select(goal =>
		{
			var (done, progress) = goal.Evaluate(_colony);
			allDone &= done;
			return new GoalLine(goal.Describe(_colony.Balance), progress, done);
		}).ToList();
		return allDone;
	}

	private void Finish(bool victory, string reason)
	{
		_ended = true;
		// Підсумок місії — поверх усього інтерфейсу міста.
		Layer = 10;
		GetTree().Paused = true;
		Audio.AudioManager.Play(victory ? Audio.Sound.Fanfare : Audio.Sound.Loss);

		// На панелі — лише сюжет: що сталося, епілог у фіналі й репліка порадниці — після перемоги
		// її слово про цю місію, у фіналі ще й прощальне. Монета долі й резерв козаків теж діють, але пишуться лише в лог.
		string text, advisor = "", outcome = "";
		if (victory)
		{
			var state = GameSession.Instance.State!;
			var campaign = GameSession.Instance.Campaign!;
			int survivors = _colony.Battlefield.AllUnits.Count(u => u.Team == _colony.Team && u.Stats.TypeId == UnitIds.Cossack);
			string fate = state.RecordVictory(_region, campaign, _colony.ResearchLevel, _colony.ResearchPoints, survivors);
			outcome = $" {fate} Резерв: {state.Reserve}.";
			bool finished = state.IsFinished(campaign);
			string final = finished ? Text.Tr("\n\n{0} Кампанію завершено.\n\n{1}", campaign.Epilogue.Heading, campaign.Epilogue.Text) : "";
			text = Text.Tr("Регіон «{0}» звільнено.", _region.Name) + final;
			advisor = finished ? Join("\n", _region.Outro, campaign.Epilogue.Farewell) : _region.Outro;
		}
		else
		{
			text = reason;
		}

		GD.Print($"[місія] {_region.Id}: {(victory ? "перемога" : "поразка")} на день {_colony.Day}. {(victory ? "Перемога! " : "Поразка. ")}{text.Replace("\n", " ")}{outcome}");
		if (advisor != "")
			GD.Print($"[порадниця] {advisor.Replace("\n", " ")}");
		EmitSignal(SignalName.MissionFinished, victory);
		if (CommandLine.Has("--autotest"))
		{
			GetTree().Quit();
			return;
		}

		ShowEndPanel(text, victory, advisor);
	}

	/// <summary>Підсумок місії: картуш із гербом (прапор — перемога, корона — поразка), що сталося, слово порадниці й куди далі.</summary>
	private void ShowEndPanel(string text, bool victory, string advisor)
	{
		var box = UI.CartouchePanel.OpenResult(this, victory);
		var body = new Label
		{
			Text = text,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center,
			CustomMinimumSize = new Vector2(BodyWidth, 0),
		};
		// Довгий текст (фінал кампанії з епілогом) на телефоні не вміщається — гортається, решта панелі лишається на екрані.
		float chrome = PanelChromeHeight + (advisor == "" ? 0 : EstimateHeight(advisor) + 8) + (victory ? 1 : 2) * (UI.Widgets.ButtonSize + 12);
		float available = GetViewport().GetVisibleRect().Size.Y - chrome;
		if (EstimateHeight(text) > available)
		{
			var scroll = new ScrollContainer
			{
				CustomMinimumSize = new Vector2(BodyWidth + 16, Mathf.Max(available, 100)),
				HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			};
			body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
			scroll.AddChild(body);
			box.AddChild(scroll);
		}
		else
		{
			box.AddChild(body);
		}
		if (advisor != "")
		{
			var quote = new Label
			{
				Text = Text.Tr("{0}: «{1}»", UI.AdvisorDef.Load().Name, advisor),
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				HorizontalAlignment = HorizontalAlignment.Center,
				CustomMinimumSize = new Vector2(BodyWidth, 0),
			};
			quote.AddThemeFontSizeOverride("font_size", 15);
			quote.AddThemeColorOverride("font_color", UI.Widgets.Gold);
			box.AddChild(quote);
		}

		if (!victory)
		{
			var retry = new Button { Text = Text.Tr("Спробувати ще раз"), CustomMinimumSize = new Vector2(0, UI.Widgets.ButtonSize), FocusMode = Control.FocusModeEnum.None };
			retry.Pressed += () =>
			{
				GetTree().Paused = false;
				UI.LoadingScreen.ReloadScene(GetTree());
			};
			box.AddChild(retry);
		}

		var toMap = new Button { Text = Text.Tr("До карти України"), CustomMinimumSize = new Vector2(0, UI.Widgets.ButtonSize), FocusMode = Control.FocusModeEnum.None };
		toMap.Pressed += _colony.LeaveToMenu;
		box.AddChild(toMap);
	}
}
