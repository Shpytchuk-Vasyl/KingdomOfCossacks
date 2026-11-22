using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Знімки екрана для перевірки графіки (лише з вікном, не --headless). Запуск:
/// godot res://scenes/game.tscn -- --autotest --screenshot=C:/шлях/кадр --screenshot-after=25
/// Через вказану кількість секунд реального часу знімає місто й королівський табір у два PNG і виходить.
/// З --screenshot-overview — один кадр усієї карти згори, північ угорі, без інтерфейсу й серпанку (файл _map.png),
/// напр. для огляду карт місій:
/// godot res://scenes/game.tscn -- --mission=sich --screenshot=C:/шлях/sich --screenshot-overview --screenshot-after=3
/// З --screenshot-buildings=bakery,well — кожна з цих будівель зблизька (де стоять жителі), файли _bakery.png…;
/// --screenshot-speed=3 — гра швидше, щоб працівники встигли дійти:
/// godot res://scenes/game.tscn -- --testmap=chains --screenshot=C:/шлях/work --screenshot-buildings=bakery,well --screenshot-after=20 --screenshot-speed=3
/// З --screenshot-follow=chaika — камера йде за першим нашим воїном цього типу; щойно чайка почне ставати носом до берега
/// (інші типи — одразу після --screenshot-after), знімає --screenshot-count кадрів (12) через --screenshot-every с (0,8),
/// файли _follow_00.png…: так видно висадку й посадку сходнями:
/// godot res://scenes/game.tscn -- --autotest --testmap=transport --screenshot=C:/шлях/land --screenshot-follow=chaika --screenshot-distance=9
/// --screenshot-follow=gangway — за першою після --screenshot-after чайкою, сходнями якої хтось іде (висадка чи посадка).
/// </summary>
public partial class ScreenshotTaker : Node
{
	private Colony _colony = null!;
	private string _basePath = "";
	private float _distance = 24f;
	private float _after = 20f;
	private float _time;
	private int _shot;
	private bool _overview;
	private string[] _closeups = System.Array.Empty<string>();
	private string? _follow;
	private float _every = 0.8f;
	private int _count = 12;
	private float _followStarted = -1f;
	private Unit? _followed;

	public static bool IsRequested() => CommandLine.Value("--screenshot") is not null;

	public void Setup(Colony colony)
	{
		_colony = colony;
		_basePath = CommandLine.Value("--screenshot") ?? "";
		if (CommandLine.Value("--screenshot-after") is { } after)
			_after = float.Parse(after, System.Globalization.CultureInfo.InvariantCulture);
		if (CommandLine.Value("--screenshot-distance") is { } distance)
			_distance = float.Parse(distance, System.Globalization.CultureInfo.InvariantCulture);
		_overview = CommandLine.Has("--screenshot-overview");
		_closeups = (CommandLine.Value("--screenshot-buildings") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries);
		if (_closeups.Length > 0 && CommandLine.Value("--screenshot-distance") is null)
			_distance = 3f;
		if (CommandLine.Value("--screenshot-speed") is { } speed)
			_colony.SetSpeed(int.Parse(speed, System.Globalization.CultureInfo.InvariantCulture));
		if (_overview && CommandLine.Value("--screenshot-distance") is null)
			_distance = 70f;
		_follow = CommandLine.Value("--screenshot-follow");
		if (CommandLine.Value("--screenshot-every") is { } every)
			_every = float.Parse(every, System.Globalization.CultureInfo.InvariantCulture);
		if (CommandLine.Value("--screenshot-count") is { } count)
			_count = int.Parse(count, System.Globalization.CultureInfo.InvariantCulture);
		if (_follow is not null && CommandLine.Value("--screenshot-distance") is null)
			_distance = 9f;
	}

	public override void _Process(double delta)
	{
		// Реальний час: швидкість гри (×3 в автотесті) на таймер не впливає.
		_time += RealTimer.Seconds(delta);
		var camera = _colony.Camera;
		if (_overview)
		{
			Overview(camera);
			return;
		}
		if (_closeups.Length > 0)
		{
			Closeups(camera);
			return;
		}
		if (_follow is not null)
		{
			Follow(camera);
			return;
		}
		switch (_shot)
		{
			case 0 when _time > _after:
				if (_colony.GuildHall is { } hall)
					camera.Target = hall.GlobalPosition;
				camera.Distance = _distance;
				_shot++;
				_time = _after;
				break;
			case 1 when _time > _after + 1.5f:
				Save("town");
				var camp = _colony.Buildings.FirstOrDefault(b => b.Faction == Team.Royals && b.LevelDef.Garrison > 0)
					?? _colony.Buildings.FirstOrDefault(b => b.Faction == Team.Royals);
				if (camp is not null)
					camera.Target = camp.GlobalPosition;
				camera.Distance = _distance + 2f;
				_shot++;
				break;
			case 2 when _time > _after + 3f:
				Save("camp");
				GetTree().Quit();
				_shot++;
				break;
		}
	}

