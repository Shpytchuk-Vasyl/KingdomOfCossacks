using System;
using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Camera;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Military;
using KingdomOfCossacks.Net;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Старт сцени гри (<c>scenes/game.tscn</c>): за тим, що вибрано в <see cref="GameSession"/>, збирає гру кроками екрана
/// завантаження — світ, карту, поле бою й Корону, міста суперників, хто грає кожним містом (інтерфейс цього пристрою,
/// штучний гравець), місто з нуля чи зі збереження, спостерігачів та інструменти розробки (<see cref="DevTools"/>).
/// Перше місто — <see cref="Economy.Colony"/> зі сцени: сторона хоста (козаки) і батько світу; суперники стають дітьми
/// світу. Самі міста про завантаження не знають і однакові для всіх сторін.
/// <para>
/// Стоїть у сцені після міста: його _Ready іде, коли місто вже в дереві й готове, тож світ і будівлі, додані під місто,
/// одразу отримують свій _Ready; а дощ (після завантажувача) уже бачить світ.
/// </para>
/// </summary>
public partial class GameLoader : Node
{
	[Export] public Colony Colony { get; set; } = null!;

	private World _world = null!;

	private WorldMap Map => Colony.Map;
	private StrategyCamera Camera => Colony.Camera;
	private EconomyBalance Balance => _world.Balance;
	private GameRules Rules => _world.Rules;
	private RoyalDef? Royal => _world.Royal;

	public override void _Ready() => UI.LoadingScreen.Run(this, Build());

	public override void _ExitTree()
	{
		Engine.TimeScale = 1;
		// Мережева гра скінчилась разом зі сценою.
		Lockstep.Current = null;
	}

	/// <summary>
	/// Нова гра чи збереження — кроками: між yield return екран завантаження малює кадр (крапки крутяться), а без
	/// нього (юніт-тести, сцена гри одразу з командного рядка) усе виконується одразу, як звичайний _Ready.
	/// Порядок кроків — це порядок вузлів у дереві (а з ним — обробки в такті), номерів SimIds і кидків GD.Rand:
	/// від нього залежить, чи гра однакова на кожному пристрої й з тим самим зерном.
	/// </summary>
	private IEnumerable<object?> Build()
	{
		CreateWorld();
		var session = GameSession.Instance;
		session.ApplyCommandLine();
		// Мережева гра: своя сторона цього пристрою може бути й не козаки зі сцени.
		var net = session.Net;
		Teams.Local = net?.LocalTeam ?? Colony.Team;
		var mission = session.Mission;
		var restore = session.TakePendingRestore();
		_world.Rules = session.Rules;
		_world.GentleDays = mission?.GentleDays ?? 0;
		// Розмір карти вибирають лише у вільній грі; карти місій — з місії (size), інакше з самої сцени.
		if (mission is null)
			Map.Width = Map.Height = FreePlayDef.Loaded.MapTiles(Rules.MapSize);
		else if (mission.Map?.Size is { } size)
		{
			Map.Width = size;
			Map.Height = mission.Map.Height ?? size;
		}
		// Протистояння: кілька козацьких міст на одній карті — старти по краях, карта більша; без збережень.
		bool versus = mission is null && Rules.IsVersus;
		if (versus)
		{
			PrepareVersusMap();
			Colony.SavePath = null;
			restore = null;
		}
		if (restore is not null && !restore.IsValid(Balance, Map.Width, Map.Height, out string problem))
		{
			GD.PushWarning($"Збереження місії не підходить ({problem}) — місія починається заново");
			if (Colony.SavePath is not null)
				MissionSave.Delete(Colony.SavePath);
			restore = null;
		}

		// Небо й світло — до карти: дощ (Rain) шукає їх кадром пізніше, а карта будується кількома кадрами.
		Visual.SceneEnvironment.AddTo(Colony);
		// Кожен крок віддає назву зробленого — екран завантаження пише в журнал, скільки він тривав.
		yield return "небо";

		foreach (var step in GenerateMap(session, mission, restore, versus))
			yield return step;

		Colony.ApplyStart(mission);
		if (session.IsCampaignMission)
			ReinforceRoyals(session);

		CreateBattlefield();
		yield return "поле бою";
		_world.RoyalAi = new RoyalAi(Colony, Royal);
		_world.King = new KingsHost(_world);
		if (restore is null)
		{
			Colony.PlaceRoyalCamp();
			yield return "табір Корони";
			_world.RoyalAi.SpawnStartTroops();
		}
		if (versus)
			CreateRivals(net);
		yield return "коронне військо";

		AttachPlayer(Colony, ai: false, net);
		yield return "інтерфейс";

		if (restore is not null)
		{
			foreach (var step in Colony.RestoreSave(restore))
				yield return step;
		}
		else
			StartTown(mission, net);

		AddWatchers(session, versus);
		DevTools.Attach(Colony, session);
	}

