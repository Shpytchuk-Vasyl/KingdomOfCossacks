using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Збереження посеред місії: знімок міста (MissionSave) і відновлення з нього. Автозбереження — щодоби,
/// щоразу, коли гра йде у фон чи закривається (Android вбиває застосунок у фоні без попередження),
/// і коли гравець виходить з місії в меню. Видаляється лише після перемоги чи поразки
/// (і коли гравець сам починає місію чи кампанію заново).
/// </summary>
public partial class Colony
{
	/// <summary>Місію завершено чи покинуто — далі не зберігаємо.</summary>
	private bool _saveClosed;

	/// <summary>false — не писати автозбереження (юніт-тести: їхнє вікно теж втрачає фокус, а файл — гравця).</summary>
	public bool AutosaveEnabled { get; set; } = true;

	/// <summary>
	/// Куди пише автозбереження: файл гравця, окремий --save-file або null — не писати зовсім
	/// (автотести, --mission=, --testmap=). Юніт-тести ставлять свій файл.
	/// </summary>
	public string? SavePath { get; set; } = MissionSave.Enabled ? MissionSave.Path : null;

	public override void _Notification(int what)
	{
		if (what is (int)NotificationApplicationPaused or (int)NotificationApplicationFocusOut or (int)NotificationWMCloseRequest)
			Autosave();
	}

	/// <summary>Записує знімок місії, якщо гравцеві є що продовжувати (Ратуша стоїть, місія не скінчилася).</summary>
	public void Autosave()
	{
		if (_saveClosed || !AutosaveEnabled || SavePath is null || GuildHall is null || !IsInsideTree())
			return;
		CaptureSave().Write(SavePath);
		GD.Print($"[збереження] день {Day}: {SavePath}");
	}

	/// <summary>
	/// Гравець покинув місію (вийшов у меню чи на карту): місто зберігається, щоб потім натиснути «Продовжити».
	/// Без Ратуші продовжувати нічого — тоді не пишемо. Далі ця сцена вже не зберігає.
	/// </summary>
	public void LeaveMission()
	{
		Autosave();
		_saveClosed = true;
		GameSession.Instance.EndMission();
	}

	/// <summary>Місію виграно чи програно: збереження більше не потрібне.</summary>
	private void CloseSave()
	{
		_saveClosed = true;
		if (SavePath is not null)
			MissionSave.Delete(SavePath);
	}

