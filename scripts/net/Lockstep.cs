using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Net;

/// <summary>Як ходи ходять мережею: гість шле свої накази хостові, хост розсилає зібрані всім (і собі).</summary>
public interface ILockstepTransport
{
	/// <summary>
	/// Мої накази на хід turn і контрольна сума стану на початку ходу hashTurn (hashTurn &lt; 0 — без суми: порожні
	/// накази на хід, пропущений через більшу затримку).
	/// </summary>
	void Submit(long turn, Godot.Collections.Array commands, long hashTurn, uint hash);

	/// <summary>Забрати з мережі те, що вже прийшло, — зараз, а не в кінці кадру.</summary>
	void Poll();
}

/// <summary>
/// Мережева гра lockstep: кожен пристрій симулює ту саму гру, мережею йдуть лише накази. Хід — <see cref="TicksPerTurn"/>
/// тактів. Накази, віддані під час ходу n, ідуть у мережу на початку ходу n + 1 і виконуються на початку ходу
/// n + 1 + <see cref="Delay"/> на всіх пристроях у тому самому порядку. На початку ходу без зібраних наказів симуляція
/// чекає (<see cref="Sim.Stalled"/>) — так ніхто не забігає вперед. Щоб чекати рідко, затримка своя на кожному пристрої
/// й підлаштовується під його мережу (<see cref="AdaptDelay"/>).
/// Хост (<see cref="IsHost"/>) збирає накази всіх гравців на хід і розсилає разом; заразом порівнює
/// контрольні суми — не збіглися, копії розійшлися (<see cref="Desynced"/>).
/// Без мережі об'єкта немає (<see cref="Current"/> = null): накази виконуються одразу.
/// </summary>
public sealed class Lockstep
{
	public const int TicksPerTurn = 6;
	/// <summary>
	/// Найменша затримка наказів, ходів: з неї гра починає. Ходи 0…MinDelay−1 ідуть без наказів, а хід MinDelay чекає,
	/// доки всі догрузяться.
	/// </summary>
	public const int MinDelay = 2;
	/// <summary>Найбільша затримка: 0,6 с від наказу до дії. Більша вже заважає вести воїна під Контролем.</summary>
	public const int MaxDelay = 6;
	/// <summary>
	/// Збільшувати затримку — не частіше, ніж раз на стільки ходів (2 с): один збій мережі зупиняє кілька ходів поспіль,
	/// а вистачає на нього зазвичай одного ходу запасу.
	/// </summary>
	private const int RaiseEveryTurns = 20;
	/// <summary>Скільки ходів поспіль (20 с) накази мають приходити із запасом, щоб затримку зменшити.</summary>
	private const int CalmTurnsToLower = 200;
	/// <summary>Запас, ходів: стільки наступних ходів уже прийшли, коли починається поточний.</summary>
	private const int CalmAhead = 2;
	/// <summary>Підсумок у лог — раз на стільки фізичних тактів (30 с справжнього часу).</summary>
	private const int ReportTicks = 1800;

	/// <summary>Мережева гра зараз (null — без мережі).</summary>
	public static Lockstep? Current { get; set; }

	/// <summary>Зараз виконуються накази ходу: методи гри діють, а не шлють наказ.</summary>
	public static bool Executing { get; private set; }

	/// <summary>
	/// Чи метод гри, викликаний для сторони team, має не діяти, а стати наказом: мережева гра, це своя сторона цього
	/// пристрою, і зараз не виконання наказів (штучні суперники діють одразу — їх однаково рахує кожен пристрій).
	/// </summary>
	public static bool ShouldSend(Team team) => Current is not null && !Executing && team == Teams.Local;

	/// <summary>Намір керованого воїна цього пристрою за хід (поле бою дає його щоходу, перед відправкою).</summary>
	public static Func<GameCommand?>? InputProvider { get; set; }

	/// <summary>Наказ свого гравця — у найближчу відправку.</summary>
	public static void Send(GameCommand command) => Current?._outgoing.Add(command);