	/// <summary>
	/// Світ, спільний для всіх сторін, — дитиною першого міста, з найвищим пріоритетом обробки (першим у такті);
	/// --net-loopback — накази через хід.
	/// </summary>
	private void CreateWorld()
	{
		SimIds.Reset();
		// --net-loopback: накази — шляхом мережевої гри (через хід), але з одним гравцем (перевірка lockstep).
		if (CommandLine.Has("--net-loopback"))
		{
			var loopback = new LoopbackTransport();
			Lockstep.Current = loopback.Lockstep = new Lockstep(loopback, isHost: true, players: 1);
		}
		_world = new World { Name = "World", ProcessPriority = -10, ProcessPhysicsPriority = -10 };
		_world.Setup(EconomyBalance.Load(), Map, Camera);
		Colony.Join(_world, Team.Cossacks);
		Colony.AddChild(_world);
	}

	/// <summary>
	/// Зерно гри (мережа, збереження, --seed, тестова карта або випадкове) і карта з ним: місія, вільна гра (випадкова)
	/// чи --classic-map; табір Корони — до генерації, бо карта розчищає під нього місце.
	/// </summary>
	private IEnumerable<object?> GenerateMap(GameSession session, MissionDef? mission, MissionSave? restore, bool versus)
	{
		var net = session.Net;
		// --seed=N або зерно тестової карти відтворюють і карту, і всі кидки (погода, бій, купець).
		// Збережена місія — те саме зерно, тож і та сама карта.
		int seed = net?.Seed ?? restore?.Seed
			?? (CommandLine.Value("--seed") is { } fixedSeed ? int.Parse(fixedSeed, System.Globalization.CultureInfo.InvariantCulture)
			: session.TestMap?.Seed ?? (int)GD.Randi());
		_world.Seed = seed;
		GD.Seed((ulong)seed);
		// Табір Корони — до генерації: карта розчищає під нього рівне місце (той самий розклад і після збереження).
		_world.Royal = versus && !Rules.Royals ? null : RoyalFor(mission);
		// Вільна гра: табір Корони й карта — випадкові із зерна гри (збереження відтворює ті самі).
		// --classic-map — незмінна карта (озеро, річка, скелі) для автотестів бота.
		bool randomMap = mission is null && !CommandLine.Has("--classic-map");
		if (randomMap && Royal is not null)
			_world.Royal = RandomMap.Royal(seed, Royal, Rules);
		Map.CampBuildings = Royal?.Camp.Count ?? 0;
		Map.CampWalled = Royal?.Palisade ?? false;
		Map.CampBastions = Royal is { Palisade: true, Bastions: true };
		var mapOptions = mission?.Map;
		if (randomMap)
			mapOptions = Map.GenerateRandomTerrain(seed, Map.Width, Rules.Difficulty);
		else
			Map.GenerateTerrain(seed, mapOptions);
		yield return "рельєф";
		foreach (var step in Map.BuildSteps(seed, mapOptions))
			yield return step;
		// Місія задала старт — Ратуша лише на тому березі (Кодак: фортеця за Дніпром, туди — лише чайкою).
		Colony.HallLand = mapOptions?.Start is not null ? Map.LandFrom(Map.StartTile(0)) : null;
		string what = session.Region is { } r ? Text.Tr("місія «{0}»", r.Name)
			: session.TestMap is { } t ? Text.Tr("тестова карта «{0}»", t.Name)
			: Text.Tr("вільна гра");
		int mapSeed = WorldMap.MapSeed(seed, mapOptions);
		GD.Print($"Карта згенерована, seed {seed}{(mapSeed == seed ? "" : $" (карта — {mapSeed})")}, {what}");
	}

