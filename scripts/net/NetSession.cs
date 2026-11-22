using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;

namespace KingdomOfCossacks.Net;

/// <summary>Хто грає за сторону в мережевій грі: людина (з якого пристрою) чи штучний гравець.</summary>
public sealed record NetSlot(Team Team, bool IsAi, long PeerId, string Name);

/// <summary>Що знають усі пристрої мережевої гри перед стартом: зерно, правила, хто за яку сторону, яка сторона своя.</summary>
public sealed record NetGameConfig(int Seed, GameRules Rules, IReadOnlyList<NetSlot> Slots, Team LocalTeam);

/// <summary>
/// Гра, знайдена в мережі (широкомовне оголошення хоста). Build — збірка хоста; null — хост її не оголошує.
/// </summary>
public sealed record FoundGame(string Address, string Host, int Players, NetBuild? Build);

/// <summary>
/// Мережева гра в локальній мережі: автозавантаження. Хост створює гру (ENet, порт <see cref="Port"/>) і раз на секунду
/// оголошує її широкомовним UDP (<see cref="DiscoveryPort"/>) — у кожну свою мережу окремо
/// (<see cref="LanAddresses"/>); гості бачать її в списку чи під'єднуються за IP.
/// Під'єднаний гість спершу проходить перевірку збірки (<see cref="NetHandshake"/>): інша версія чи інші дані гри —
/// хост не пускає, а гість бачить чому.
/// Лобі: гравці (до 4 разом зі штучними), хост обирає, скільки штучних і чи є Корона (карта й складність — зі сторінки
/// «Вільна гра»). «Почати» — хост розсилає зерно, правила й сторони; кожен пристрій будує ту саму гру й далі ходить
/// lockstep (<see cref="Lockstep"/>): гості шлють накази хостові, хост — зібрані всім.
/// Вийшов гість — хост перестає чекати його наказів (його місто стоїть без господаря); вийшов хост — гра для гостя
/// закінчується.
/// </summary>
public partial class NetSession : Node, ILockstepTransport
{
	public const int Port = 7777;
	public const int DiscoveryPort = 7778;
	public const int MaxPlayers = 4;
	private const string DiscoveryTag = "kingdom_of_cossacks";

	public static NetSession? Instance { get; private set; }

	private ENetMultiplayerPeer? _peer;
	private readonly List<NetSlot> _players = new();
	private PacketPeerUdp? _announce;
	/// <summary>Куди хост шле оголошення: 255.255.255.255 і широкомовна адреса кожної своєї мережі.</summary>
	private List<string> _announceTo = new();
	private int _announceRounds;
	/// <summary>Мітка гри в оголошенні: та сама гра, що прийшла кількома мережами, — один рядок у списку.</summary>
	private string _gameTag = "";
	private PacketPeerUdp? _listen;
	private double _announceTimer;
	private readonly Dictionary<string, (FoundGame Game, double Seen)> _found = new();
	private Lockstep? _lockstep;
	/// <summary>
	/// Гра йде: місце кожного гравця-людини за його peer id (незмінне, навіть коли хтось вийде). Потрібне хостові —
	/// чиї накази прийшли й хто вийшов.
	/// </summary>
	private readonly Dictionary<long, int> _slotOf = new();
	private NetHandshake? _handshake;
	/// <summary>Гість: чому хост не пустив — це пояснення, а не «Хост вийшов», навіть якщо з'єднання обірветься раніше.</summary>
	private string? _refusal;

	/// <summary>Лобі змінилось (хтось прийшов чи пішов, хост змінив налаштування) — оновити екран.</summary>
	public event Action? LobbyChanged;
	/// <summary>Щось пішло не так (не під'єдналось, хост пішов) — пояснення гравцеві.</summary>
	public event Action<string>? Failed;

