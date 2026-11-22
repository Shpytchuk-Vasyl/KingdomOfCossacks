using System.Linq;
using Godot;
using KingdomOfCossacks.Debug;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Що зараз грається: місія кампанії (регіон + прогрес), тестова карта чи вільна гра.
/// Вузол автозавантаження (project.godot → [autoload]): живе між сценами, а стан місії
/// скидається, коли місія починається чи закінчується, — тож нічого не протікає з однієї гри в іншу.
/// </summary>
public partial class GameSession : Node
{
	public const string MainMenuScene = "res://scenes/main_menu.tscn";
	public const string CampaignMapScene = "res://scenes/campaign_map.tscn";
	public const string GameScene = "res://scenes/game.tscn";

	private static GameSession? _instance;

	/// <summary>
	/// Вузол автозавантаження. Поза деревом сцен (юніт-тести без автозавантаження) — окремий
	/// екземпляр, який ніде не показується, щоб код гри працював так само.
	/// </summary>
	public static GameSession Instance => _instance ??= new GameSession();

	public CampaignDef? Campaign { get; private set; }
	public CampaignState? State { get; private set; }
	public RegionDef? Region { get; private set; }
	public TestMapDef? TestMap { get; private set; }

	/// <summary>Збережена місія, яку треба відновити, коли запуститься сцена гри (одноразово).</summary>
	public MissionSave? PendingRestore { get; private set; }

	public bool IsCampaignMission => Region is not null;

	/// <summary>Умови поточної гри: місія кампанії або тестової карти; null — вільна гра.</summary>
	public MissionDef? Mission => Region?.Mission ?? TestMap?.Mission;

	private GameRules? _freePlayRules;
	private GameRules? _restoredRules;

	/// <summary>
	/// Правила поточної гри: з продовженого збереження; у вільній грі — вибрані на сторінці «Вільна гра»;
	/// на тестовій карті — її "rules"; у кампанії — звичайні (шкоди своїм поки немає). Поверх — прапорці запуску.
	/// У мережевій грі — лише правила хоста, без прапорців: прапорець, що діє лише на одному пристрої, розвів би
	/// копії гри з першого ходу.
	/// </summary>
	public GameRules Rules => Net is { } net ? net.Rules
		: (_restoredRules
		?? (Region is not null ? GameRules.Classic
		: TestMap is not null ? TestMap.Rules ?? GameRules.Classic
		: _freePlayRules ?? FreePlayOptions.Rules)).WithCommandLine();

	public override void _EnterTree() => _instance = this;

	public override void _ExitTree()
	{
		if (_instance == this)
			_instance = null;
	}

	public void EnsureCampaignLoaded()
	{
		Campaign ??= CampaignDef.Load();
		State ??= CampaignState.Load();
	}

	public void StartNewCampaign()
	{
		CampaignState.Reset();
		State = new CampaignState();
		// Збережена місія кампанії належала старій кампанії; вільну гру й тестову карту не чіпаємо.
		if (MissionSave.Load() is { Kind: MissionKind.Campaign })
			MissionSave.Delete();
	}

	public void StartMission(RegionDef region)
	{
		EndMission();
		Region = region;
	}

	/// <summary>Збережена (покинута) місія цього регіону або null.</summary>
	private static MissionSave? SavedMission(RegionDef region) =>
		MissionSave.Load() is { Kind: MissionKind.Campaign } save && save.MissionId == region.Id ? save : null;

	/// <summary>«Почати заново» (після підтвердження): збереження цієї місії стирається, і вона починається з нуля.</summary>
	public void RestartMission(RegionDef region)
	{
		if (SavedMission(region) is not null)
			MissionSave.Delete();
		StartMission(region);
	}

	/// <summary>Мережева гра: зерно, правила, хто за яку сторону; null — гра без мережі.</summary>
	public Net.NetGameConfig? Net { get; private set; }

	/// <summary>Мережева гра: протистояння за правилами хоста, з тими самими сторонами на всіх пристроях.</summary>
	public void StartNetGame(Net.NetGameConfig config)
	{
		EndMission();
		Net = config;
		_freePlayRules = config.Rules;
	}

	/// <summary>Вільна гра за правилами зі сторінки «Вільна гра»; null — останній вибір гравця.</summary>
	public void StartFreePlay(GameRules? rules = null)
	{
		EndMission();
		_freePlayRules = rules;
	}

	public void StartTestMap(TestMapDef map)
	{
		EndMission();
		TestMap = map;
	}

	/// <summary>Місію завершено чи покинуто: забуваємо, що гралося, і скидаємо сенсорне керування.</summary>
	public void EndMission()
	{
		Region = null;
		TestMap = null;
		PendingRestore = null;
		_freePlayRules = null;
		_restoredRules = null;
		Net = null;
		UI.PlayerControls.Reset();
	}

	/// <summary>
	/// «Продовжити»: та сама місія (регіон кампанії чи тестова карта), а сцена гри відновить місто зі знімка.
	/// false — місії з цим id більше немає (оновили дані); збереження тоді видаляється.
	/// </summary>
	public bool ContinueSavedMission(MissionSave save)
	{
		EndMission();
		switch (save.Kind)
		{
			case MissionKind.Campaign:
				EnsureCampaignLoaded();
				Region = Campaign!.Regions.FirstOrDefault(r => r.Id == save.MissionId);
				break;
			case MissionKind.TestMap:
				// У збірці без тестових карт (їх виключено з експорту) таке збереження просто відкидається.
				TestMap = TestMapsDef.Available ? TestMapsDef.Load().Maps.FirstOrDefault(m => m.Id == save.MissionId) : null;
				break;
		}
		if (save.Kind != MissionKind.FreePlay && Region is null && TestMap is null)
		{
			GD.PushWarning($"Збережена місія «{save.MissionId}» більше не існує — збереження відкинуто");
			MissionSave.Delete();
			return false;
		}
		PendingRestore = save;
		// Старі збереження (без правил) — звичайні правила: так вони й гралися.
		_restoredRules = save.Rules ?? GameRules.Classic;
		return true;
	}

	/// <summary>Сцена гри забирає збереження для відновлення; наступний запуск сцени (наприклад, «Спробувати ще раз») почне начисто.</summary>
	public MissionSave? TakePendingRestore()
	{
		var save = PendingRestore;
		PendingRestore = null;
		return save;
	}

	/// <summary>
	/// Для автотестів: godot ... -- --mission=sich запускає місію з чистим прогресом,
	/// не чіпаючи збереження гравця; --testmap=chains — тестову карту.
	/// </summary>
	public void ApplyCommandLine()
	{
		if (Region is not null || TestMap is not null || PendingRestore is not null)
			return;

		// --continue: продовжити збережену місію (як кнопка «Продовжити»), для перевірок збереження.
		if (CommandLine.Has("--continue") && MissionSave.Load() is { } save && ContinueSavedMission(save))
			return;

		if (CommandLine.Value("--testmap") is { } testMap)
		{
			TestMap = TestMapsDef.Load().Get(testMap);
			return;
		}

		string? mission = CommandLine.Value("--mission");
		if (mission is null)
			return;

		Campaign ??= CampaignDef.Load();
		State = new CampaignState { Persistent = false };
		Region = Campaign.Get(mission);
	}
}
