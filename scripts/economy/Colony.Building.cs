using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Audio;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Net;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Military;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Будівництво: де можна ставити, ліміти, нова будівля (<see cref="TryPlace"/>) і спільна для всіх шляхів реєстрація
/// (<see cref="RegisterBuilding"/>), покращення, знесення й руйнування (<see cref="RemoveBuilding"/>), готова будівля,
/// склади, втрата будівлі.
/// </summary>
public partial class Colony
{
	public bool IsDisabled(BuildingDef def) => _disabled.Contains(def.Id);

	public int CountOf(BuildingDef def) => Own.Count(b => b.Def == def);

	/// <summary>
	/// Скільки таких будівель можна мати зараз (за рівнем Ратуші); null — без ліміту
	/// (необмежене будівництво вільної гри; Ратуша однаково одна — це серце міста).
	/// </summary>
	public int? MaxCountOf(BuildingDef def) =>
		Rules.UnlimitedBuilding && def.Id != BuildingIds.GuildHall && !def.RoyalOnly ? null : def.MaxCountAt(GuildLevel);

	/// <summary>
	/// Чи можна вибрати будівлю в меню. Як у референсі: ставити можна й без матеріалів — майданчик чекає,
	/// а будівельники несуть зі складів, щойно товар з'явиться. Тож ціна тут не перевіряється.
	/// </summary>
	public bool CanStartPlacing(BuildingDef def) => GuildHall is not null && IsAvailable(def, out _);

	/// <summary>
	/// Чи можна таку будівлю ставити взагалі — без місця й ціни: не коронна, не заборонена місією,
	/// наука є й ліміт не вичерпано. Чого не можна, того немає в меню будівництва.
	/// </summary>
	public bool IsAvailable(BuildingDef def, out string reason)
	{
		int? maxCount = MaxCountOf(def);
		reason = def.RoyalOnly ? Text.Tr("Це будує лише Корона")
			: IsDisabled(def) ? Text.Tr("У цій місії це будувати не можна")
			: def.Levels[0].Research > ResearchLevel
				? Text.Tr("Потрібна наука рівня {0} (зараз {1}). Науку дає Братська школа", def.Levels[0].Research, ResearchLevel)
			: maxCount is null || CountOf(def) < maxCount ? ""
			: GuildLevel < def.MaxCount.Count ? Text.Tr("Найбільше {0}. Покращте Ратушу — буде більше", maxCount)
			: Text.Tr("Найбільше {0}", maxCount);
		return reason == "";
	}

	public bool Validate(BuildingDef def, Vector2I tile, out string reason)
	{
		if (!IsAvailable(def, out reason) || !CheckSite(def, tile, out reason))
			return false;
		return reason == "";
	}

	/// <summary>
	/// Де можна поставити Ратушу, якщо місія задала старт (суходіл, куди від нього дійти пішки); null — будь-де.
	/// Задає <see cref="GameLoader"/>, коли карта вже є.
	/// </summary>
	internal HashSet<Vector2I>? HallLand { get; set; }

	/// <summary>Чи підходить клітинка за місцевістю — без лімітів, науки й ціни.</summary>
	internal bool CheckSite(BuildingDef def, Vector2I tile, out string reason)
	{
		reason = !Map.InBounds(tile) ? Text.Tr("За межами карти")
			: World.ByTile.ContainsKey(tile) ? Text.Tr("Місце зайняте")
			: def.Placement == Placement.Rock && Map.TerrainAt(tile) != Terrain.Rock ? Text.Tr("Каменоломня ставиться тільки на скелі")
			: def.Placement != Placement.Rock && Map.TerrainAt(tile) != Terrain.Grass ? Text.Tr("Тут можна будувати лише на траві")
			: def.Placement == Placement.Shore && !Map.IsShore(tile) ? Text.Tr("Рибальська хата має стояти на березі")
			: def.Placement == Placement.NearForest && !Map.HasForestNear(tile, Balance.ForestRadius) ? Text.Tr("Поруч немає лісу")
			: def.Id == BuildingIds.GuildHall && HallLand is { } land && !land.Contains(tile) ? Text.Tr("Ратушу — на своєму березі, біля старту")
			: "";
		return reason == "";
	}

