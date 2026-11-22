using System;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Net;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Екран «Мережева гра» (scenes/net_lobby.tscn): створити гру (цей пристрій — хост), ігри, знайдені в мережі Wi-Fi,
/// і приєднання за IP. У лобі — гравці кольорами їхніх сторін; хост обирає, скільки штучних гравців (разом не більше
/// чотирьох) і чи є Корона, — карта й складність беруться зі сторінки «Вільна гра», — і натискає «Почати».
/// «Як грати разом?» — покрокова інструкція для новачка замість решти екрана.
/// Розкладка — у сцені, тексти й списки — тут.
/// </summary>
public partial class NetLobby : PanelContainer
{
	public const string ScenePath = "res://scenes/net_lobby.tscn";

	private Action _back = () => { };
	private NetSession _net = null!;
	private Label _status = null!;
	private Control _find = null!;
	private Control _lobby = null!;
	private VBoxContainer _found = null!;
	private VBoxContainer _players = null!;
	private Control _hostOptions = null!;
	private LineEdit _address = null!;
	private Button[] _ai = Array.Empty<Button>();
	private CheckButton _royals = null!;
	private Button _start = null!;
	private Control _help = null!;
	private Button _howTo = null!;
	private bool _showHelp;

	/// <summary>test — «Тестова мережева гра»: гра, яку створить цей пристрій, — з багатим стартом для всіх.</summary>
	public static NetLobby Create(Action back, bool test = false)
	{
		var screen = GD.Load<PackedScene>(ScenePath).Instantiate<NetLobby>();
		screen._back = back;
		screen._test = test;
		return screen;
	}

	private bool _test;

	public override void _Ready()
	{
		_net = NetSession.Instance!;
		// Гра вже йде (--net-host --rich-start) — не скидаємо; інакше тестова вона чи ні — за кнопкою меню.
		if (!_net.IsOnline)
			_net.TestGame = _test;
		GetNode<Label>("%Title").Text = _net.TestGame ? Text.Tr("Тестова мережева гра") : Text.Tr("Мережева гра");
		_status = GetNode<Label>("%Status");
		_find = GetNode<Control>("%Find");
		_lobby = GetNode<Control>("%Lobby");
		_found = GetNode<VBoxContainer>("%Found");
		_players = GetNode<VBoxContainer>("%Players");
		_hostOptions = GetNode<Control>("%HostOptions");
		_address = GetNode<LineEdit>("%Address");
		_address.PlaceholderText = Text.Tr("IP хоста, напр. 192.168.0.5");

		var host = GetNode<Button>("%Host");
		host.Text = Text.Tr("Створити гру");
		host.Pressed += () => Show(_net.Host());
		GetNode<Label>("%FoundHeading").Text = Text.Tr("Ігри в цій мережі Wi-Fi");
		var join = GetNode<Button>("%Join");
		join.Text = Text.Tr("Приєднатися");
		join.Pressed += () => JoinAt(_address.Text);

		GetNode<Label>("%PlayersHeading").Text = Text.Tr("Гравці");
		GetNode<Label>("%AiHeading").Text = Text.Tr("Штучні гравці");
		_ai = Enumerable.Range(0, 4).Select(i =>
		{
			var button = GetNode<Button>($"%Ai{i}");
			button.Text = i == 0 ? Text.Tr("Немає") : i.ToString(System.Globalization.CultureInfo.InvariantCulture);
			button.Pressed += () => _net.SetupGame(i, _net.Royals);
			return button;
		}).ToArray();
		_royals = GetNode<CheckButton>("%Royals");
		_royals.Text = Text.Tr("Корона на карті");
		_royals.Toggled += on => _net.SetupGame(_net.AiPlayers, on);
		_start = GetNode<Button>("%Start");
		_start.Text = Text.Tr("Почати");
		_start.Pressed += _net.StartGame;

		_help = GetNode<Control>("%Help");
		GetNode<RichTextLabel>("%HelpText").Text = HelpText();
		_howTo = GetNode<Button>("%HowTo");
		_howTo.Pressed += () =>
		{
			_showHelp = !_showHelp;
			Refresh();
		};

		var back = GetNode<Button>("%Back");
		back.Text = Text.Tr("Назад");
		back.Pressed += () =>
		{
			// З інструкції — назад до пошуку чи лобі, а не з екрана.
			if (_showHelp)
			{
				_showHelp = false;
				Refresh();
				return;
			}
			_net.Leave();
			_back();
		};

		_net.LobbyChanged += Refresh;
		_net.Failed += OnFailed;
		_net.StartDiscovery();
		Refresh();
	}

	public override void _ExitTree()
	{
		_net.LobbyChanged -= Refresh;
		_net.Failed -= OnFailed;
	}

	private void JoinAt(string address)
	{
		if (string.IsNullOrWhiteSpace(address))
		{
			_status.Text = Text.Tr("Введіть IP хоста або оберіть гру зі списку");
			return;
		}
		Show(_net.Join(address));
		if (_net.IsOnline)
			_status.Text = Text.Tr("Під'єднуємось до {0}…", address);
	}

	private void Show(string? error)
	{
		if (error is not null)
			_status.Text = error;
		Refresh();
	}

	private void OnFailed(string why)
	{
		_status.Text = why;
		Refresh();
	}