	private readonly ILockstepTransport _transport;
	private readonly List<GameCommand> _outgoing = new();
	/// <summary>Зібрані ходи: накази й місце гравця, чиї накази на хід прийшли до хоста останніми.</summary>
	private readonly Dictionary<long, (List<GameCommand> Commands, int Last)> _bundles = new();
	/// <summary>Останній хід, на який ми відіслали накази (ходи до <see cref="MinDelay"/> наказів не мають).</summary>
	private long _sentFor = MinDelay - 1;
	/// <summary>Скільки тактів стоїть початок поточного ходу.</summary>
	private int _waitedTicks;
	/// <summary>Скільки ходів поспіль накази приходять із запасом.</summary>
	private int _calmTurns;
	/// <summary>З якого ходу знову можна збільшити затримку.</summary>
	private long _raiseFrom;
	private int _reportTicks, _reportStalled, _reportLongest;

	/// <summary>players — скільки людей у грі; slot — місце цього пристрою серед них (0 — хост).</summary>
	public Lockstep(ILockstepTransport transport, bool isHost, int players, int slot = 0)
	{
		_transport = transport;
		IsHost = isHost;
		Players = players;
		Slot = slot;
	}

	public bool IsHost { get; }
	/// <summary>Скільки людей почало гру (номери місць 0…Players−1; хост — 0).</summary>
	public int Players { get; }
	/// <summary>Місце цього пристрою.</summary>
	public int Slot { get; }
	/// <summary>Останній виконаний хід.</summary>
	public long Turn { get; private set; } = -1;
	/// <summary>Останній такт, якому дозволено йти (з 1; ходу <see cref="Turn"/> — такти 6·Turn + 1 … 6·Turn + 6).</summary>
	public long Tick { get; private set; }
	/// <summary>Затримка своїх наказів зараз, ходів (<see cref="MinDelay"/>…<see cref="MaxDelay"/>).</summary>
	public int Delay { get; private set; } = MinDelay;
	/// <summary>Хост помітив розходження копій (різні контрольні суми на тому самому ході).</summary>
	public bool Desynced { get; private set; }
	/// <summary>Хід, на якому хост помітив розходження (−1 — не помітив).</summary>
	public long DesyncTurn { get; private set; } = -1;

	/// <summary>
	/// Перед тактом tick (з 1): на початку ходу — виконати його накази й відіслати свої, зібрані за минулий хід,
	/// на <see cref="Delay"/> ходів наперед.
	/// false — наказів ходу ще немає: такт чекає.
	/// </summary>
	public bool BeginTick(long tick, World world) => BeginTick(tick, command => command.Execute(world), world.StateHash);

	/// <summary>Те саме без світу (тести): execute виконує наказ, stateHash дає контрольну суму стану.</summary>
	public bool BeginTick(long tick, Action<GameCommand> execute, Func<uint> stateHash)
	{
		ArgumentNullException.ThrowIfNull(execute);
		ArgumentNullException.ThrowIfNull(stateHash);
		bool turnStart = (tick - 1) % TicksPerTurn == 0;
		long turn = (tick - 1) / TicksPerTurn;
		(List<GameCommand> Commands, int Last) bundle = default;
		if (turnStart && turn >= MinDelay && !TakeBundle(turn, out bundle))
		{
			_waitedTicks++;
			Report(turn, stalled: true);
			return false;
		}
		Report(turn, stalled: false);
		Tick = tick;
		if (!turnStart)
			return true;

		Turn = turn;
		if (bundle.Commands is not null)
		{
			Executing = true;
			try
			{
				foreach (var command in bundle.Commands)
					execute(command);
			}
			finally
			{
				Executing = false;
			}
			AdaptDelay(turn, bundle.Last);
		}
		_waitedTicks = 0;
		SendOwn(turn, stateHash);
		return true;
	}

	private bool TakeBundle(long turn, out (List<GameCommand> Commands, int Last) bundle)
	{
		if (_bundles.Remove(turn, out bundle))
			return true;
		// Godot читає мережу раз на кадр, після тактів. На повільному телефоні кадр довгий, і хід, що прийшов, поки
		// кадр малювався, без цього прочекав би ще й усі такти наступного кадру.
		_transport.Poll();
		return _bundles.Remove(turn, out bundle);
	}