	public bool TryPlace(BuildingDef def, Vector2I tile)
	{
		if (!Validate(def, tile, out string reason))
		{
			_hud?.ShowMessage(reason);
			return false;
		}
		// Мережева гра: свій гравець не ставить сам, а віддає наказ — поставлять усі пристрої разом.
		if (Lockstep.ShouldSend(Team))
		{
			Lockstep.Send(new PlaceCommand(Team, def.Id, tile));
			Controls?.OnPlaced(def);
			return true;
		}

		// Наперед нічого не платиться: будівельники візьмуть кожну одиницю зі складу, коли понесуть.
		// Будівля — сторони міста, що її ставить (суперники в протистоянні — свої).
		var building = NewBuilding(def, tile, Team);
		RegisterBuilding(building);
		RefreshWalls(tile);
		Controls?.OnPlaced(def);

		if (def.Id == BuildingIds.GuildHall)
			OnGuildHallPlaced(building);
		return true;
	}

	/// <summary>Нова будівля сторони faction на клітинці tile: визначення, черга матеріалів першого рівня; ще поза деревом.</summary>
	private Building NewBuilding(BuildingDef def, Vector2I tile, Team faction, Vector2[]? trace = null)
	{
		var building = new Building { Trace = trace };
		building.Setup(def, tile, Map.TileSize, Balance.MaxBuilders);
		if (faction != Team.Cossacks)
			building.SetFaction(faction);
		return building;
	}

	/// <summary>
	/// Будівля стає на карту — однаково для нової (<see cref="TryPlace"/>), готової (<see cref="PlaceInstant"/>) і
	/// відновленої зі збереження: дитина цього міста (її _Ready ставить модель, займає клітинку, рівняє терасу), у
	/// реєстрі світу й на своїй клітинці, з сигналами добудови й руйнування. readyLevel — будівля одразу готова на цьому
	/// рівні: рівні проходить тут, до підписки на сигнали, тож її проміжні Complete місто не обробляє — готову обробить
	/// один раз той, хто ставить. Сусідні стіни теж змикає той, хто ставить: збереження — коли стануть усі будівлі.
	/// </summary>
	private void RegisterBuilding(Building building, int? readyLevel = null)
	{
		building.Position = Map.TileGround(building.Tile);
		AddChild(building);
		if (readyLevel is { } level)
		{
			building.Complete();
			while (building.Level < Mathf.Min(level, building.Def.Levels.Count))
			{
				building.StartUpgrade();
				building.Complete();
			}
		}
		building.Completed += World.OnBuildingCompleted;
		building.Destroyed += World.OnStructureDestroyed;
		World.Buildings.Add(building);
		World.ByTile[building.Tile] = building;
	}

	/// <summary>
	/// Будівля сходить з карти — однаково для знесеної (<see cref="Demolish"/>) і зруйнованої (<see cref="HandleDestroyed"/>):
	/// з реєстру світу й клітинки, прохід вільний (воїни шукають шлях наново, місто перевіряє, чи не замкнене стіною),
	/// сусідні стіни змикаються без неї, вибір з неї знято; клітинку звільняємо одразу, вузол — SimNode.Remove. Що робити
	/// з тими, хто в ній жив чи працював, вирішує той, хто знімає: від того, до цього кроку чи після, залежить, кого
	/// бачить перевірка замкненого міста.
	/// </summary>
	private void RemoveBuilding(Building building)
	{
		World.Buildings.Remove(building);
		World.ByTile.Remove(building.Tile);
		Map.SetBlocked(building.Tile, wall: false, gateOwner: null);
		Battlefield?.PathsChanged();
		CheckEnclosure();
		RefreshWalls(building.Tile);
		Controls?.Forget(building);
		building.ReleaseGround();
		SimNode.Remove(building);
	}

	/// <summary>Ратуша стоїть: приходять перші жителі, резерв кампанії й стартовий загін місії.</summary>
	private void OnGuildHallPlaced(Building hall)
	{
		GuildHall = hall;
		if (hall.State == BuildingState.Construction)
			hall.Complete();
		int townies = GameSession.Instance.Mission?.StartTownies ?? Balance.Start.Townies;
		for (int i = 0; i < townies; i++)
			SpawnTownie(hall.GlobalPosition, null);
		_hud?.ShowMessage(Text.Tr("Збудуйте хату, щоб поселити жителів"));
		SpawnReserve(hall);
		foreach (var (unitId, count) in GameSession.Instance.Mission?.Army ?? new())
		{
			for (int i = 0; i < count; i++)
				Battlefield.SpawnUnit(Team, unitId, hall);
		}
		if (Rules.RichStart)
			ApplyRichStart(hall);
	}

