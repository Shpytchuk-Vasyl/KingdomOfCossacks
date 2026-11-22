using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Протистояння: хто ще в грі. Місто живе, поки його Ратуша стоїть і досі його; взяти Ратушу суперника — вибити його
/// з гри (Корона, якщо є, — лише перешкода). Перемога — коли з козацьких міст лишилось лише своє; поразка — коли взяли
/// свою Ратушу. Цілі видно в книзі; підсумок — картуш поверх міста, гра на паузі. В автотесті друкує «[протистояння]»
/// і виходить.
/// </summary>
public partial class VersusTracker : CanvasLayer, IGoalTracker
{
	private const float CheckSeconds = 1f;
	private const float BodyWidth = 420f;

	private Colony _colony = null!;
	private readonly List<GoalLine> _goals = new();
	private readonly HashSet<Team> _out = new();
	private RealTimer _check;
	private bool _ended;
	private int _reportedDay;

	public string Title => Text.Tr("Протистояння");
	public string Description => Text.Tr("На карті кілька козацьких міст. Візьміть Ратушу кожного суперника — силою чи словом — і збережіть свою.");
	public IReadOnlyList<GoalLine> Goals => _goals;
	public string? Footer => _colony.Royal is null ? Text.Tr("Корони на карті немає") : Text.Tr("Корона — третя сторона, б'є всіх");

	public void Setup(Colony colony) => _colony = colony;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		_colony.Goals = this;
		Refresh();
	}

	public override void _Process(double delta)
	{
		if (_ended)
			return;
		if (!_check.Tick(delta, CheckSeconds))
			return;
		Refresh();

		var world = _colony.World;
		if (CommandLine.Has("--autotest") && _colony.Day != _reportedDay)
		{
			_reportedDay = _colony.Day;
			foreach (var city in world.Colonies)
			{
				var own = city.Buildings.Where(b => b.Faction == city.Team).GroupBy(b => b.Def.Id).Select(g => $"{g.Key}×{g.Count()}");
				GD.Print($"[протистояння] день {_colony.Day} {city.Team}: настрій {city.Happiness:0}, жителів {city.Townies.Count} (вільних {city.Townies.Count(t => t.IsFree)}), "
					+ $"дерево {city.Stock.Get(ResourceType.Wood)}, камінь {city.Stock.Get(ResourceType.Stone)}, риба {city.Stock.Get(ResourceType.Fish)}, "
					+ $"золото {city.Stock.Get(ResourceType.Gold)}, наука {city.ResearchLevel}, воїнів {city.Battlefield.AllUnits.Count(u => u.Team == city.Team)} "
					+ $"({string.Join(" ", city.Battlefield.AllUnits.Where(u => u.Team == city.Team).GroupBy(u => u.Stats.TypeId).Select(g => $"{g.Key}×{g.Count()}"))}) | {string.Join(" ", own)}");
			}
		}
		foreach (var rival in world.Colonies.Where(c => c != _colony && !c.IsAlive && _out.Add(c.Team)))
		{
			GD.Print($"[протистояння] {rival.Team} вибув на день {_colony.Day}");
			_colony.ShowMessage(Text.Tr("Ратушу суперника взято — його місто вибуло!"), 5f);
		}
		// Своя Ратуша ще не стоїть (гравець ставить її) — рано судити.
		if (_colony.GuildHall is null)
			return;
		// --spectate (автотест): своє місто впало, а гра йде далі — дивимось, як воюють і ростуть штучні суперники.
		if (!_colony.IsAlive && CommandLine.Has("--spectate"))
		{
			if (_out.Add(_colony.Team))
				GD.Print($"[протистояння] {_colony.Team} вибув на день {_colony.Day} (гра йде далі)");
		}
		else if (!_colony.IsAlive)
			Finish(victory: false);
		else if (world.Colonies.All(c => c == _colony || !c.IsAlive))
			Finish(victory: true);
	}

	private void Refresh()
	{
		_goals.Clear();
		foreach (var rival in _colony.World.Colonies.Where(c => c != _colony))
		{
			bool taken = !rival.IsAlive;
			_goals.Add(new GoalLine(Text.Tr("Ратуша суперника ({0})", TeamName(rival.Team)),
				taken ? Text.Tr("взято") : Text.Tr("стоїть"), taken));
		}
	}

	/// <summary>Назва сторони для цілей і підсумку — за кольором прапора.</summary>
	public static string TeamName(Team team) => team switch
	{
		Team.Rival1 => Text.Tr("жовті"),
		Team.Rival2 => Text.Tr("зелені"),
		Team.Rival3 => Text.Tr("фіолетові"),
		Team.Royals => Text.Tr("Корона"),
		_ => Text.Tr("сині"),
	};

	private void Finish(bool victory)
	{
		_ended = true;
		Layer = 10;
		// У мережевій грі пауза зупинила б і всіх інших (вони чекали б наказів цього пристрою) — там гра йде далі.
		if (Net.Lockstep.Current is null)
			GetTree().Paused = true;
		Audio.AudioManager.Play(victory ? Audio.Sound.Fanfare : Audio.Sound.Loss);
		string text = victory
			? Text.Tr("Усі Ратуші суперників узято — край ваш!")
			: Text.Tr("Суперник узяв нашу Ратушу. Місто впало.");
		GD.Print($"[протистояння] {(victory ? "перемога" : "поразка")} на день {_colony.Day}");
		if (CommandLine.Has("--autotest"))
		{
			GetTree().Quit();
			return;
		}
		ShowEndPanel(victory, text);
	}

	private void ShowEndPanel(bool victory, string text)
	{
		var box = UI.CartouchePanel.OpenResult(this, victory);
		box.AddChild(new Label
		{
			Text = text,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Center,
			CustomMinimumSize = new Vector2(BodyWidth, 0),
		});

		// «Грати ще» — лише без мережі (мережева гра починається з лобі).
		if (Net.Lockstep.Current is null)
		{
			var again = new Button { Text = Text.Tr("Грати ще"), CustomMinimumSize = new Vector2(0, UI.Widgets.ButtonSize), FocusMode = Control.FocusModeEnum.None };
			again.Pressed += () =>
			{
				GetTree().Paused = false;
				UI.LoadingScreen.ReloadScene(GetTree());
			};
			box.AddChild(again);
		}
		var menu = new Button { Text = Text.Tr("У головне меню"), CustomMinimumSize = new Vector2(0, UI.Widgets.ButtonSize), FocusMode = Control.FocusModeEnum.None };
		menu.Pressed += _colony.LeaveToMenu;
		box.AddChild(menu);
	}
}
