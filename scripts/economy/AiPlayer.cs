using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Штучний гравець протистояння: веде своє козацьке місто за тими самими правилами, що й людина, — без багатого
/// старту й без підглядання. Розвивається, як людина:
/// <list type="bullet">
/// <item>будує за чергою, а далі колами росту (<c>AiPlayer.Build.cs</c>): житло, їжа, табір, сировина;</item>
/// <item>щойно стоять табір і кузня, а жителів шестеро, — збирає на Братську школу, ставить у неї працівників і купує
/// медовуху: наука відкриває кращу Ратушу (більше хат) і військові ланцюжки — селітрярню, порохівню, ливарню, кінний
/// завод, верф;</item>
/// <item>у Курені обирає, кого вчити (<c>AiPlayer.Army.cs</c>): гармаша, коли є гармата й порох, вершника, коли є кінь,
/// характерника на Курені 2-го рівня, інакше козака; на чайку саджає десант і висаджує під ціллю.</item>
/// </list>
/// Складність гри міняє, наскільки великий загін він збирає і чи присилає йому гетьман підмогу (<see cref="AidPlan"/>) —
/// козаків до Ратуші: ланцюжок до козака довгий, а хліб з'їдають господині. На легкій — без підмоги; гетьманських
/// козаків водночас — не більше межі.
/// </summary>
public partial class AiPlayer : Node
{
	/// <summary>Як часто думає, ігрові секунди.</summary>
	private const float ThinkSeconds = 2f;
	/// <summary>Скільки кожного товару лишає собі, решту продає купцеві.</summary>
	private const int Keep = 8;
	/// <summary>Нижче цього хліба не вчить воїнів — жителі важливіші.</summary>
	private const int MinBreadForTroops = 4;

	private Colony _colony = null!;
	private float _think;

	/// <summary>
	/// Гетьманська підмога (козаки до Ратуші). Вимкнено в бота мережевої автоперевірки (--net-bot): він працює лише на
	/// своєму пристрої й змінює гру тільки наказами, а підмога з'являлась би лише в нього.
	/// </summary>
	public bool Aid { get; set; } = true;

	public void Setup(Colony colony)
	{
		_colony = colony;
		colony.DayPassed += OnDayPassed;
	}

	/// <summary>
	/// Гетьманська скарбниця: золото суперникові щодня. Золото в грі дає лише торгівля, а продати штучному гравцеві
	/// майже нічого — без скарбниці він не купить ні сталі, ні медовухи й ніколи не матиме науки.
	/// </summary>
	private int DailyGold => _colony.Rules.Difficulty switch
	{
		Campaign.Difficulty.Easy => 3,
		Campaign.Difficulty.Hard => 12,
		_ => 8,
	};

	/// <summary>
	/// Гетьманська підмога суперникові: раз на кілька днів до його Ратуші приходять козаки.
	/// Легка складність — без неї; звичайна — один раз на 3 дні, але водночас не більше двох; важка — двоє раз на 2 дні,
	/// не більше чотирьох. З «Великими боями» козаків і межа — утричі більші, як і коронне військо.
	/// Межа потрібна, бо без неї підмога накопичується: бот з одним табором (а там місце на одного воїна) нападав би
	/// втрьох, а після довгої паузи — і з десятком. Загинули — приходять нові.
	/// </summary>
	private (int EveryDays, int Cossacks, int Cap) AidPlan
	{
		get
		{
			var (every, cossacks, cap) = _colony.Rules.Difficulty switch
			{
				Campaign.Difficulty.Easy => (0, 0, 0),
				Campaign.Difficulty.Hard => (2, 2, 4),
				_ => (3, 1, 2),
			};
			if (!_colony.Rules.HasBigBattles)
				return (every, cossacks, cap);
			float troops = Campaign.FreePlayDef.Loaded.BigBattles.Troops;
			return (every, Mathf.RoundToInt(cossacks * troops), Mathf.RoundToInt(cap * troops));
		}
	}

	/// <summary>Скільки в суперника гетьманських козаків: живих воїнів, чий дім — Ратуша (з таборів — свій табір).</summary>
	private int AidPresent(Building hall) =>
		_colony.Battlefield.AllUnits.Count(u => u.Team == _colony.Team && u.IsWarrior && u.Home == hall);

	private void OnDayPassed(int day)
	{
		if (!Aid || !_colony.IsAlive)
			return;
		_colony.Stock.Add(ResourceType.Gold, DailyGold);
		var (every, cossacks, cap) = AidPlan;
		if (every <= 0 || day % every != 0)
			return;
		var hall = _colony.GuildHall!;
		int count = Mathf.Min(cossacks, cap - AidPresent(hall));
		for (int i = 0; i < count; i++)
			_colony.SpawnMilitary(hall, UnitIds.Cossack);
	}

	public override void _PhysicsProcess(double delta)
	{
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled)
			return;
		if (!_colony.IsAlive)
			return;
		_think -= Sim.Delta(delta);
		if (_think > 0)
			return;
		_think = ThinkSeconds;

		BuildNext();
		CityKeeper.BalanceWorkers(_colony, MinBreadForTroops, AcceptsWorker);
		ChooseRecruits();
		StaffPriority();
		ArmForge();
		Trade();
		TryUpgrade();
		TryAttack();
	}

	private IEnumerable<Building> Own => _colony.Buildings.Where(b => b.Faction == _colony.Team);

	/// <summary>Скільки своїх будівель такого виду (і тих, що ще будуються).</summary>
	private int CountOwn(string id) => Own.Count(b => b.Def.Id == id);

	/// <summary>Чи є своя готова будівля такого виду.</summary>
	private bool HasActive(string id) => Own.Any(b => b.Def.Id == id && b.State == BuildingState.Active);
}