	public bool CanUpgrade(Building building, out string reason)
	{
		var next = building.NextLevel;
		// Рівень коронної застави задає місія; захоплену гравець (і суперник ШІ) не покращує.
		reason = building.Faction != Team ? Text.Tr("Це не наша будівля")
			: building.Def.RoyalOnly ? Text.Tr("Коронну заставу не покращують")
			: next is null ? Text.Tr("Максимальний рівень")
			: building.State != BuildingState.Active ? Text.Tr("Спершу треба добудувати")
			: next.Research > ResearchLevel ? Text.Tr("Потрібна наука рівня {0}", next.Research)
			: "";
		return reason == "";
	}

	public bool Upgrade(Building building)
	{
		if (!CanUpgrade(building, out string reason))
		{
			_hud?.ShowMessage(reason);
			return false;
		}
		if (Lockstep.ShouldSend(Team))
		{
			Lockstep.Send(new UpgradeCommand(Team, building.Tile));
			return true;
		}

		// Працівники стають вільними; будівельників на майданчик призначить AssignBuilders.
		// Як і будівництво: матеріали будівельники беруть зі складів, коли понесуть.
		foreach (var worker in building.Assigned.ToList())
			Unassign(worker);
		building.StartUpgrade();
		UpdateBlocking(building);
		RecalculateStorage();
		return true;
	}

	public bool CanDemolish(Building building, out string reason)
	{
		reason = building.Faction != Team ? Text.Tr("Це не наша будівля")
			: building == GuildHall ? Text.Tr("Ратушу знести не можна — це серце міста")
			: Battlefield.FightAt(building) is not null ? Text.Tr("Тут іде бій")
			: "";
		return reason == "";
	}

	/// <summary>
	/// Як у референсі: будівлю розбирають без відшкодування. Працівники вільні, мешканці — безхатні,
	/// жінки йдуть геть, воїни гарнізону переходять до Ратуші. Товари знесеного складу пропадають.
	/// </summary>
	public bool Demolish(Building building)
	{
		if (!CanDemolish(building, out string reason))
		{
			_hud?.ShowMessage(reason);
			return false;
		}
		if (Lockstep.ShouldSend(Team))
		{
			Lockstep.Send(new DemolishCommand(Team, building.Tile));
			return true;
		}

		// Мешканців і працівників — до RemoveBuilding: перевірка замкненого міста бачить працівників уже на порозі, а
		// господинь цієї хати — уже без них.
		foreach (var worker in building.Assigned.ToList())
			Unassign(worker);
		foreach (var resident in building.Residents)
			resident.Home = null;
		foreach (var townette in building.Townettes)
		{
			_townettes.Remove(townette);
			SimNode.Remove(townette);
		}
		foreach (var unit in Battlefield.AllUnits.Where(u => u.Home == building))
			unit.Home = GuildHall;

		RemoveBuilding(building);
		// До перерахунку складів: склад, що випав з переліку, свої товари втрачає. Що несли зняті працівники, уже тут.
		bool hadGoods = !building.Goods.IsEmpty;
		RecalculateStorage();
		_hud?.ShowMessage(hadGoods
			? Text.Tr("«{0}» знесено. Товари, що там лежали, пропали", building.LevelDef.Name)
			: Text.Tr("«{0}» знесено", building.LevelDef.Name));
		return true;
	}

	/// <summary>Будівлю добудовано чи покращено (кличе World — місто її теперішнього власника).</summary>
	internal void HandleCompleted(Building building)
	{
		UpdateBlocking(building);
		if (building.Faction != Team)
			return;

		// Дзвіночок, коли будівельники закінчили (а не при захопленні — там свій звук).
		if (building.Assigned.Count > 0)
			AudioManager.Play(Sound.Chime, building.GlobalPosition);
		foreach (var builder in building.Assigned.ToList())
			Unassign(builder);

		if (building.LevelDef.Housing > 0)
			House(building);

		for (int i = 0; i < building.LevelDef.Workers; i++)
		{
			if (NearestFree(building.GlobalPosition) is { } worker)
				Assign(building, worker);
		}

		RecalculateStorage();
	}