	/// <summary>
	/// Корона цієї гри: у вільній грі — за вибраною складністю (і велика, якщо «Великі бої»); тестова карта може задати
	/// правила вільної гри ("rules"), кампанія — завжди звичайні.
	/// </summary>
	private RoyalDef? RoyalFor(MissionDef? mission) =>
		mission is null ? FreePlayDef.Loaded.Apply(Balance.Royal, Rules)
		: mission.Royal is { } royal && !GameSession.Instance.IsCampaignMission ? FreePlayDef.Loaded.Apply(royal, Rules)
		: mission.Royal;

	/// <summary>Монета долі могла посилити королівський гарнізон у цьому регіоні кампанії.</summary>
	private void ReinforceRoyals(GameSession session)
	{
		int reinforcements = session.State!.RoyalReinforcements.GetValueOrDefault(session.Region!.Id);
		if (Royal is not null && reinforcements > 0)
		{
			_world.Royal = Royal with
			{
				TroopLimit = Royal.TroopLimit + reinforcements,
				StartTroops = Royal.StartTroops + reinforcements,
			};
		}
	}

	/// <summary>Поле бою — дитиною першого міста; захоплені будівлі передає світ, загиблих і відбиті напади слухає місто.</summary>
	private void CreateBattlefield()
	{
		var battlefield = new Battlefield();
		_world.Battlefield = battlefield;
		battlefield.Setup(Colony);
		Colony.ListenToWorld();
		battlefield.SiteCaptured += _world.OnSiteCaptured;
		battlefield.Persuaded += _world.OnPersuaded;
		Colony.AddChild(battlefield);
	}

	/// <summary>Найменший бік карти для протистояння: кожному місту — свій простір.</summary>
	private static int VersusMapTiles(int players) => players switch
	{
		<= 2 => 40,
		3 => 48,
		_ => 52,
	};

	/// <summary>Протистояння: розставити старти гравців і збільшити карту, якщо треба (до генерації).</summary>
	private void PrepareVersusMap()
	{
		int players = Rules.AiRivals + 1;
		Map.StartPoints = WorldMap.StartLayout(players);
		Map.Width = Map.Height = Math.Max(Map.Width, VersusMapTiles(players));
	}

	/// <summary>
	/// Після карти, поля бою й Корони: міста суперників на їхніх стартах (Team.Rival1–3), дітьми світу. Кожне — як у
	/// гравця: стартові ресурси й жителі, Ратуша одразу стоїть, без збережень. Без мережі всі штучні; у мережевій грі —
	/// за розкладом хоста (люди з інших пристроїв і штучні), той самий порядок на кожному пристрої.
	/// </summary>
	private void CreateRivals(NetGameConfig? net)
	{
		for (int i = 1; i <= Rules.AiRivals && i < Teams.Players.Length; i++)
		{
			var rival = new Colony { Name = $"Rival{i}", AutosaveEnabled = false, SavePath = null };
			rival.Join(_world, Teams.Players[i]);
			_world.AddChild(rival);
			rival.ApplyStart(null);
			rival.ListenToWorld();
			rival.PlaceHallAt(Map.StartTile(i));
			rival.AddResources(Balance.Start.Resources);
			AttachPlayer(rival, ai: net is null || i >= net.Slots.Count || net.Slots[i].IsAi, net);
		}
	}

	/// <summary>
	/// Хто грає містом на цьому пристрої: своя сторона — інтерфейс і керування (з --net-bot ще й бот, що грає нею
	/// наказами мережею, як людина); штучний суперник — <see cref="AiPlayer"/>; людина з іншого пристрою — ніхто:
	/// її накази приходять мережею.
	/// </summary>
	private static void AttachPlayer(Colony city, bool ai, NetGameConfig? net)
	{
		if (city.Team == Teams.Local)
		{
			AttachUi(city);
			if (net is not null && CommandLine.Has("--net-bot"))
				AddNetBot(city);
		}
		else if (ai)
		{
			var player = new AiPlayer { Name = "AiPlayer" };
			player.Setup(city);
			city.AddChild(player);
		}
	}

