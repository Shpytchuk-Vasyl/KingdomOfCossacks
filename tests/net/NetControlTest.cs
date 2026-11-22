using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Net;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Керований воїн у мережевій грі. Бій вибирає пари однаково на кожному пристрої — і там, де воїна веде гравець цього
/// пристрою, і там, де його веде інший (бій брав «свого» керованого, і копії гри розходились, щойно хтось брав воїна).
/// Свій керований видно там, де він буде після відісланих наказів руху, а симуляцію це не чіпає.
/// Гра йде через lockstep, і «мережа» пропускає ходи лише до заданого: так дії й контрольні суми — на тому самому такті
/// незалежно від того, скільки кадрів устиг тест.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class NetControlTest
{
	[After]
	public void Cleanup()
	{
		Lockstep.Current = null;
		Lockstep.InputProvider = null;
		Teams.Local = Team.Cossacks;
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 240000)]
	public async Task FightIsTheSameOnEveryDevice()
	{
		uint own = await FightHash(remote: false);
		uint other = await FightHash(remote: true);
		AssertThat(other).IsEqual(own);
	}

	[TestCase(Timeout = 120000)]
	public async Task OwnControlledShowsWhereItWillBe()
	{
		var (runner, colony, gate) = await Start();
		using var _ = runner;
		var battlefield = colony.Battlefield;
		var cossack = battlefield.Units.First(u => u.Team == colony.Team && u.Stats.TypeId == UnitIds.Cossack);
		battlefield.ApplyControl(cossack, true);
		AssertThat(battlefield.LocalControl.Controlled).IsEqual(cossack);

		// Гра стоїть на початку ходу: рух уже пішов наказами на два наступні ходи, а симуляція ще не рушила.
		var lockstep = Lockstep.Current!;
		var east = new Vector3(1, 0, 0);
		cossack.RememberSentMove(lockstep.Turn + 1, east);
		cossack.RememberSentMove(lockstep.Turn + 2, east);
		uint hash = colony.World.StateHash();
		var at = cossack.GlobalPosition;
		await runner.Seconds(0.2);
		AssertThat(lockstep.Turn).IsEqual(gate.Open - 1);
		AssertThat(cossack.GlobalPosition).IsEqual(at);
		AssertThat(colony.World.StateHash()).IsEqual(hash);
		// Два ходи по 6 тактів на схід: 12 × 2,3 м/с × 1/60 с ≈ 0,46 м попереду.
		float ahead = cossack.FollowPosition.X - at.X;
		AssertThat(ahead).IsBetween(0.3f, 0.6f);

		battlefield.ApplyControl(cossack, false);
		await runner.Seconds(0.1);
		AssertThat(cossack.FollowPosition).IsEqual(cossack.GlobalPosition);
	}

	/// <summary>Бій за заставу: на ході 20 — напад, на ході 40 — воїн під керуванням, на ході 100 — сума стану.</summary>
	private static async Task<uint> FightHash(bool remote)
	{
		var (runner, colony, gate) = await Start();
		using var _ = runner;
		var battlefield = colony.Battlefield;
		var camp = colony.Buildings.First(b => b.Faction == Team.Royals && b.Def.Id == BuildingIds.RoyalBarracks);
		battlefield.Attack(camp, colony.Team, battlefield.Units.Where(u => u.Team == colony.Team && u.IsWarrior && !u.IsNaval).ToList());
		await gate.RunTo(runner, 40);

		var fight = battlefield.FightOf(colony.Team)!;
		var fighter = fight.All.Where(u => u.Team == colony.Team && u.IsWarrior && !u.IsNaval)
			.MinBy(u => u.GlobalPosition.DistanceSquaredTo(camp.GlobalPosition))!;
		// Наказ «узяти воїна» виконується на кожному пристрої; «свій» він лише там, де Teams.Local — його сторона.
		if (remote)
			Teams.Local = Team.Royals;
		battlefield.ApplyControl(fighter, true);
		Teams.Local = Team.Cossacks;
		AssertThat(battlefield.LocalControl.Controlled).IsEqual(remote ? null : fighter);

		await gate.RunTo(runner, 100);
		return colony.World.StateHash();
	}

	private static async Task<(ISceneRunner Runner, Colony Colony, GatedTransport Gate)> Start()
	{
		var gate = new GatedTransport();
		Lockstep.Current = gate.Lockstep = new Lockstep(gate, isHost: true, players: 1);
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("field_battle"));
		var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		// Без вводу з клавіатури й миші: інакше керований на одному «пристрої» крутився б за курсором.
		Lockstep.InputProvider = null;
		await gate.RunTo(runner, 20);
		return (runner, colony, gate);
	}

	/// <summary>«Мережа» з одного гравця, що пропускає ходи лише до <see cref="Open"/> (не включно).</summary>
	private sealed class GatedTransport : ILockstepTransport
	{
		private readonly Dictionary<long, Godot.Collections.Array> _held = new();

		public Lockstep Lockstep { get; set; } = null!;
		public long Open { get; private set; }

		public void Submit(long turn, Godot.Collections.Array commands, long hashTurn, uint hash)
		{
			if (Lockstep.Collect(0, turn, commands, hashTurn, hash) is { } bundle)
				_held[turn] = bundle;
		}

		public void Poll()
		{
			foreach (long turn in _held.Keys.Where(t => t < Open).ToList())
			{
				Lockstep.ReceiveBundle(turn, _held[turn], 0);
				_held.Remove(turn);
			}
		}

		/// <summary>Пускає гру до ходу turn і чекає, поки вона там стане (виконано хід turn − 1).</summary>
		public async Task RunTo(ISceneRunner runner, long turn)
		{
			Open = turn;
			for (int frame = 0; frame < 3000 && Lockstep.Turn < turn - 1; frame++)
				await runner.AwaitIdleFrame();
			// Хід turn − 1 виконано — дотягнути до його останнього такту (далі гра стоїть, чекаючи ходу turn).
			for (int frame = 0; frame < 100 && Lockstep.Tick < turn * Lockstep.TicksPerTurn; frame++)
				await runner.AwaitIdleFrame();
			AssertThat(Lockstep.Turn).IsEqual(turn - 1);
			AssertThat(Lockstep.Tick).IsEqual(turn * Lockstep.TicksPerTurn);
		}
	}
}