	/// <summary>
	/// Діючі склади й місткість кожного: Ратуша — базова місткість, комора — свій бонус рівня. Черга оплати — Ратуша,
	/// далі ближчі до неї.
	/// Склад, що перестав діяти (знесено, захоплено), втрачає товари. without — будівля, яку місто саме втрачає: вона ще
	/// числиться за ним (власника міняють після), але її склад уже не його.
	/// </summary>
	private void RecalculateStorage(Building? without = null)
	{
		// GuildHall ще може бути не задано (готова Ратуша рахує склади, щойно стала), тож — за id.
		static bool IsHall(Building b) => b.Def.Id == BuildingIds.GuildHall;
		var storages = Own.Where(b => b != without && b.IsOperational && (b.Def.IsStorage || b.Def.KeptResource is not null)).ToList();
		var hall = storages.FirstOrDefault(IsHall)?.GlobalPosition ?? Vector3.Zero;
		storages = storages
			.OrderBy(b => !IsHall(b))
			.ThenBy(b => b.Def.KeptResource is not null)
			.ThenBy(b => b.GlobalPosition.DistanceSquaredTo(hall))
			.ToList();
		// Коні — лише в стайні: звичайні склади товарів зі своїми складами не беруть.
		var kept = Balance.Buildings.Where(b => b.KeptResource is not null).Select(b => b.KeptResource!.Value).ToHashSet();
		foreach (var storage in storages)
		{
			storage.Goods.Cap = (IsHall(storage) ? Balance.BaseStorageCap : 0) + storage.LevelDef.StorageBonus;
			storage.Goods.Position = storage.GlobalPosition;
			storage.Goods.Only = storage.Def.KeptResource;
			storage.Goods.Kept = kept;
		}
		Stock.SetStores(storages.Select(b => b.Goods));
	}

	/// <summary>Втрачена будівля: працівники вільні, мешканці — безхатні, жінки йдуть геть.</summary>
	internal void LoseBuilding(Building building)
	{
		foreach (var worker in building.Assigned.ToList())
			Unassign(worker);
		foreach (var resident in building.Residents)
			resident.Home = null;
		building.Residents.Clear();
		foreach (var townette in building.Townettes)
		{
			_townettes.Remove(townette);
			SimNode.Remove(townette);
		}
		building.Townettes.Clear();

		// Інакше взятий склад лишався б і в переліку цього міста: два міста брали б з одного складу.
		RecalculateStorage(without: building);
	}

	/// <summary>Стіну, вежу чи браму зруйновано (кличе World — місто власника, коронних — місто гравця).</summary>
	internal void HandleDestroyed(Building building)
	{
		// Стіну б'ють кілька нападників за такт — сигнал приходить і по вже знятій.
		if (!World.Buildings.Contains(building))
			return;

		RemoveBuilding(building);
		// Працівників — після: перевірка замкненого міста бачить їх ще всередині, на клітинці, що вже стала прохідною.
		foreach (var worker in building.Assigned.ToList())
			Unassign(worker);

		// Про кожну колоду частоколу не повідомляємо — лише про проломи, не частіше ніж раз на кілька секунд.
		bool plainWall = building.LevelDef.Blocking && !building.IsThreat;
		ulong now = Time.GetTicksMsec();
		if (!plainWall || now - _lastWallMessageMs > WallMessageCooldownMs)
		{
			if (plainWall)
				_lastWallMessageMs = now;
			_hud?.ShowMessage(building.Faction == Team
				? Text.Tr("Ворог зруйнував «{0}»!", building.LevelDef.Name)
				: plainWall ? Text.Tr("Частокіл Корони пробито!") : Text.Tr("«{0}» Корони зруйновано!", building.LevelDef.Name), 4f);
		}
	}

	/// <summary>Будівля, якій належать ці запаси (Ратуша, комора): жителі несуть товари до її дверей.</summary>
	public Building? StorageBuilding(Store store) => World.Buildings.FirstOrDefault(b => b.Goods == store);
}