	/// <summary>
	/// Знімок усього, що треба для продовження. Що жителі несуть чи взяли з черги — повертається
	/// на найближчий до них склад (понад місткість) або в чергу майданчика, тож нічого не губиться й не подвоюється.
	/// </summary>
	public MissionSave CaptureSave()
	{
		var session = GameSession.Instance;
		var index = new Dictionary<Node, int>();
		for (int i = 0; i < World.Buildings.Count; i++)
			index[World.Buildings[i]] = i;
		int IndexOf(Node? node) => node is not null && index.TryGetValue(node, out int i) ? i : -1;

		var treasury = Stock.Treasury();
		var goods = Stock.Stores.ToDictionary(s => s, s => s.Amounts.ToDictionary(kv => kv.Key, kv => kv.Value));
		void ToStock(Vector3 near, ResourceType resource, int amount)
		{
			IDictionary<ResourceType, int> target = resource == ResourceType.Gold || Stock.Nearest(near) is not { } store ? treasury : goods[store];
			target[resource] = (target.TryGetValue(resource, out int had) ? had : 0) + amount;
		}
		var returned = new Dictionary<Building, List<ResourceType>>();
		foreach (var townie in _townies)
			townie.CollectHoldings((r, n) => ToStock(townie.GlobalPosition, r, n), (site, item) => (returned.TryGetValue(site, out var list) ? list : returned[site] = new()).Add(item));
		foreach (var townette in _townettes)
			townette.CollectHoldings((r, n) => ToStock(townette.GlobalPosition, r, n));

		// Разом із тими, хто на борту чайок: їх немає серед Units, але вони живі й приписані до таборів.
		var units = Battlefield.AllUnits.ToList();
		var unitIndex = units.Select((u, i) => (u, i)).ToDictionary(p => p.u, p => p.i);
		return new MissionSave
		{
			Kind = session.Region is not null ? MissionKind.Campaign : session.TestMap is not null ? MissionKind.TestMap : MissionKind.FreePlay,
			MissionId = session.Region?.Id ?? session.TestMap?.Id,
			Title = session.Region?.Name ?? session.TestMap?.Name ?? Text.Tr("Вільна гра"),
			Seed = World.Seed,
			MapWidth = Map.Width,
			MapHeight = Map.Height,
			MapHash = Map.TerrainHash(),
			Rules = Rules,
			Day = Day,
			DayTimer = World.DayTimer,
			Happiness = Happiness,
			Weather = Weather,
			ResearchLevel = ResearchLevel,
			ResearchPoints = ResearchPoints,
			ResearchCap = ResearchCap,
			ResearchCapWarned = _researchCapWarned,
			Captures = Captures,
			PropagandaCaptures = PropagandaCaptures,
			CossackLandings = Battlefield.CossackLandings,
			Stock = treasury,
			Mood = Mood.Entries.Select(e => new MoodEntrySave(e.Day, e.Source, e.Amount)).ToList(),
			Wood = Map.WoodSnapshot(),
			Merchant = Merchant.Save(),
			Royal = RoyalAi.Save(),
			Buildings = World.Buildings.Select(b => b.Save(returned.GetValueOrDefault(b), goods.GetValueOrDefault(b.Goods))).ToList(),
			Townies = _townies.Select(t => new TownieSave
			{
				X = t.GlobalPosition.X,
				Z = t.GlobalPosition.Z,
				Home = IndexOf(t.Home),
				Job = IndexOf(t.Job),
			}).ToList(),
			Townettes = _townettes.Select(t => new TownetteSave { X = t.GlobalPosition.X, Z = t.GlobalPosition.Z, Home = IndexOf(t.Home), LastMeal = t.LastMeal }).ToList(),
			Units = units.Select(u => new UnitSave
			{
				Type = u.Stats.TypeId,
				Team = u.Team,
				Home = IndexOf(u.Home),
				// На борту — там, де чайка (його власну точку не оновлюють, поки він пливе).
				X = (u.IsAboard ? u.Carrier! : u).GlobalPosition.X,
				Z = (u.IsAboard ? u.Carrier! : u).GlobalPosition.Z,
				// Округлено: здоров'я відновлюється через TakeDamage, і повторний знімок має збігтися точно.
				Hp = MathF.Round(u.Hp, 2),
				Carrier = u.Carrier is { } carrier && unitIndex.TryGetValue(carrier, out int c) ? c : -1,
				Aboard = u.IsAboard,
				King = u.KingsHost,
				Name = u.ShipName == "" ? null : u.ShipName,
			}).ToList(),
			Fights = Battlefield.Fights.Where(f => f.Site is Building).Select(f => new FightSave
			{
				Site = IndexOf(f.Site),
				AttackerTeam = f.AttackerTeam,
				Attackers = f.Attackers.Where(unitIndex.ContainsKey).Select(u => unitIndex[u]).ToList(),
				Defenders = f.Defenders.Where(unitIndex.ContainsKey).Select(u => unitIndex[u]).ToList(),
				Alarmed = f.Alarmed,
			}).ToList(),
			Advisor = _hud!.AdvisorProgress(),
		};
	}

	/// <summary>Скільки будівель, жителів чи воїнів відновлювати за крок екрана завантаження.</summary>
	private const int RestoreBatch = 12;