	/// <summary>Уся карта: камера над центром, круто згори, без меж наближення; інтерфейс і серпанок сховано.</summary>
	private void Overview(Camera.StrategyCamera camera)
	{
		switch (_shot)
		{
			case 0 when _time > _after:
				camera.Target = Vector3.Zero;
				camera.PitchDegrees = 70f;
				camera.YawDegrees = 0f;
				camera.Far = Mathf.Max(camera.Far, _distance * 3f);
				camera.Distance = _distance;
				foreach (var layer in GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).OfType<CanvasLayer>())
					layer.Visible = false;
				foreach (var world in GetTree().Root.FindChildren("*", nameof(WorldEnvironment), true, false).OfType<WorldEnvironment>())
					world.Environment.FogEnabled = false;
				_shot++;
				_time = _after;
				break;
			case 1 when _time > _after + 2f:
				Save("map");
				GetTree().Quit();
				_shot++;
				break;
		}
	}

	/// <summary>Кожна будівля з --screenshot-buildings зблизька, без інтерфейсу; гра йде далі, поки камера переїжджає.</summary>
	private void Closeups(Camera.StrategyCamera camera)
	{
		const float Step = 2.5f;
		if (_time <= _after)
			return;
		int index = (int)((_time - _after) / Step);
		if (index == _shot)
		{
			if (_shot > 0)
				Save(_closeups[_shot - 1]);
			if (_shot >= _closeups.Length)
			{
				GetTree().Quit();
				_shot++;
				return;
			}
			if (_shot == 0)
			{
				foreach (var layer in GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).OfType<CanvasLayer>())
					layer.Visible = false;
				camera.PitchDegrees = 40f;
			}
			var building = _colony.Buildings.FirstOrDefault(b => b.Def.Id == _closeups[_shot]);
			if (building is not null)
				camera.Target = building.GlobalPosition;
			else
				GD.Print($"[screenshot] будівлі {_closeups[_shot]} немає");
			camera.Distance = _distance;
			_shot++;
		}
	}

	/// <summary>Камера за воїном типу _follow; серія кадрів — коли чайка стає біля берега (інші — після _after).</summary>
	private void Follow(Camera.StrategyCamera camera)
	{
		if (_follow == "gangway" && _followed is null && _time <= _after)
			return;
		var unit = _follow == "gangway"
			? _followed is { } followed && IsInstanceValid(followed) && followed.IsAlive ? followed : _followed = _colony.Battlefield.GangwayChaika()
			: _colony.Battlefield.Units.FirstOrDefault(u => u.Team == Team.Cossacks && u.Stats.TypeId == _follow);
		if (unit is null)
		{
			if (_time > _after + 600f)
				GetTree().Quit();
			return;
		}
		camera.Target = unit.GlobalPosition;
		camera.Distance = _distance;
		// --screenshot-control: щойно воїн у бою — під керування (з --first-person — очима), і серія починається.
		if (CommandLine.Has("--screenshot-control") && _followStarted < 0f)
		{
			if (unit.Fight is null || _time <= _after)
				return;
			if (!unit.IsPlayerControlled)
				_colony.Battlefield.LocalControl.TakeControlForTest(unit, CommandLine.Has("--first-person"));
			_followStarted = _time;
			return;
		}
		if (_followStarted < 0f)
		{
			// Чайка — коли стає біля берега; воїн з умінням — коли вмикає його (морок характерника); решта — після _after.
			if (_follow == "gangway" || (unit.IsNaval ? unit.Berthing : unit.HasAbility ? unit.IsHidden : true) && _time > _after)
				_followStarted = _time;
			return;
		}
		int index = (int)((_time - _followStarted) / _every);
		if (index < _shot)
			return;
		if (_shot >= _count)
		{
			GetTree().Quit();
			return;
		}
		Save($"follow_{_shot:00}");
		_shot++;
	}

	private void Save(string name)
	{
		string path = $"{_basePath}_{name}.png";
		var error = GetViewport().GetTexture().GetImage().SavePng(path);
		GD.Print($"[screenshot] {path}: {error}");
	}
}