	public bool IsOnline => _peer is not null;
	public bool IsHost { get; private set; }
	public IReadOnlyList<NetSlot> Players => _players;
	/// <summary>Скільки штучних гравців додає хост (разом з людьми — не більше <see cref="MaxPlayers"/>).</summary>
	public int AiPlayers { get; private set; }
	public bool Royals { get; private set; } = true;
	/// <summary>
	/// «Тестова мережева гра» (кнопка розробника в меню, як тестові карти; --net-host --rich-start): хост дає кожному
	/// місту багатий старт (<see cref="GameRules.RichStart"/>), щоб перевіряти бій і мережу без години будівництва.
	/// </summary>
	public bool TestGame { get; set; }
	public string PlayerName { get; set; } = OS.GetName() switch { "Android" => "Телефон", _ => System.Environment.MachineName };

	/// <summary>Ігри, які оголосили хости в мережі за останні кілька секунд.</summary>
	public IEnumerable<FoundGame> FoundGames => _found.Values.Select(v => v.Game);

	public override void _Ready()
	{
		Instance = this;
		ProcessMode = ProcessModeEnum.Always;
		Multiplayer.PeerDisconnected += OnPeerDisconnected;
		Multiplayer.ConnectedToServer += OnConnected;
		Multiplayer.ConnectionFailed += () => Fail(_refusal ?? Text.Tr("Не вдалося під'єднатися до гри"));
		Multiplayer.ServerDisconnected += () => Fail(_refusal ?? Text.Tr("Хост вийшов — гру закінчено"));
		_handshake = new NetHandshake((SceneMultiplayer)Multiplayer, () => NetBuild.Local);
		_handshake.Refused += OnRefused;

		// Для автоперевірок без людей: --net-host [--net-wait=N --net-ai=K] — створити гру й почати, щойно зайде N людей;
		// --net-join=IP — приєднатися. Разом з --net-bot (своїм містом грає штучний гравець — наказами через мережу)
		// і --sim-hash дві копії гри мають друкувати ті самі суми.
		if (CommandLine.Has("--net-host"))
		{
			Host();
			TestGame = CommandLine.Has("--rich-start");
			_autoStartPlayers = int.TryParse(CommandLine.Value("--net-wait"), out int wait) ? wait : 2;
			AiPlayers = int.TryParse(CommandLine.Value("--net-ai"), out int ai) ? ai : 0;
			LobbyChanged += AutoStart;
			// Host() поставив хоста в лобі ще до підписки: з --net-wait=1 людей досить одразу — почати, щойно сцена готова.
			Callable.From(AutoStart).CallDeferred();
		}
		else if (CommandLine.Value("--net-join") is { } address)
			Callable.From(() => Join(address)).CallDeferred();
	}

	private int _autoStartPlayers;

	private void AutoStart()
	{
		if (_players.Count < _autoStartPlayers || _lockstep is not null)
			return;
		LobbyChanged -= AutoStart;
		StartGame();
	}

	// ── Лобі ────────────────────────────────────────────────────────────────

	/// <summary>Створити гру: цей пристрій — хост. null — вийшло, інакше — чому ні.</summary>
	public string? Host()
	{
		Leave();
		var peer = new ENetMultiplayerPeer();
		var error = peer.CreateServer(Port, MaxPlayers - 1);
		if (error != Error.Ok)
			return Text.Tr("Не вдалося створити гру: {0}", error);
		_peer = peer;
		Multiplayer.MultiplayerPeer = peer;
		IsHost = true;
		_players.Add(new NetSlot(Team.Cossacks, false, 1, PlayerName));
		_announce = new PacketPeerUdp();
		_announce.SetBroadcastEnabled(true);
		_announceRounds = 0;
		// Не GD.Randi: глобальний генератор Godot — спільний із симуляцією.
		_gameTag = Random.Shared.Next().ToString(System.Globalization.CultureInfo.InvariantCulture);
		LobbyChanged?.Invoke();
		return null;
	}

