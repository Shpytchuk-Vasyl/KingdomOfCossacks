using System;
using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Net;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Мережева гра: керований воїн рушає лише тоді, як виконається наказ із його рухом, — через затримку наказів
/// (0,2–0,6 с, <see cref="Lockstep.Delay"/>). Від натискання до кроку минала б ця затримка, а камера, прикута до воїна,
/// стояла б разом із ним: гравцеві здавалося, що гра висне. Тож на своєму пристрої модель воїна, камера й приціл стоять
/// там, де він буде, коли виконаються вже відіслані накази руху й той, що гравець тягне зараз. Це лише вигляд: рахується
/// так само, як крок симуляції (<see cref="Slid"/>), але над точкою, з запитами до карти, без випадковості й без зміни
/// стану. Кулі влучають у справжнє місце воїна, інші пристрої бачать його як є. Відпустили чи загинув — вигляд вертається
/// на справжнє місце.
/// </summary>
public partial class Unit : Camera.IFollowTarget
{
	/// <summary>Рух, відісланий наказом на хід Turn, що ще не виконався (у порядку ходів).</summary>
	private readonly List<(long Turn, Vector3 Move)> _sentMoves = new();
	/// <summary>Рух, який гравець тягне зараз, — ще не відісланий.</summary>
	private Vector3 _sampledMove;
	private bool _predicting;

	/// <summary>Де видно воїна (камера йде сюди): свій керований у мережевій грі — передбачене місце, інакше — справжнє.</summary>
	public Vector3 FollowPosition => _predicting ? _view.GlobalPosition : GlobalPosition;

	/// <summary>На пристрої власника: рух пішов наказом на хід turn.</summary>
	public void RememberSentMove(long turn, Vector3 move)
	{
		_sentMoves.Add((turn, move));
		StartPredicting();
	}

	/// <summary>На пристрої власника: рух, який гравець тягне цього такту.</summary>
	public void RememberSampledMove(Vector3 move)
	{
		_sampledMove = move;
		StartPredicting();
	}

	private void StartPredicting()
	{
		if (_predicting)
			return;
		_predicting = true;
		// Раніше за камеру: вона в тому самому кадрі бере вже нове місце.
		ProcessPriority = -10;
		SetProcess(true);
	}

	private void StopPredicting()
	{
		_predicting = false;
		_sentMoves.Clear();
		_sampledMove = Vector3.Zero;
		_view.Position = Vector3.Zero;
		SetProcess(false);
	}

	public override void _Process(double delta)
	{
		if (!_predicting)
		{
			SetProcess(false);
			return;
		}
		if (Lockstep.Current is not { } lockstep || !IsPlayerControlled || !IsAlive || Team != Teams.Local)
		{
			StopPredicting();
			return;
		}
		_view.GlobalPosition = Predicted(lockstep);
	}

	/// <summary>
	/// Де воїн буде через (затримка + 1) ходів: решта поточного ходу — з рухом, що діє зараз; далі кожен відісланий хід —
	/// зі своїм рухом (хід без нашого наказу — той самий рух, що й перед ним, як і в симуляції); і стільки тактів, скільки
	/// минуло від початку ходу, — з рухом, який гравець тягне зараз. Разом завжди та сама кількість тактів, тож вигляд іде
	/// рівно, на крок за такт, як тягне гравець.
	/// </summary>
	private Vector3 Predicted(Lockstep lockstep)
	{
		_sentMoves.RemoveAll(m => m.Turn <= lockstep.Turn);
		int perTurn = Lockstep.TicksPerTurn;
		int left = (int)Math.Clamp((lockstep.Turn + 1) * perTurn - lockstep.Tick, 0, perTurn);
		float dt = Sim.Step;
		var move = _netIntent.Move;
		var at = Ghost(GlobalPosition, move, left, dt);
		long next = lockstep.Turn + 1;
		foreach (var (turn, sent) in _sentMoves)
		{
			at = Ghost(at, move, (int)(turn - next) * perTurn, dt);
			move = sent;
			at = Ghost(at, move, perTurn, dt);
			next = turn + 1;
		}
		at = Ghost(at, _sampledMove, perTurn - left, dt);
		// На горбі — вище, як і сам воїн (чайка — на воді).
		return IsNaval ? at : at with { Y = GlobalPosition.Y + _battle.GroundHeight(at) - _battle.GroundHeight(GlobalPosition) };
	}

	private Vector3 Ghost(Vector3 at, Vector3 move, int ticks, float dt)
	{
		if (move.LengthSquared() <= 0.0001f)
			return at;
		for (int i = 0; i < ticks; i++)
		{
			if (Slid(at, move, dt) is not { } next)
				break;
			at = next;
		}
		return at;
	}
}
