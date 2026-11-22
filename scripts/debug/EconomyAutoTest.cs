using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Автоперевірка економіки без гравця. Запуск: godot --headless -- --autotest [--days=N]
/// Дає місту багатий старт, ставить будівлі, торгує з купцем, покращує все, що відкрила наука,
/// проганяє кілька тижнів (--days — скільки днів, інакше 30 / 40) і друкує стан міста по днях.
/// </summary>
public partial class EconomyAutoTest : Node
{
	private const int DaysToRun = 30;
	/// <summary>Новачок грає довше: місії з лімітом часу (Умань — 35 днів) мають дійти до кінця.</summary>
	private const int PlainDaysToRun = 40;
	private const int MinTownies = 6;
	private const int MinBreadForTroops = 6;

	private static readonly string[] BuildOrder =
	{
		"settlement", "lumberman", "quarry", "fishing_hut", "settlement", "well", "storage_shed",
		// Кузня — до вітряка: вітряк їсть камінь, а економіка повільна, тож після нього каменю на кузню не лишається.
		// Друга рибальня: харчова будівля годує одну-дві хати (як у референсі).
		"barracks", "tavern", "barracks", "farm", "fishing_hut", "settlement", "forge", "windmill", "settlement", "bakery",
	};

	/// <summary>
	/// --plain: як гравець-новачок — без багатого старту й закупів, лише те, що дає місія чи баланс; черга —
	/// житло, сировина, риба, ферма, хліб. Друкує «[темп]»: коли скільки жителів і коли виконано цілі місії
	/// (ігрові хвилини), — щоб порівнювати темп економіки до й після змін балансу.
	/// </summary>
	private static readonly string[] PlainOrder =
	{
		"settlement", "lumberman", "fishing_hut", "settlement", "quarry", "well", "farm", "settlement",
		"fishing_hut", "settlement", "storage_shed", "farm", "windmill", "bakery", "settlement", "lumberman", "settlement",
	};

	private static readonly int[] TownieMilestones = { 5, 8, 10, 12, 16 };

	/// <summary>Скільки кожного товару бот-новачок лишає собі, решту продає купцеві.</summary>
	private const int PlainKeep = 6;

	private Colony _colony = null!;
	private Queue<string> _pending = new(BuildOrder);
	private float _tryTimer;
	private int _lastReportedDay;
	private bool _plain;
	private int _nextMilestone;

	public static bool IsRequested() => CommandLine.Has("--autotest");

	public void Setup(Colony colony) => _colony = colony;

	/// <summary>Скільки ігрових хвилин минуло від початку місії.</summary>
	private float Minutes => (_colony.DayFraction - 1f) * _colony.Balance.DaySeconds / 60f;

	public override void _Ready()
	{
		_colony.SetSpeed(3);
		_plain = CommandLine.Has("--plain");
		if (_plain)
		{
			_pending = new Queue<string>(PlainOrder);
			Place(BuildingIds.GuildHall);
			if (_colony.GetChildren().OfType<KingdomOfCossacks.Campaign.MissionTracker>().FirstOrDefault() is { } tracker)
				tracker.MissionFinished += victory => GD.Print($"[темп] місія: {(victory ? "перемога" : "поразка")} за {Minutes:0.0} хв гри (день {_colony.Day}), жителів {_colony.Townies.Count}");
			return;
		}

		// Багатий старт, щоб за кілька тижнів дійти до науки, кузні й покращень.
		var stock = _colony.Stock;
		stock.Add(ResourceType.Gold, 300);
		stock.Add(ResourceType.Wood, 10);
		stock.Add(ResourceType.Stone, 10);
		stock.Add(ResourceType.Steel, 10);
		stock.Add(ResourceType.Tools, 10);
		stock.Add(ResourceType.Mead, 10);
		stock.Add(ResourceType.Weapons, 10);
		stock.Add(ResourceType.Bread, 10);
		Place(BuildingIds.GuildHall);

		// --military: одразу дати загін, щоб перевірити атаки й захоплення окремо від економіки.
		if (CommandLine.Has("--military") && _colony.GuildHall is { } hall)
		{
			var squad = new[] { UnitIds.Cossack, UnitIds.Cossack, UnitIds.Cossack, UnitIds.Gunner, UnitIds.Gunner, UnitIds.Cavalry, UnitIds.Cavalry, UnitIds.Chaika, UnitIds.Kobzar };
			foreach (string unitId in squad)
				_colony.Battlefield.SpawnUnit(KingdomOfCossacks.Battle.Team.Cossacks, unitId, hall);
		}
	}