	/// <summary>Під'єднатися до гри за адресою.</summary>
	public string? Join(string address)
	{
		Leave();
		var peer = new ENetMultiplayerPeer();
		var error = peer.CreateClient(address.Trim(), Port);
		if (error != Error.Ok)
			return Text.Tr("Не вдалося під'єднатися: {0}", error);
		_peer = peer;
		Multiplayer.MultiplayerPeer = peer;
		IsHost = false;
		return null;
	}

	/// <summary>Вийти з лобі чи гри й закрити з'єднання.</summary>
	public void Leave()
	{
		StopDiscovery();
		_announce?.Close();
		_announce = null;
		_peer?.Close();
		_peer = null;
		Multiplayer.MultiplayerPeer = null;
		IsHost = false;
		_players.Clear();
		_slotOf.Clear();
		_lagged.Clear();
		_refusal = null;
		if (_lockstep is not null && Lockstep.Current == _lockstep)
			Lockstep.Current = null;
		_lockstep = null;
	}

	/// <summary>Слухати оголошення хостів у мережі (екран «Мережева гра»).</summary>
	public void StartDiscovery()
	{
		if (_listen is not null)
			return;
		_listen = new PacketPeerUdp();
		// На Android це ще й бере в системи дозвіл приймати широкомовні пакети (CHANGE_WIFI_MULTICAST_STATE):
		// без нього частина телефонів їх просто відкидає, і гри в списку не видно.
		_listen.SetBroadcastEnabled(true);
		if (_listen.Bind(DiscoveryPort) != Error.Ok)
		{
			_listen = null;
			GD.PushWarning("[мережа] не вдалося слухати оголошення ігор");
		}
	}

	public void StopDiscovery()
	{
		_listen?.Close();
		_listen = null;
		_found.Clear();
	}

	/// <summary>Хост: скільки штучних гравців і чи є Корона.</summary>
	public void SetupGame(int aiPlayers, bool royals)
	{
		if (!IsHost)
			return;
		AiPlayers = Math.Clamp(aiPlayers, 0, MaxPlayers - _players.Count);
		Royals = royals;
		BroadcastLobby();
	}

	public override void _Process(double delta)
	{
		ReleaseLagged();
		if (_announce is not null && IsHost && _lockstep is null)
		{
			_announceTimer -= delta;
			if (_announceTimer <= 0)
			{
				_announceTimer = 1;
				Announce();
			}
		}
		if (_listen is null)
			return;
		double now = Time.GetTicksMsec() / 1000.0;
		bool changed = false;
		while (_listen.GetAvailablePacketCount() > 0)
		{
			var text = System.Text.Encoding.UTF8.GetString(_listen.GetPacket());
			var parts = text.Split('|');
			if (parts.Length < 3 || parts[0] != DiscoveryTag)
				continue;
			string address = _listen.GetPacketIP();
			string key = parts.Length > 3 ? parts[3] : address;
			if (!_found.TryGetValue(key, out var known))
			{
				GD.Print($"[мережа] знайдено гру: {parts[1]} ({address})");
				changed = true;
			}
			// Та сама гра кількома мережами (у хоста віртуальні адаптери) — лишаємо адресу домашньої мережі.
			else if (known.Game.Address != address && !address.StartsWith("192.168.", StringComparison.Ordinal))
				address = known.Game.Address;
			else
				changed |= known.Game.Address != address;
			var build = parts.Length > 5 ? new NetBuild(parts[4], parts[5]) : null;
			_found[key] = (new FoundGame(address, parts[1], int.TryParse(parts[2], out int n) ? n : 1, build), now);
		}
		foreach (var stale in _found.Where(kv => now - kv.Value.Seen > 4).Select(kv => kv.Key).ToList())
		{
			_found.Remove(stale);
			changed = true;
		}
		if (changed)
			LobbyChanged?.Invoke();
	}