	/// <summary>Інструкція для того, хто вперше грає по мережі: що з'єднати, хто що натискає, що робити, коли гри не видно.</summary>
	private static string HelpText()
	{
		const string Gold = "[color=#f5cc4d]";
		string[] steps =
		{
			Text.Tr("Під'єднайте всі пристрої до однієї мережі Wi-Fi. Можна й без роутера: один телефон роздає точку доступу, інші під'єднуються до неї. Гостьова Wi-Fi (кафе, готель) часто не пускає пристрої одне до одного."),
			Text.Tr("На одному пристрої натисніть «Створити гру» — він стане хостом. Карту й складність хост обирає заздалегідь на сторінці «Вільна гра»."),
			Text.Tr("На інших пристроях відкрийте «Мережева гра» й зачекайте кілька секунд: гра хоста з'явиться в списку — торкніться її."),
			Text.Tr("Немає в списку? Хост бачить у себе вгорі свою адресу (наприклад, 192.168.0.5) — введіть її в поле внизу й натисніть «Приєднатися»."),
			Text.Tr("Коли всі в лобі, хост за бажанням додає штучних гравців і Корону й натискає «Почати»."),
		};
		var text = new System.Text.StringBuilder();
		for (int i = 0; i < steps.Length; i++)
			text.Append(Gold).Append(i + 1).Append(".[/color] ").Append(steps[i]).Append('\n');
		text.Append('\n').Append(Gold).Append(Text.Tr("Якщо хост — ПК:")).Append("[/color] ")
			.Append(Text.Tr("коли Windows спитає, чи дозволити грі доступ до мережі, — натисніть «Дозволити». Не допомогло — створіть гру на телефоні, а ПК хай приєднується."));
		text.Append('\n').Append(Gold).Append(Text.Tr("Під час гри:")).Append("[/color] ")
			.Append(Text.Tr("хост не виходить — без нього гра закінчиться для всіх. Збережень у мережевій грі поки немає."));
		return text.ToString();
	}

	/// <summary>
	/// Позначка гри, куди хост не пустить: інша версія чи інші дані. Торкнутися її однаково можна — тоді хост скаже,
	/// чим саме збірки різняться.
	/// </summary>
	private static string Mismatch(FoundGame game) =>
		game.Build is not { } build ? "" : NetBuild.Check(build, NetBuild.Local) switch
		{
			NetMismatch.Version => " · " + Text.Tr("Інша версія гри: {0}", build.Version),
			NetMismatch.Data => " · " + Text.Tr("Інші дані гри"),
			_ => "",
		};

	private void Refresh()
	{
		bool inLobby = _net.IsOnline;
		_help.Visible = _showHelp;
		_find.Visible = !inLobby && !_showHelp;
		_lobby.Visible = inLobby && !_showHelp;
		_howTo.Visible = !_showHelp;
		_howTo.Text = Text.Tr("Як грати разом?");
		if (!inLobby)
		{
			// Невдала спроба під'єднатись закриває й пошук — відкриваємо знову, щоб список жив.
			_net.StartDiscovery();
			foreach (var child in _found.GetChildren())
				child.QueueFree();
			var games = _net.FoundGames.ToList();
			if (games.Count == 0)
				_found.AddChild(new Label { Text = Text.Tr("Шукаємо… Хост має бути в тій самій мережі Wi-Fi."), ThemeTypeVariation = "Caption" });
			foreach (var game in games)
			{
				var button = new Button
				{
					Text = Text.Tr("{0} — гравців: {1} ({2})", game.Host, game.Players, game.Address) + Mismatch(game),
					CustomMinimumSize = new Vector2(0, 48),
					FocusMode = FocusModeEnum.None,
				};
				button.Pressed += () => JoinAt(game.Address);
				_found.AddChild(button);
			}
			return;
		}

		foreach (var child in _players.GetChildren())
			child.QueueFree();
		for (int i = 0; i < _net.Players.Count + _net.AiPlayers; i++)
		{
			bool ai = i >= _net.Players.Count;
			var team = Teams.Players[i];
			string name = ai ? Text.Tr("Штучний гравець") : _net.Players[i].Name;
			var row = new HBoxContainer();
			row.AddChild(Icons.Make("flag", 28, team.Color()));
			row.AddChild(new Label { Text = $"{name} — {VersusTracker.TeamName(team)}" });
			_players.AddChild(row);
		}

		_hostOptions.Visible = _net.IsHost;
		for (int i = 0; i < _ai.Length; i++)
		{
			_ai[i].SetPressedNoSignal(_net.AiPlayers == i);
			_ai[i].Modulate = _net.AiPlayers == i ? Widgets.Gold : Colors.White;
			_ai[i].Disabled = _net.Players.Count + i > NetSession.MaxPlayers;
		}
		_royals.SetPressedNoSignal(_net.Royals);
		_start.Disabled = _net.Players.Count + _net.AiPlayers < 2;
		// Адреса, яку вводять інші, — першою (Wi-Fi), без віртуальних адаптерів (Hyper-V, WSL), що лише плутають.
		string addresses = string.Join(", ", LanAddresses.ForPlayers());
		_status.Text = _net.IsHost
			? Text.Tr("Ви — хост. Інші бачать гру в списку або вводять ваш IP: {0}. Карта й складність — зі сторінки «Вільна гра».", addresses)
			: Text.Tr("Чекаємо, поки хост почне гру…");
	}
}