	/// <summary>
	/// Затримка своїх наказів. Більша — коли такти стали, а хід чекав саме наших наказів (хост позначає, чиї прийшли
	/// останніми): тоді наші накази обертаються мережею довше, ніж триває затримка. Чужі пізні накази — справа того
	/// пристрою: він теж стане й збільшить свою, а наша більша затримка лише сповільнила б наші накази. Менша — коли
	/// довго, щойно починається хід, уже є ще <see cref="CalmAhead"/> наступні: тоді й на хід меншої вистачить, із
	/// запасом на хід.
	/// </summary>
	private void AdaptDelay(long turn, int last)
	{
		// Хід MinDelay чекав, доки всі догрузяться, — мережа тут ні до чого.
		if (turn <= MinDelay)
			return;
		if (_waitedTicks > 0)
		{
			_calmTurns = 0;
			if (last == Slot && Delay < MaxDelay && turn >= _raiseFrom)
			{
				Delay++;
				_raiseFrom = turn + RaiseEveryTurns;
				LogDelay(turn, "такти стоять, чекаючи наших наказів");
			}
			return;
		}
		_calmTurns = _bundles.ContainsKey(turn + CalmAhead) ? _calmTurns + 1 : 0;
		if (_calmTurns >= CalmTurnsToLower && Delay > MinDelay)
		{
			Delay--;
			_calmTurns = 0;
			LogDelay(turn, "накази приходять із запасом");
		}
	}

	private void LogDelay(long turn, string why) =>
		GD.Print($"[мережа] хід {turn}: затримка наказів — {Delay} ходів ({DelayMs} мс), бо {why}");

	private int DelayMs => Delay * TicksPerTurn * 1000 / Engine.PhysicsTicksPerSecond;

	/// <summary>
	/// Раз на 30 с — у лог, скільки часу такти стояли, чекаючи наказів, і найдовша зупинка: так видно, чи гра йшла
	/// плавно. Очікування, поки всі догрузяться (хід MinDelay), не рахується.
	/// </summary>
	private void Report(long turn, bool stalled)
	{
		if (turn < MinDelay || (turn == MinDelay && Turn < MinDelay))
			return;
		_reportTicks++;
		if (stalled)
		{
			_reportStalled++;
			_reportLongest = Math.Max(_reportLongest, _waitedTicks);
		}
		if (_reportTicks < ReportTicks)
			return;
		int ticksPerSecond = Engine.PhysicsTicksPerSecond;
		GD.Print($"[мережа] за {ReportTicks / ticksPerSecond} с такти стояли {100 * _reportStalled / _reportTicks}% часу " +
			$"(найдовше — {_reportLongest * 1000 / ticksPerSecond} мс), затримка наказів — {Delay} ходів ({DelayMs} мс)");
		_reportTicks = _reportStalled = _reportLongest = 0;
	}

	/// <summary>Свої накази — на хід turn + Delay (раз на хід).</summary>
	private void SendOwn(long turn, Func<uint> stateHash)
	{
		long target = turn + Delay;
		// Затримку щойно зменшено: на цей хід накази вже пішли — нові підуть наступним ходом.
		if (target <= _sentFor)
			return;
		// Затримку щойно збільшено: хост чекає від кожного гравця кожен хід, тож на пропущений — порожні накази.
		for (long gap = _sentFor + 1; gap < target; gap++)
			_transport.Submit(gap, new Godot.Collections.Array(), -1, 0);
		_sentFor = target;
		if (InputProvider?.Invoke() is { } input)
			_outgoing.Add(input);
		var array = new Godot.Collections.Array();
		foreach (var command in _outgoing)
			array.Add(command.ToVariant());
		_outgoing.Clear();
		_transport.Submit(target, array, turn, stateHash());
	}

	/// <summary>
	/// Накази ходу turn від усіх гравців (прийшли від хоста чи зібрав сам); last — місце гравця, чиї накази на хід
	/// прийшли до хоста останніми (−1 — хід зібрався, бо хтось вийшов).
	/// </summary>
	public void ReceiveBundle(long turn, Godot.Collections.Array commands, int last) =>
		_bundles[turn] = (commands.Select(c => GameCommand.FromVariant(c.AsGodotArray())).ToList(), last);