	/// <summary>
	/// Оголосити гру в кожну мережу пристрою. Список мереж — раз на 10 оголошень: гравець міг перемкнути Wi-Fi чи
	/// ввімкнути точку доступу. Збірка хоста — наприкінці пакета: гість одразу бачить у списку несумісну гру, а
	/// старші збірки, що читають лише перші чотири поля, її не помічають.
	/// </summary>
	private void Announce()
	{
		if (_announceRounds++ % 10 == 0)
			_announceTo = LanAddresses.Find().Select(l => l.Broadcast).Prepend("255.255.255.255").Distinct().ToList();
		var build = NetBuild.Local;
		var packet = System.Text.Encoding.UTF8.GetBytes($"{DiscoveryTag}|{PlayerName}|{_players.Count}|{_gameTag}|{build.Version}|{build.Data}");
		foreach (var address in _announceTo)
		{
			_announce!.SetDestAddress(address, DiscoveryPort);
			_announce.PutPacket(packet);
		}
	}

	/// <summary>Хост пустив (збірка та сама) — тепер назватися й стати в лобі.</summary>
	private void OnConnected() => RpcId(1, MethodName.Hello, PlayerName);

	/// <summary>Гість: хост не пустив чи не відповів на перевірку збірки.</summary>
	private void OnRefused(string why)
	{
		_refusal = why;
		// Відповідь прийшла посеред Multiplayer.Poll: закрити з'єднання тут — забрати мережу з-під нього.
		Callable.From(() =>
		{
			if (_refusal is { } refusal)
				Fail(refusal);
		}).CallDeferred();
	}

