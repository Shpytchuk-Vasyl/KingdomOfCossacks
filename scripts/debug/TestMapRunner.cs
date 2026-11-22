using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Тестова карта: рахує перевірки (їх показує книга й значок у кутку, як цілі місії). Після Days днів оцінює їх.
/// З --autotest грає сама (×3, автоатака, якщо задано), друкує «[тест-карта] id: пройшло / впало»
/// і виходить з кодом 0 / 1 — це читає tools/check.ps1. Без --autotest гра триває далі.
/// </summary>
public partial class TestMapRunner : Node, IGoalTracker
{
	private const float CheckInterval = 0.5f;
	private const float AttackInterval = 2f;

	private Colony _colony = null!;
	private TestMapDef _map = null!;
	private List<GoalLine> _goals = new();
	private string _status = "";
	private bool _auto;
	private bool _evaluated;
	private RealTimer _checkTimer;
	private float _attackTimer;
	private int _reportedDay;

	public string Title => $"Тестова карта: {_map.Name}";
	public string Description => _map.Description;
	public IReadOnlyList<GoalLine> Goals => _goals;
	public string? Footer => _status;

	public void Setup(Colony colony, TestMapDef map)
	{
		_colony = colony;
		_map = map;
	}

	public override void _Ready()
	{
		_auto = CommandLine.Has("--autotest");
		if (_auto)
			_colony.SetSpeed(3);
		_colony.Goals = this;
	}

	public override void _Process(double delta)
	{
		// Сама воює лише в автотесті; вручну гравець посилає загін сам.
		if (_auto && _map.AutoAttack)
		{
			_attackTimer -= (float)delta;
			if (_attackTimer <= 0)
			{
				_attackTimer = AttackInterval;
				AutoCommander.TryAttack(_colony, minSquad: 1);
			}
		}

		// Щодня в автотесті — настрій, їжа й що його рухало: порівнювати баланс їжі між картами.
		if (_auto && _colony.Day != _reportedDay)
		{
			_reportedDay = _colony.Day;
			var mood = _colony.Mood.LastDay(_colony.DayFraction);
			string food = string.Join(" ", new[] { ResourceType.Fish, ResourceType.Meat, ResourceType.Bread }.Select(r => $"{r}={_colony.Stock.Get(r)}"));
			GD.Print($"[тест-карта] {_map.Id} день {_colony.Day}: настрій {_colony.Happiness:0}, {food}, жителів {_colony.Townies.Count}, "
				+ $"бунт {_colony.Townies.Count(t => t.IsStriking)} | {string.Join(" ", mood.Select(kv => $"{kv.Key}={kv.Value:+0;-0}"))}");
		}

		if (!_checkTimer.Tick(delta, CheckInterval))
			return;

		var results = _map.Checks.Select(c => (Check: c, Result: c.Evaluate(_colony))).ToList();
		bool timeUp = _colony.Day > _map.Days;
		_status = !timeUp ? $"Перевірка після дня {_map.Days} (зараз день {_colony.Day})"
			: results.All(r => r.Result.Done) ? "ПРОЙШЛО" : "ВПАЛО";
		_goals = results.Select(r => new GoalLine(r.Check.Describe(_colony.Balance), r.Result.Progress, r.Result.Done)).ToList();

		if (!timeUp || _evaluated)
			return;
		_evaluated = true;

		bool passed = results.All(r => r.Result.Done);
		string details = string.Join("; ", results.Select(r =>
			$"{(r.Result.Done ? "" : "НІ: ")}{r.Check.Describe(_colony.Balance)} {r.Result.Progress}"));
		// Скільки воїнів лишилось — щоб бачити, чи результат бою не змінився після правок.
		var units = _colony.Battlefield.AllUnits.ToList();
		int ours = units.Count(u => u.Team == Battle.Team.Cossacks), royals = units.Count - ours;
		GD.Print($"[тест-карта] {_map.Id}: {(passed ? "пройшло" : "впало")} — {details} (воїнів: наших {ours}, королівських {royals})");
		if (_auto)
			GetTree().Quit(passed ? 0 : 1);
	}
}