	/// <summary>
	/// Відновлює місто зі знімка замість звичайного старту (Ратуша, готові будівлі, табір короля).
	/// Карту вже згенеровано з того самого зерна; тут — ліс, будівлі, жителі, воїни, бої й лічильники.
	/// Кроками (yield return) по <see cref="RestoreBatch"/>: велике місто інакше будується одним довгим кадром. Між
	/// кроками сцена не обробляється (екран завантаження), тож порядок і результат ті самі, що й без кроків.
	/// </summary>
	internal IEnumerable<object?> RestoreSave(MissionSave save)
	{
		if (save.MapHash != 0 && save.MapHash != Map.TerrainHash())
			GD.PushWarning($"[збереження] карта із зерна {save.Seed} вже інша, ніж при збереженні: відбиток {save.MapHash:x8}, тепер {Map.TerrainHash():x8}");
		// Бонуси кампанії, нараховані на старті, уже є в збереженні.
		Stock.Clear();
		World.Day = save.Day;
		World.DayTimer = save.DayTimer;
		Happiness = save.Happiness;
		World.Weather = save.Weather;
		ResearchLevel = save.ResearchLevel;
		ResearchPoints = save.ResearchPoints;
		ResearchCap = save.ResearchCap;
		_researchCapWarned = save.ResearchCapWarned;
		Captures = save.Captures;
		PropagandaCaptures = save.PropagandaCaptures;
		Battlefield.RestoreLandings(save.CossackLandings);
		foreach (var entry in save.Mood)
			Mood.Add(entry.Day, entry.Source, entry.Amount);
		Map.RestoreWood(save.Wood);
		Merchant.Restore(save.Merchant);
		RoyalAi.Restore(save.Royal);

		foreach (var saved in save.Buildings)
		{
			var tile = new Vector2I(saved.X, saved.Y);
			// Вал бастіонної фортеці — по обрису, як на старті: фортецю карта відтворює з того самого зерна.
			var building = new Building
			{
				Trace = saved.Faction == Team.Royals && saved.Def == BuildingIds.Palisade ? Map.Fort?.TraceAt(tile, Map.TileSize) : null,
			};
			building.Setup(Balance.Get(saved.Def), tile, Map.TileSize, Balance.MaxBuilders);
			building.Restore(saved);
			RegisterBuilding(building);
			if (World.Buildings.Count % RestoreBatch == 0)
				yield return "будівлі";
		}
		// Прохідність і стіни — коли стали всі: стіна змикається з сусідами, а ті могли ще не відновитися.
		foreach (var building in World.Buildings)
		{
			UpdateBlocking(building);
			RefreshWalls(building.Tile);
		}
		GuildHall = World.Buildings.FirstOrDefault(b => b.Def.Id == BuildingIds.GuildHall);
		Building? At(int i) => i >= 0 ? World.Buildings[i] : null;
		yield return "будівлі";

		foreach (var saved in save.Townies)
		{
			var home = At(saved.Home);
			var townie = SpawnTownie(Vector3.Zero, home);
			townie.GlobalPosition = new Vector3(saved.X, 0, saved.Z);
			home?.Residents.Add(townie);
			if (At(saved.Job) is { } job)
				Assign(job, townie);
			if (_townies.Count % RestoreBatch == 0)
				yield return "жителі";
		}
		foreach (var saved in save.Townettes)
		{
			var home = At(saved.Home)!;
			var townette = new Townette { Home = home, LastMeal = saved.LastMeal };
			townette.Setup(this);
			AddChild(townette);
			townette.GlobalPosition = new Vector3(saved.X, 0, saved.Z);
			home.Townettes.Add(townette);
			_townettes.Add(townette);
		}
		yield return "жителі";

		var units = new List<Unit>();
		foreach (var saved in save.Units)
		{
			// Воїн без дому (дім зруйновано) стає до Ратуші — так само робить і знесення. Військо походу короля — без дому.
			var position = new Vector3(saved.X, 0, saved.Z);
			Unit unit;
			if (saved.King)
			{
				unit = Battlefield.SpawnAt(saved.Team, saved.Type, position);
				unit.KingsHost = true;
			}
			else
				unit = Battlefield.SpawnUnit(saved.Team, saved.Type, At(saved.Home) ?? GuildHall ?? World.Buildings[0]);
			unit.GlobalPosition = position;
			if (saved.Hp < unit.Hp)
				unit.LoseHp(unit.Hp - saved.Hp);
			Military.Battlefield.RestoreShipName(unit, saved.Name);
			units.Add(unit);
			if (units.Count % RestoreBatch == 0)
				yield return "воїни";
		}
		foreach (var fight in save.Fights)
			Battlefield.RestoreFight(World.Buildings[fight.Site], fight.AttackerTeam, fight.Attackers.Select(i => units[i]), fight.Defenders.Select(i => units[i]), fight.Alarmed);
		// Десант чайок: після боїв, щоб рейс знав, чи чайка в бою.
		for (int i = 0; i < save.Units.Count; i++)
		{
			if (save.Units[i].Carrier is int carrier and >= 0 && carrier < units.Count && units[carrier].IsNaval)
				Battlefield.RestorePassenger(units[i], units[carrier], save.Units[i].Aboard);
		}
		Battlefield.ResumeVoyages();

		// Склади вже з товарами (Building.Restore); тепер — скарбниця, а зі старого збереження — увесь склад у Ратушу.
		RecalculateStorage();
		Stock.Restore(save.Stock);
		_hud?.RestoreAdvisor(save.Advisor);
		GD.Print($"[збереження] відновлено: день {Day}, будівель {World.Buildings.Count}, жителів {_townies.Count}, воїнів {units.Count}");
		// Для перевірки: --resave-to=user://… одразу знову знімає відновлене місто — файл має збігтися зі збереженим.
		if (CommandLine.Value("--resave-to") is { } resave)
			CaptureSave().Write(resave);
	}
}