	/// <summary>
	/// Інтерфейс (<see cref="EconomyHud"/>) і керування (<see cref="ColonyControls"/>) — стан цього пристрою, якого
	/// інші пристрої мережевої гри не мають.
	/// </summary>
	private static void AttachUi(Colony city)
	{
		var hud = new EconomyHud();
		var controls = new ColonyControls { Name = "Controls" };
		hud.Setup(city, controls);
		controls.Setup(city, hud);
		city.AddChild(controls);
		// Першою дитиною міста: рушій роздає _UnhandledInput від кінця дерева, тож дотик, якого не взяли інтерфейс і
		// поле бою (воїн під пальцем), доходить сюди після всіх інших дітей міста; і привид оновлюється в такті
		// відразу після самого міста.
		city.MoveChild(controls, 0);
		city.AddChild(hud);
		// Після _Ready інтерфейсу: до того він ще не вміє показувати повідомлень міста.
		city.AttachUi(hud, controls);
	}

	/// <summary>
	/// Автоперевірка мережевої гри (--net-bot): своїм містом грає штучний гравець; його дії — накази через мережу,
	/// як у людини. Стає разом з інтерфейсом, до старту міста, — як і штучний суперник.
	/// </summary>
	private static void AddNetBot(Colony city)
	{
		var bot = new AiPlayer { Name = "NetBot", Aid = false };
		bot.Setup(city);
		city.AddChild(bot);
		// --net-speed-flip: ще й міняти швидкість гри кожні 3 с реального часу — перевірка, що зміна швидкості
		// посеред кадру, у якому кілька тактів, не розводить копії.
		if (CommandLine.Has("--net-speed-flip"))
		{
			var flip = new Timer { WaitTime = 3, Autostart = true, IgnoreTimeScale = true };
			flip.Timeout += () => city.SetSpeed(city.Speed % 3 + 1);
			city.AddChild(flip);
		}
	}

	/// <summary>Нове місто (не збереження): готові будівлі місії, Ратуша на старті чи привид Ратуші, стартові запаси.</summary>
	private void StartTown(MissionDef? mission, NetGameConfig? net)
	{
		if (mission is { Prebuilt.Count: > 0 })
		{
			Colony.PlacePrebuilt(mission);
		}
		else if (net is not null || Rules.RichStart)
		{
			// Мережева гра: Ратуші всіх стають самі, на своїх стартах (ніхто не чекає, поки інший поставить). Багатий
			// старт — теж: місто одразу готове, як і в суперників.
			Colony.PlaceHallAt(Map.StartTile(0));
			Camera.Target = Map.TileCenter(Map.StartTile(Array.IndexOf(Teams.Players, Teams.Local)));
		}
		else
		{
			// Ратуша — на своєму старті (у звичайній грі він посередині карти); камера — туди ж.
			var start = Map.StartTile(0);
			Camera.Target = Map.TileCenter(start);
			Colony.Controls?.StartPlacing(Balance.Get(BuildingIds.GuildHall), start);
			Colony.ShowMessage(Text.Tr("Потягніть Ратушу пальцем на місце й натисніть ✓"), 6f);
		}
		// Після готових будівель: їхні склади вже додали місткості.
		Colony.AddResources(mission?.StartResources ?? Balance.Start.Resources);
	}

	/// <summary>Хто стежить за грою: цілі місії й перемога в протистоянні (тест-карту й бота автотесту ставить DevTools).</summary>
	private void AddWatchers(GameSession session, bool versus)
	{
		if (session.Region is { } region)
		{
			var tracker = new MissionTracker();
			tracker.Setup(Colony, region);
			tracker.MissionFinished += _ => Colony.FinishMission();
			Colony.AddChild(tracker);
		}

		if (versus)
		{
			var versusTracker = new VersusTracker { Name = "VersusTracker" };
			versusTracker.Setup(_world.LocalColony);
			Colony.AddChild(versusTracker);
		}
	}
}