	// ── Хост: збирає накази гравців на хід ────────────────────────────────────

	private readonly Dictionary<long, SortedDictionary<int, Godot.Collections.Array>> _pending = new();
	/// <summary>Контрольні суми гравців за ходом, на початку якого їх пораховано.</summary>
	private readonly SortedDictionary<long, SortedDictionary<int, uint>> _hashes = new();
	/// <summary>Місця гравців, що вийшли: їхніх наказів більше не чекаємо.</summary>
	private readonly HashSet<int> _left = new();

	/// <summary>
	/// Хост отримав накази гравця player (порядковий номер у грі: 0 — хост) на хід turn і його суму стану на початку ходу
	/// hashTurn. Коли накази на хід є від усіх — повертає зібране в порядку гравців (для розсилки; останнім прийшов
	/// player), інакше null.
	/// </summary>
	public Godot.Collections.Array? Collect(int player, long turn, Godot.Collections.Array commands, long hashTurn, uint hash)
	{
		CheckHash(player, hashTurn, hash);
		if (!_pending.TryGetValue(turn, out var byPlayer))
			_pending[turn] = byPlayer = new();
		byPlayer[player] = commands;
		return TryComplete(turn);
	}

	/// <summary>Чи є щось від кожного, хто ще в грі.</summary>
	private bool FromEveryone<T>(SortedDictionary<int, T> byPlayer) =>
		Enumerable.Range(0, Players).All(p => _left.Contains(p) || byPlayer.ContainsKey(p));

	/// <summary>Від усіх, хто ще в грі, є накази ходу — зібрати (в порядку місць), інакше null.</summary>
	private Godot.Collections.Array? TryComplete(long turn)
	{
		if (!_pending.TryGetValue(turn, out var byPlayer) || !FromEveryone(byPlayer))
			return null;
		_pending.Remove(turn);
		var bundle = new Godot.Collections.Array();
		foreach (var list in byPlayer.Values)
			bundle.AddRange(list);
		return bundle;
	}

	/// <summary>
	/// Суми ходу йдуть разом із наказами, а затримка в кожного своя, тож суми того самого ходу приходять у наказах на
	/// різні ходи: звіряємо їх окремо, щойно є від усіх.
	/// </summary>
	private void CheckHash(int player, long hashTurn, uint hash)
	{
		if (hashTurn < 0 || Desynced)
			return;
		if (!_hashes.TryGetValue(hashTurn, out var byPlayer))
			_hashes[hashTurn] = byPlayer = new();
		byPlayer[player] = hash;
		TryCompareHashes(hashTurn);
	}

	private void TryCompareHashes(long hashTurn)
	{
		if (!_hashes.TryGetValue(hashTurn, out var byPlayer) || !FromEveryone(byPlayer))
			return;
		if (byPlayer.Values.Distinct().Count() > 1 && !Desynced)
		{
			Desynced = true;
			DesyncTurn = hashTurn;
			GD.PushWarning($"[мережа] копії гри розійшлися на ході {hashTurn}: {string.Join(", ", byPlayer.Select(kv => $"{kv.Key}:{kv.Value:X8}"))}");
		}
		// Цей хід звірено. Старші, де чиєїсь суми бракує, вже не звірити: той гравець зменшив затримку й на тому
		// ході нічого не слав.
		while (_hashes.Count > 0 && _hashes.Keys.First() <= hashTurn)
			_hashes.Remove(_hashes.Keys.First());
	}

	/// <summary>Гравець з місця player вийшов: хост більше не чекає його наказів. Повертає ходи, що через це зібрались.</summary>
	public List<(long Turn, Godot.Collections.Array Bundle)> PlayerLeft(int player)
	{
		_left.Add(player);
		foreach (long hashTurn in _hashes.Keys.ToList())
			TryCompareHashes(hashTurn);
		var ready = new List<(long, Godot.Collections.Array)>();
		foreach (long turn in _pending.Keys.OrderBy(t => t).ToList())
		{
			if (TryComplete(turn) is { } bundle)
				ready.Add((turn, bundle));
		}
		return ready;
	}
}