	private void OnPeerDisconnected(long id)
	{
		if (!IsHost)
			return;
		int index = _players.FindIndex(p => p.PeerId == id);
		if (index < 0)
			return;
		_players.RemoveAt(index);
		if (_lockstep is not null && _slotOf.TryGetValue(id, out int slot))
		{
			// Гра йде: більше не чекаємо його наказів; місто лишається без господаря.
			bool wasDesynced = _lockstep.Desynced;
			foreach (var (turn, bundle) in _lockstep.PlayerLeft(slot))
				Rpc(MethodName.ReceiveBundleRpc, turn, bundle, -1);
			AnnounceDesync(wasDesynced);
		}
		else
			BroadcastLobby();
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void Hello(string name)
	{
		if (!IsHost || _lockstep is not null)
			return;
		long id = Multiplayer.GetRemoteSenderId();
		if (_players.Count + AiPlayers >= MaxPlayers && AiPlayers > 0)
			AiPlayers--;
		if (_players.Count >= MaxPlayers)
			return;
		_players.Add(new NetSlot(Teams.Players[_players.Count], false, id, name));
		BroadcastLobby();
	}

	private void BroadcastLobby()
	{
		var players = new Godot.Collections.Array();
		foreach (var p in _players)
			players.Add(new Godot.Collections.Array { p.PeerId, p.Name });
		Rpc(MethodName.LobbyRpc, players, AiPlayers, Royals);
		LobbyChanged?.Invoke();
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void LobbyRpc(Godot.Collections.Array players, int ai, bool royals)
	{
		_players.Clear();
		for (int i = 0; i < players.Count; i++)
		{
			var p = players[i].AsGodotArray();
			_players.Add(new NetSlot(Teams.Players[i], false, p[0].AsInt64(), p[1].AsString()));
		}
		AiPlayers = ai;
		Royals = royals;
		LobbyChanged?.Invoke();
	}

	// ── Старт ──────────────────────────────────────────────────────────────

	/// <summary>Хост: почати гру для всіх у лобі.</summary>
	public void StartGame()
	{
		if (!IsHost || _players.Count + AiPlayers < 2)
			return;
		// Тестова гра — багатий старт для всіх: правила йдуть гостям разом із зерном.
		var rules = FreePlayOptions.Rules with
		{
			AiRivals = _players.Count + AiPlayers - 1,
			Royals = Royals,
			RichStart = TestGame,
		};
		int seed = (int)(GD.Randi() & 0x7fffffff);
		var slots = new Godot.Collections.Array();
		for (int i = 0; i < _players.Count + AiPlayers; i++)
		{
			bool ai = i >= _players.Count;
			slots.Add(new Godot.Collections.Array { ai, ai ? 0L : _players[i].PeerId, ai ? Text.Tr("Штучний") : _players[i].Name });
		}
		Rpc(MethodName.StartRpc, seed, RulesToVariant(rules), slots);
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void StartRpc(int seed, Godot.Collections.Dictionary rules, Godot.Collections.Array slots)
	{
		long me = Multiplayer.GetUniqueId();
		var list = new List<NetSlot>();
		for (int i = 0; i < slots.Count; i++)
		{
			var s = slots[i].AsGodotArray();
			list.Add(new NetSlot(Teams.Players[i], s[0].AsBool(), s[1].AsInt64(), s[2].AsString()));
		}
		var local = list.FirstOrDefault(s => !s.IsAi && s.PeerId == me)?.Team ?? Team.Cossacks;
		int humans = list.Count(s => !s.IsAi);
		_slotOf.Clear();
		for (int i = 0; i < list.Count; i++)
		{
			if (!list[i].IsAi)
				_slotOf[list[i].PeerId] = i;
		}
		_lockstep = new Lockstep(this, IsHost, humans, list.FindIndex(s => !s.IsAi && s.PeerId == me));
		Lockstep.Current = _lockstep;
		StopDiscovery();
		GameSession.Instance.StartNetGame(new NetGameConfig(seed, RulesFromVariant(rules), list, local));
		// Під екраном завантаження: він згасне, коли догрузяться всі пристрої.
		UI.LoadingScreen.ChangeScene(GetTree(), GameSession.GameScene);
	}

	// ── Ходи (ILockstepTransport) ──────────────────────────────────────────

	public void Submit(long turn, Godot.Collections.Array commands, long hashTurn, uint hash)
	{
		if (IsHost)
			Collect(1, turn, commands, hashTurn, hash);
		else
			Lag(() => RpcId(1, MethodName.SubmitRpc, turn, commands, hashTurn, (long)hash));
	}

	/// <summary>
	/// Забрати прийняте з мережі посеред кадру: Godot сам читає мережу раз на кадр, після тактів, а такт, що чекає ходу,
	/// питає раніше. Накази виконуються однаково, хоч би коли прийшли, — важить лише хід, на який вони.
	/// </summary>
	public void Poll()
	{
		Multiplayer.Poll();
		ReleaseLagged();
	}

	[Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void SubmitRpc(long turn, Godot.Collections.Array commands, long hashTurn, long hash)
	{
		if (IsHost)
			Collect(Multiplayer.GetRemoteSenderId(), turn, commands, hashTurn, (uint)hash);
	}

	private void Collect(long peer, long turn, Godot.Collections.Array commands, long hashTurn, uint hash)
	{
		if (_lockstep is null || !_slotOf.TryGetValue(peer, out int slot))
			return;
		bool wasDesynced = _lockstep.Desynced;
		if (_lockstep.Collect(slot, turn, commands, hashTurn, hash) is { } bundle)
			Rpc(MethodName.ReceiveBundleRpc, turn, bundle, slot);
		AnnounceDesync(wasDesynced);
	}

	/// <summary>Хост щойно помітив розходження — сказати всім.</summary>
	private void AnnounceDesync(bool wasDesynced)
	{
		if (!wasDesynced && _lockstep is { Desynced: true } lockstep)
			Rpc(MethodName.DesyncRpc, lockstep.DesyncTurn);
	}

	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void ReceiveBundleRpc(long turn, Godot.Collections.Array bundle, int last)
	{
		if (IsHost)
			_lockstep?.ReceiveBundle(turn, bundle, last);
		else
			Lag(() => _lockstep?.ReceiveBundle(turn, bundle, last));
	}

	// ── Погана мережа для перевірок: --net-lag, --net-jitter ────────────────

	/// <summary>
	/// --net-lag=N (мс) і --net-jitter=M (мс): гість отримує й шле ходи на N + випадкові 0…M мс пізніше — так на одному ПК
	/// видно, як гра поводиться у Wi-Fi телефона, де пакети ходять 20–300 мс.
	/// </summary>
	private static readonly int LagMs = int.TryParse(CommandLine.Value("--net-lag"), out int lag) ? lag : 0;
	private static readonly int JitterMs = int.TryParse(CommandLine.Value("--net-jitter"), out int jitter) ? jitter : 0;
	// Не GD.Rand: глобальний генератор Godot — спільний із симуляцією.
	private readonly Random _lagRandom = new();
	private readonly Queue<(ulong At, Action Do)> _lagged = new();
	private ulong _lastRelease;

	private void Lag(Action action)
	{
		if (LagMs <= 0 && JitterMs <= 0)
		{
			action();
			return;
		}
		// Не раніше за попередній: надійний канал ENet не міняє порядку пакетів.
		ulong at = Math.Max(Time.GetTicksMsec() + (ulong)Math.Max(LagMs, 0) + (ulong)_lagRandom.Next(Math.Max(JitterMs, 0) + 1), _lastRelease);
		_lastRelease = at;
		_lagged.Enqueue((at, action));
	}

	private void ReleaseLagged()
	{
		ulong now = Time.GetTicksMsec();
		while (_lagged.Count > 0 && _lagged.Peek().At <= now)
			_lagged.Dequeue().Do();
	}

	/// <summary>
	/// Хост помітив, що копії гри розійшлися (різні контрольні суми на ході turn): кажемо всім гравцям одразу —
	/// інакше це видно лише за кілька хвилин, коли в кожного своє (будівлю взято в одного, а в іншого — ні).
	/// </summary>
	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void DesyncRpc(long turn)
	{
		GD.PushWarning($"[мережа] копії гри розійшлися на ході {turn}");
		if (GetTree().CurrentScene?.GetNodeOrNull<Economy.Colony>("Colony") is { } colony)
			colony.World.LocalColony.ShowMessage(Text.Tr("Копії гри на пристроях розійшлися (хід {0}): кожен бачить своє. Краще почати гру заново", turn), 10f);
	}

	private void Fail(string why)
	{
		bool inGame = _lockstep is not null;
		Leave();
		Failed?.Invoke(why);
		if (inGame)
		{
			// Хост вийшов, поки гра ще вантажилась: недобудовану сцену — геть, екран завантаження — теж.
			UI.LoadingScreen.Cancel();
			GetTree().Paused = false;
			GameSession.Instance.EndMission();
			GetTree().ChangeSceneToFile(GameSession.MainMenuScene);
		}
	}

	// ── Правила мережею ────────────────────────────────────────────────────

	private static Godot.Collections.Dictionary RulesToVariant(GameRules r) => new()
	{
		["map_size"] = (int)r.MapSize,
		["difficulty"] = (int)r.Difficulty,
		["unlimited"] = r.UnlimitedBuilding,
		["big_battles"] = r.BigBattles,
		["friendly_fire"] = r.FriendlyFire,
		["ai_rivals"] = r.AiRivals,
		["royals"] = r.Royals,
		["rich_start"] = r.RichStart,
	};

	private static GameRules RulesFromVariant(Godot.Collections.Dictionary d) => new()
	{
		MapSize = (MapSize)d["map_size"].AsInt32(),
		Difficulty = (Difficulty)d["difficulty"].AsInt32(),
		UnlimitedBuilding = d["unlimited"].AsBool(),
		BigBattles = d["big_battles"].AsBool(),
		FriendlyFire = d["friendly_fire"].AsBool(),
		AiRivals = d["ai_rivals"].AsInt32(),
		Royals = d["royals"].AsBool(),
		RichStart = d.TryGetValue("rich_start", out var rich) && rich.AsBool(),
	};
}