	public override void _Process(double delta)
	{
		_tryTimer -= (float)delta;
		if (_tryTimer <= 0)
		{
			_tryTimer = 2f;
			if (_pending.TryPeek(out var next) && Place(next))
				_pending.Dequeue();
			StaffForNext();
			if (!_plain)
			{
				TryUpgradeSomething();
				AutoCommander.TryAttack(_colony);
			}
			Trade();
		}

		CityKeeper.BalanceWorkers(_colony, MinBreadForTroops);
		while (_nextMilestone < TownieMilestones.Length && _colony.Townies.Count >= TownieMilestones[_nextMilestone])
		{
			GD.Print($"[темп] жителів {TownieMilestones[_nextMilestone]}: {Minutes:0.0} хв гри (день {_colony.Day}), настрій {_colony.Happiness:0}");
			_nextMilestone++;
		}

		if (_colony.Day != _lastReportedDay)
		{
			_lastReportedDay = _colony.Day;
			Report();
			if (_colony.Day > (int.TryParse(CommandLine.Value("--days"), out int days) ? days : _plain ? PlainDaysToRun : DaysToRun))
				Finish();
		}
	}

	/// <summary>Друкує «[вердикт] пройшло / впало» і виходить з кодом 0 / 1 — його читає tools/check.ps1.</summary>
	private void Finish()
	{
		var failures = new List<string>();
		if (_pending.Count > 0)
			failures.Add($"не збудовано: {string.Join(", ", _pending)}");
		if (_colony.Townies.Count < MinTownies)
			failures.Add($"жителів {_colony.Townies.Count} < {MinTownies}");
		if (CommandLine.Has("--military") && _colony.Captures == 0)
			failures.Add("загін не захопив жодної будівлі");

		GD.Print(failures.Count == 0 ? "[вердикт] пройшло" : $"[вердикт] впало: {string.Join("; ", failures)}");
		GetTree().Quit(failures.Count == 0 ? 0 : 1);
	}

	/// <summary>
	/// Як гравець: на наступну будівлю бракує товару, а той, хто його робить, стоїть без людей, — забрати працівника
	/// звідти, де склад уже повний. Без цього на «Кодаку» каменоломня по 20 днів стоїть без людей: усі жителі
	/// сидять на фермі й у лісоруба з повним складом, і пекарня так і не стає.
	/// </summary>
	private void StaffForNext()
	{
		if (!_pending.TryPeek(out var next) || _colony.Townies.Any(t => t.IsFree))
			return;
		var own = _colony.Buildings.Where(b => b.Faction == _colony.Team && b.State == BuildingState.Active).ToList();
		foreach (var (resource, amount) in _colony.Balance.Get(next).Levels[0].Costs)
		{
			if (_colony.Stock.Get(resource) >= amount)
				continue;
			var producer = own.FirstOrDefault(b => b.Assigned.Count < b.MaxAssigned
				&& b.LevelDef.Productions.Any(p => !p.IsUnit && !p.IsResearch && p.OutputType == resource));
			var donor = own.FirstOrDefault(b => b != producer && b.Assigned.Count > 0 && b.Warning == BuildingWarning.StorageFull);
			if (producer is null || donor is null)
				continue;
			_colony.RemoveWorker(donor);
			_colony.AddWorker(producer);
			GD.Print($"[autotest] працівник: {donor.LevelDef.Name} → {producer.LevelDef.Name} (бракує {resource} на {next})");
			return;
		}
	}

	private void TryUpgradeSomething()
	{
		var candidate = _colony.Buildings.FirstOrDefault(b => _colony.CanUpgrade(b, out _) && CityKeeper.CanAffordWithSites(_colony, b.NextLevel!.Costs));
		if (candidate is not null && _colony.Upgrade(candidate))
			GD.Print($"[autotest] покращення: {candidate.LevelDef.Name} → {candidate.NextLevel!.Name}");
	}

	private void Trade()
	{
		if (!_colony.CanTrade)
			return;

		var stock = _colony.Stock;
		if (_plain)
		{
			// Новачок лише докуповує на наступну будівлю й продає надлишки (понад PlainKeep), щоб місії із золотом були здійсненні.
			BuyForNext();
			foreach (var resource in _colony.Merchant.Goods.Where(r => stock.Get(r) > PlainKeep).ToList())
				_colony.Sell(resource);
			return;
		}
		if (stock.Get(ResourceType.Mead) < 5)
			_colony.Buy(ResourceType.Mead);
		if (stock.Get(ResourceType.Steel) < 5)
			_colony.Buy(ResourceType.Steel);
		if (stock.Get(ResourceType.Weapons) < 3)
			_colony.Buy(ResourceType.Weapons);
		if (stock.Get(ResourceType.Bread) < 4)
			_colony.Buy(ResourceType.Bread);
		BuyForNext();
		if (stock.IsFull(ResourceType.Wood))
			_colony.Sell(ResourceType.Wood);
	}

