using System.Collections.Generic;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Net;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Мережева гра: кожен наказ проходить мережею (масив Godot) і повертається тим самим; хост збирає накази ходу
/// від усіх гравців у порядку місць, не чекає того, хто вийшов, і помічає різні контрольні суми — навіть коли затримки
/// гравців різні; затримка наказів росте й спадає разом із мережею, не пропускаючи й не повторюючи ходів; після гри
/// такти не лишаються «стоячими».
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class NetCommandTest
{
	[TestCase]
	public void CommandsSurviveTheWire()
	{
		var commands = new GameCommand[]
		{
			new PlaceCommand(Team.Rival1, "settlement", new Vector2I(3, 4)),
			new UpgradeCommand(Team.Cossacks, new Vector2I(5, 6)),
			new DemolishCommand(Team.Rival2, new Vector2I(7, 8)),
			new WorkerCommand(Team.Cossacks, new Vector2I(1, 2), Add: false),
			new ChoiceCommand(Team.Rival3, new Vector2I(9, 9), 2),
			new TradeCommand(Team.Cossacks, ResourceType.Mead, Buy: true),
			new SpeedCommand(Team.Rival1, 3),
			new SeatCommand(Team.Cossacks, 42, "kobzar", Seat: true),
			new UnseatAllCommand(Team.Cossacks, 43),
			new LandCommand(Team.Rival1, 44),
			new AbilityCommand(Team.Cossacks, 45),
			new ControlCommand(Team.Rival2, 46, Take: true),
			new ControlInputCommand(Team.Cossacks, 47, new Vector2(0.5f, -1f), new Vector2(3f, 4f), Fire: true, Aiming: false),
		};
		foreach (var command in commands)
			AssertThat(GameCommand.FromVariant(command.ToVariant())).IsEqual(command);

		var dispatch = new DispatchCommand(Team.Cossacks, new Vector2I(10, 11), new[] { ("cossack", 3), ("gunner", 1) }, new long[] { 5, 6 });
		var back = (DispatchCommand)GameCommand.FromVariant(dispatch.ToVariant());
		AssertThat(back.Target).IsEqual(dispatch.Target);
		AssertThat(back.Counts).ContainsExactly(("cossack", 3), ("gunner", 1));
		AssertThat(back.Chaikas).IsEqual(dispatch.Chaikas);
	}

	private sealed class NullTransport : ILockstepTransport
	{
		public void Submit(long turn, Godot.Collections.Array commands, long hashTurn, uint hash)
		{
		}

		public void Poll()
		{
		}
	}

	/// <summary>Гра скінчилась на такті, що чекав наказів: прапорець «такт стоїть» не доживає до меню й наступної гри.</summary>
	[TestCase]
	public void StallEndsWithTheGame()
	{
		var root = ((SceneTree)Engine.GetMainLoop()).Root;
		var world = new World();
		root.AddChild(world);
		Sim.Stalled = true;
		root.RemoveChild(world);
		world.Free();
		AssertThat(Sim.Stalled).IsFalse();
	}

	[TestCase]
	public void HostCollectsTurnsFromEveryone()
	{
		var host = new Lockstep(new NullTransport(), isHost: true, players: 3);
		var a = new Godot.Collections.Array { new SpeedCommand(Team.Cossacks, 2).ToVariant() };
		var b = new Godot.Collections.Array { new SpeedCommand(Team.Rival1, 3).ToVariant() };
		// Чекає, поки прийде від усіх трьох; збирає в порядку місць, хоч прийшли не по черзі.
		AssertThat(host.Collect(1, 5, b, 3, 7)).IsNull();
		AssertThat(host.Collect(0, 5, a, 3, 7)).IsNull();
		var bundle = host.Collect(2, 5, new Godot.Collections.Array(), 3, 7);
		AssertThat(bundle).IsNotNull();
		AssertThat(bundle!.Count).IsEqual(2);
		AssertThat(((SpeedCommand)GameCommand.FromVariant(bundle[0].AsGodotArray())).Team).IsEqual(Team.Cossacks);
		AssertThat(host.Desynced).IsFalse();

		// Гравець 2 вийшов — хід збирається без нього; різні суми — розходження.
		AssertThat(host.Collect(0, 6, a, 4, 1)).IsNull();
		AssertThat(host.Collect(1, 6, b, 4, 2)).IsNull();
		var ready = host.PlayerLeft(2);
		AssertThat(ready.Count).IsEqual(1);
		AssertThat(ready[0].Turn).IsEqual(6L);
		AssertThat(host.Desynced).IsTrue();
		AssertThat(host.DesyncTurn).IsEqual(4L);
		AssertThat(host.Collect(0, 7, a, 5, 3)).IsNull();
		AssertThat(host.Collect(1, 7, b, 5, 3)).IsNotNull();
	}

	[TestCase]
	public void HashesMatchAcrossDifferentDelays()
	{
		var host = new Lockstep(new NullTransport(), isHost: true, players: 2);
		var none = new Godot.Collections.Array();
		// Сума ходу 9 — лише від гравця 0: гравець 1 тоді зменшив затримку й нічого не слав. Звірити нема з чим.
		host.Collect(0, 11, none, 9, 1);
		// Сума ходу 10: у гравця 0 затримка 2 (накази на хід 12), у гравця 1 — 3 (на хід 13). Та сама — усе гаразд.
		host.Collect(0, 12, none, 10, 5);
		host.Collect(1, 13, none, 10, 5);
		AssertThat(host.Desynced).IsFalse();
		// Сума ходу 11 різна — розходження саме на ході 11, хоч накази на різні ходи.
		host.Collect(1, 14, none, 11, 6);
		host.Collect(0, 13, none, 11, 7);
		AssertThat(host.Desynced).IsTrue();
		AssertThat(host.DesyncTurn).IsEqual(11L);
	}

	/// <summary>Один гравець, а його накази повертаються через LatencyTicks тактів справжнього часу, по черзі.</summary>
	private sealed class SlowTransport : ILockstepTransport
	{
		private readonly List<(long Due, long Turn, Godot.Collections.Array Commands, long HashTurn)> _inFlight = new();
		private long _now;

		public Lockstep Lockstep { get; set; } = null!;
		public int LatencyTicks { get; set; }
		public List<long> SentTurns { get; } = new();

		public void Submit(long turn, Godot.Collections.Array commands, long hashTurn, uint hash)
		{
			SentTurns.Add(turn);
			_inFlight.Add((_now + LatencyTicks, turn, commands, hashTurn));
		}

		public void Poll() => Deliver();

		public void Advance()
		{
			_now++;
			Deliver();
		}

		private void Deliver()
		{
			while (_inFlight.Count > 0 && _inFlight[0].Due <= _now)
			{
				var (_, turn, commands, hashTurn) = _inFlight[0];
				_inFlight.RemoveAt(0);
				if (Lockstep.Collect(0, turn, commands, hashTurn, 0) is { } bundle)
					Lockstep.ReceiveBundle(turn, bundle, 0);
			}
		}
	}

	[TestCase]
	public void DelayFollowsTheNetwork()
	{
		var transport = new SlowTransport { LatencyTicks = 15 };
		var lockstep = new Lockstep(transport, isHost: true, players: 1);
		transport.Lockstep = lockstep;
		long tick = 0;
		int Run(int realTicks)
		{
			int stalls = 0;
			for (int i = 0; i < realTicks; i++)
			{
				transport.Advance();
				if (lockstep.BeginTick(tick + 1, _ => { }, () => 0))
					tick++;
				else
					stalls++;
			}
			return stalls;
		}

		// Накази обертаються за 0,25 с, а затримка 2 ходи — це 0,2 с: такти стоять, і затримка росте до 3 ходів.
		AssertThat(Run(300)).IsGreater(0);
		AssertThat(lockstep.Delay).IsEqual(3);
		AssertThat(Run(300)).IsEqual(0);
		AssertThat(lockstep.Delay).IsEqual(3);

		// Мережа стала швидкою: за 20 с із запасом затримка повертається до 2 ходів, і такти так і не стають.
		transport.LatencyTicks = 2;
		AssertThat(Run(1500)).IsEqual(0);
		AssertThat(lockstep.Delay).IsEqual(Lockstep.MinDelay);

		// Кожен хід від MinDelay — рівно одна відправка: хост чекає кожен хід від кожного й не приймає двох.
		for (int i = 0; i < transport.SentTurns.Count; i++)
			AssertThat(transport.SentTurns[i]).IsEqual(Lockstep.MinDelay + i);
	}

	[TestCase]
	public void DelayGrowsOnlyForThePlayerWaitedFor()
	{
		var guest = new Lockstep(new NullTransport(), isHost: false, players: 3, slot: 1);
		long tick = 0;
		// Кожен хід спершу не прийшов (такт стоїть), а потім прийшов: останніми до хоста дійшли накази гравця last.
		void LateTurns(int turns, int last)
		{
			for (int i = 0; i < turns; i++)
			{
				long turn = tick / Lockstep.TicksPerTurn;
				if (turn >= Lockstep.MinDelay)
				{
					AssertThat(guest.BeginTick(tick + 1, _ => { }, () => 0)).IsFalse();
					guest.ReceiveBundle(turn, new Godot.Collections.Array(), last);
				}
				for (int t = 0; t < Lockstep.TicksPerTurn; t++)
					AssertThat(guest.BeginTick(++tick, _ => { }, () => 0)).IsTrue();
			}
		}

		// Чекали гравця 2: наша затримка тут не допоможе — лишається.
		LateTurns(50, last: 2);
		AssertThat(guest.Delay).IsEqual(Lockstep.MinDelay);
		// Чекали саме наших наказів — більша, але один збій на кілька ходів підіймає її лише раз.
		LateTurns(5, last: 1);
		AssertThat(guest.Delay).IsEqual(Lockstep.MinDelay + 1);
	}
}