	/// <summary>Докуповує те, чого бракує для наступної будівлі в черзі.</summary>
	private void BuyForNext()
	{
		if (!_pending.TryPeek(out var next))
			return;
		foreach (var (resource, amount) in _colony.Balance.Get(next).Levels[0].Costs)
		{
			if (_colony.Stock.Get(resource) < amount && _colony.Merchant.Goods.Contains(resource))
				_colony.Buy(resource);
		}
	}

	private bool Place(string id)
	{
		var def = _colony.Balance.Get(id);
		if (!CityKeeper.CanAffordWithSites(_colony, def.Levels[0].Costs))
			return false;

		// Шукаємо найближчу до свого старту придатну клітинку (у звичайній грі він посередині карти).
		var map = _colony.Map;
		var center = _colony.GuildHall?.Tile ?? map.StartTile(0);
		var tiles = new List<Vector2I>();
		for (int x = 0; x < map.Width; x++)
			for (int y = 0; y < map.Height; y++)
				tiles.Add(new Vector2I(x, y));

		foreach (var tile in tiles.OrderBy(t => (t - center).LengthSquared()))
		{
			if (_colony.Validate(def, tile, out _))
				return _colony.TryPlace(def, tile);
		}

		GD.Print($"[autotest] немає місця для {id}");
		return id != BuildingIds.GuildHall; // не блокуємо чергу через одну будівлю
	}

	private void Report()
	{
		var stock = _colony.Stock;
		var resources = new[]
			{
				ResourceType.Wood, ResourceType.Stone, ResourceType.Fish, ResourceType.Grain, ResourceType.Meat,
				ResourceType.Flour, ResourceType.Bread, ResourceType.Steel, ResourceType.Tools,
				ResourceType.Weapons, ResourceType.Mead, ResourceType.Gold,
			}
			.Select(r => $"{r}={stock.Get(r)}");
		var buildings = _colony.Buildings
			.Select(b => $"{(b.Faction == KingdomOfCossacks.Battle.Team.Royals ? "КОРОЛЬ-" : "")}{b.Def.Id}:{b.Level}({(b.State == BuildingState.Active ? "ok" : $"{Mathf.RoundToInt(b.Progress * 100)}%")},w{b.Assigned.Count}{(b.Warning == BuildingWarning.None ? "" : "," + b.Warning)})");
		var units = _colony.Battlefield.Units;
		string Army(KingdomOfCossacks.Battle.Team team) => string.Join(", ", units
			.Where(u => u.Team == team)
			.GroupBy(u => u.Stats.Name)
			.Select(g => $"{g.Key} {g.Count()}"));
		int walls = _colony.Buildings.Count(b => b.Faction == KingdomOfCossacks.Battle.Team.Royals && b.IsStanding);
		GD.Print($"[autotest] військо: наші [{Army(KingdomOfCossacks.Battle.Team.Cossacks)}], король [{Army(KingdomOfCossacks.Battle.Team.Royals)}], "
			+ $"королівських споруд {walls}, боїв {_colony.Battlefield.Fights.Count}");
		foreach (var fight in _colony.Battlefield.Fights)
		{
			string Describe(KingdomOfCossacks.Battle.Unit u) =>
				$"{u.Stats.Name}(hp {u.Hp:0}, до цілі {u.GlobalPosition.DistanceTo(fight.Site.GlobalPosition):0.0} м"
				+ $"{(u.PathBlocked ? ", заблоковано" : "")}{(u.IsMarching ? ", іде" : "")}{(u.Target is null ? "" : ", б'ється")})";
			GD.Print($"           бій за «{((Building)fight.Site).LevelDef.Name}»: нападники [{string.Join(", ", fight.Attackers.Select(Describe))}], "
				+ $"захисники [{string.Join(", ", fight.Defenders.Select(Describe))}], облога {fight.SiegeProgress:P0}");
		}
		int homeless = _colony.Townies.Count(t => t.Home is null);
		GD.Print($"[autotest] день {_colony.Day} ({_colony.Weather}), щастя {_colony.Happiness:0}, наука {_colony.ResearchLevel} ({_colony.ResearchPoints}/{_colony.PointsForNextLevel}), купець {(_colony.Merchant.IsPresent ? "тут" : "ні")}, склад {stock.StorageCap}: {string.Join(" ", resources)}");
		GD.Print($"           жителі {_colony.Townies.Count} (без хати {homeless}, страйк {_colony.Townies.Count(t => t.IsStriking)}), жінок {_colony.Townettes.Count} | {string.Join(" ", buildings)}");
	}
}
