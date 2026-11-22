using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Military;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Штучний гравець: працівники для науки й війська, кого вчити в Курені, кузня, напад.
/// Школа, табори й військові майстерні отримують працівників першими — з вільних або з другорядного виробництва,
/// і лише тоді, коли є з чого працювати (<see cref="WantedWorkers"/>). Напад — коли загін зібрано; якщо до цілі
/// допливе чайка, спершу на неї сідає десант, і вона висаджує його під ціллю. За річку без бродів — лише десантом.
/// </summary>
public partial class AiPlayer
{
	/// <summary>Скільки думок чекати, поки десант сяде на чайку, перш ніж рушити без решти.</summary>
	private const int SeatingThoughts = 15;

	/// <summary>Чайки, на які сідає десант, і куди вони його повезуть.</summary>
	private (List<Unit> Chaikas, Building Target, int Waited)? _landing;

	/// <summary>
	/// Скільки воїнів збирає, перш ніж напасти: що важча гра, то раніше й частіше нападає. З «Великими боями» — удвічі
	/// більше (до 36): рідше, зате справді великі бої, а не щоденні сутички по троє.
	/// </summary>
	private int SquadSize
	{
		get
		{
			int squad = _colony.Rules.Difficulty switch
			{
				Campaign.Difficulty.Easy => 5 + _colony.Day / 10,
				Campaign.Difficulty.Hard => 3 + _colony.Day / 15,
				_ => 3 + _colony.Day / 12,
			};
			return _colony.Rules.HasBigBattles ? Mathf.Min(36, squad * 2) : Mathf.Min(12, squad);
		}
	}

	/// <summary>Перший напад — не раніше цього дня: людина встигає звести місто й табір.</summary>
	private int FirstAttackDay => _colony.Rules.Difficulty switch
	{
		Campaign.Difficulty.Easy => 12,
		Campaign.Difficulty.Hard => 5,
		_ => 8,
	};

	private IEnumerable<Unit> Army => _colony.Battlefield.AllUnits.Where(u => u.Team == _colony.Team && u.IsWarrior);

	// ── Працівники ─────────────────────────────────────────────────────────────

	/// <summary>Кому працівники потрібніші за все інше — у порядку важливості; решту розставляє CityKeeper.</summary>
	private static int Priority(string id) => id switch
	{
		School => 0,
		"barracks" => 1,
		"shipyard" => 2,
		"foundry" => 3,
		"powder_mill" => 4,
		"saltpeter_works" => 5,
		"stud_farm" => 6,
		// Повна корчма (усі кобзарі вдома й усі працівники) щодня може наварити меду — медовуха для школи.
		"tavern" => 7,
		_ => -1,
	};

	private static bool IsPriority(Building building) => Priority(building.Def.Id) >= 0;

	/// <summary>
	/// Скільки працівників цій будівлі треба зараз: школі — скільки є медовухи й золота на очки науки; табору — один,
	/// коли є з чого вчити обраного воїна й місце в залозі; майстерням — один, поки їхнього товару мало.
	/// </summary>
	private int WantedWorkers(Building building)
	{
		var stock = _colony.Stock;
		bool Has(ProductionDef p) => p.InputCosts.All(kv => stock.Get(kv.Key) >= kv.Value);
		var productions = building.LevelDef.Productions;
		switch (building.Def.Id)
		{
			case School:
				if (_colony.ResearchLevel >= _colony.ResearchCap)
					return 0;
				// Скільки очок науки оплатить запас: на кожне — увесь рецепт школи (золото й медовуха з даних).
				var research = productions.First(p => p.IsResearch);
				return Mathf.Min(building.MaxAssigned,
					research.InputCosts.Select(kv => stock.Get(kv.Key) / Mathf.Max(kv.Value, 1)).DefaultIfEmpty(building.MaxAssigned).Min());
			case "barracks":
				var recruit = productions[building.ChoiceIndex % productions.Count];
				return Has(recruit) && stock.Get(ResourceType.Bread) >= MinBreadForTroops && _colony.HasGarrisonRoom(building)
					&& _colony.HasRoomFor(building, recruit) ? 1 : 0;
			case "shipyard":
				// Суперник за річкою — без чайок до нього не дістатись: їх треба більше.
				return Has(productions[0]) && _colony.HasGarrisonRoom(building)
					&& _colony.Battlefield.Chaikas(_colony.Team).Count() < (RivalsOverseas ? 2 : 1) + Townies / 20 ? 1 : 0;
			case "foundry":
				return Has(productions[0]) && stock.Get(ResourceType.Cannon) < 3 ? 1 : 0;
			case "powder_mill":
				return Has(productions[0]) && stock.Get(ResourceType.Gunpowder) < 8 ? 1 : 0;
			case "saltpeter_works":
				return stock.Get(ResourceType.Saltpeter) < 8 ? 1 : 0;
			case "stud_farm":
				return stock.Get(ResourceType.Horse) < 4 ? 1 : 0;
			case "tavern":
				// Спершу кобзарі в залогу (у бій суперник їх не бере — вони сидять удома), далі — усі працівники:
				// повна корчма варить мед (Colony.IsTavernFull).
				if (_colony.HasGarrisonRoom(building))
					return Has(productions[0]) && stock.Get(ResourceType.Bread) >= MinBreadForTroops + 2 ? 1 : 0;
				return building.MaxAssigned;
			default:
				return building.MaxAssigned;
		}
	}

	/// <summary>Чи можна CityKeeper'ові ставити сюди вільного жителя: у пріоритетні — лише стільки, скільки їм треба.</summary>
	private bool AcceptsWorker(Building building) => !IsPriority(building) || building.Assigned.Count < WantedWorkers(building);

	/// <summary>
	/// Школа, табір, верф і майстерні: зайві працівники (нема з чого працювати) ідуть геть, бракує — беремо вільного
	/// чи забираємо з другорядного виробництва (не з їжі). За раз — одна зміна, щоб жителі не бігали туди-сюди.
	/// </summary>
	private void StaffPriority()
	{
		foreach (var building in Own.Where(b => b.State == BuildingState.Active && IsPriority(b)).OrderBy(b => Priority(b.Def.Id)).ToList())
		{
			int want = WantedWorkers(building);
			if (building.Assigned.Count > want)
			{
				_colony.RemoveWorker(building);
				return;
			}
			if (building.Assigned.Count == want)
				continue;
			if (!_colony.Townies.Any(t => t.IsFree))
			{
				if (Donor() is not { } donor)
					return;
				_colony.RemoveWorker(donor);
			}
			_colony.AddWorker(building);
			return;
		}
	}

	/// <summary>
	/// Звідки забрати працівника: з того, чого вдосталь (каменя, дерева, борошна понад запас), — не з їжі, не з пріоритетних
	/// і не з того, чий товар зараз потрібен на будівлю (каменоломня, коли збираємо камінь на школу).
	/// </summary>
	private Building? Donor()
	{
		var stock = _colony.Stock;
		var needed = Needed();
		bool Short(ProductionDef p) => !p.IsUnit && !p.IsResearch && stock.Get(p.OutputType) < needed.GetValueOrDefault(p.OutputType);
		string[] spare = { "quarry", "lumberman", "windmill", StorageShed, "tavern", "forge" };
		return Own.Where(b => b.State == BuildingState.Active && b.Assigned.Count > 0 && !IsPriority(b)
				&& !b.LevelDef.Productions.Any(Short)
				&& (spare.Contains(b.Def.Id) || b.LevelDef.Productions.Any(p => !p.IsUnit && !p.IsResearch && stock.Get(p.OutputType) >= 2 * Keep)))
			.OrderByDescending(b => b.Assigned.Count).FirstOrDefault();
	}

	// ── Кого вчити ─────────────────────────────────────────────────────────────

	/// <summary>
	/// Курінь обирає воїна: гармаш, коли є гармата й порох (до п'ятої частини війська), вершник, коли є кінь (до третини),
	/// характерник на Курені 2-го рівня (один на Курінь), інакше козак. Обраного не міняємо, поки його є з чого вчити, —
	/// хіба що козака на рідшого воїна.
	/// </summary>
	private void ChooseRecruits()
	{
		var army = Army.ToList();
		int total = army.Count;
		int gunners = army.Count(u => u.Stats.TypeId == UnitIds.Gunner);
		int cavalry = army.Count(u => u.Stats.TypeId == UnitIds.Cavalry);
		var stock = _colony.Stock;
		bool Has(ProductionDef p) => p.InputCosts.All(kv => stock.Get(kv.Key) >= kv.Value);

		foreach (var barracks in Own.Where(b => b.State == BuildingState.Active && b.Def.Id == "barracks" && b.Def.IsChoice))
		{
			var productions = barracks.LevelDef.Productions;
			ProductionDef? Of(string unit) => productions.FirstOrDefault(p => p.Unit == unit);
			string want = Of(UnitIds.Gunner) is { } g && Has(g) && gunners < 1 + total / 5 ? UnitIds.Gunner
				: Of(UnitIds.Cavalry) is { } c && Has(c) && cavalry < 1 + total / 3 ? UnitIds.Cavalry
				: Of(UnitIds.Kharakternyk) is { } k && Has(k) && _colony.HasRoomFor(barracks, k) && stock.Get(ResourceType.Gold) >= 25 ? UnitIds.Kharakternyk
				: UnitIds.Cossack;
			var current = productions[barracks.ChoiceIndex % productions.Count];
			if (current.Unit == want || (Has(current) && current.Unit != UnitIds.Cossack))
				continue;
			int index = productions.FindIndex(p => p.Unit == want);
			if (index >= 0)
				_colony.SetChoice(barracks, index);
		}
	}

	/// <summary>Кузня кує зброю, коли її мало (козакам і вершникам), інакше — інструменти; бракує інструментів на будівлю — їх.</summary>
	private void ArmForge()
	{
		int toolsNeeded = Needed().GetValueOrDefault(ResourceType.Tools);
		bool needWeapons = _colony.Stock.Get(ResourceType.Weapons) < 4 && _colony.Stock.Get(ResourceType.Tools) >= toolsNeeded;
		foreach (var forge in Own.Where(b => b.Def.IsChoice && b.LevelDef.Productions.Any(p => p.OutputType == ResourceType.Weapons)))
		{
			var productions = forge.LevelDef.Productions;
			int want = productions.FindIndex(p => p.OutputType == (needWeapons ? ResourceType.Weapons : ResourceType.Tools));
			if (want >= 0 && forge.ChoiceIndex % productions.Count != want)
				_colony.SetChoice(forge, want);
		}
	}

	// ── Напад ──────────────────────────────────────────────────────────────────

	/// <summary>
	/// Зібрав загін і своїх атак немає — на найближчу слабко захищену чужу будівлю (не стіну). Є вільна чайка, що допливе
	/// до цілі, — спершу саджає на неї десант (<see cref="ContinueLanding"/>). Ціль за річкою (суходолом не дійти) —
	/// лише десантом: сідають на всі вільні чайки, що туди допливуть, а пішим там робити нічого.
	/// </summary>
	private void TryAttack()
	{
		if (_landing is { } landing)
		{
			ContinueLanding(landing);
			return;
		}
		var battlefield = _colony.Battlefield;
		var team = _colony.Team;
		if (_colony.Day < FirstAttackDay || battlefield.Fights.Any(f => f.AttackerTeam == team))
			return;
		var squad = battlefield.Available(team).Where(u => u.IsWarrior).ToList();
		if (squad.Count < SquadSize)
			return;
		// Посадка — лише там, де дії виконуються одразу (у мережевій грі бот автоперевірки шле накази, і посадка
		// стала б через кілька ходів — він просто йде пішки, а за річку не йде зовсім).
		bool canSeat = !Net.Lockstep.ShouldSend(team);
		var boats = EmptyDockedChaikas().ToList();
		if (PickTarget(squad, canSeat ? boats : new List<Unit>()) is not { } target)
			return;

		bool overland = Overland(target);
		if (canSeat)
		{
			// Суходолом — одна чайка з десантом обходить оборону з води; за річку — усі, скільки влізе.
			var carriers = boats.Where(c => battlefield.CanLandNear(c, target)).Take(overland ? 1 : boats.Count).ToList();
			foreach (var chaika in carriers)
			{
				foreach (string type in Battlefield.SeatOrder.Where(t => t != UnitIds.Kobzar))
				{
					for (int i = 0; i < chaika.Stats.Capacity && battlefield.Seat(chaika, type) is null; i++)
					{
					}
				}
			}
			carriers.RemoveAll(c => c.Passengers.Count == 0);
			if (carriers.Count > 0)
			{
				_landing = (carriers, target, 0);
				return;
			}
		}
		if (overland)
			Dispatch(target, boats, onFoot: true);
	}

	private IEnumerable<Unit> EmptyDockedChaikas()
	{
		var battlefield = _colony.Battlefield;
		return battlefield.Chaikas(_colony.Team).Where(c => battlefield.DutyOf(c) == ChaikaDuty.Docked && c.Passengers.Count == 0);
	}

	/// <summary>Чи дійти до будівлі від своєї Ратуші пішки (не за річкою).</summary>
	private bool Overland(Building building) => _colony.Map.SameLand(_colony.GuildHall!.GlobalPosition, building.GlobalPosition);

	/// <summary>Десант сів (чи чекали досить) — чайки пливуть висаджувати; суходолом решта загону йде пішки.</summary>
	private void ContinueLanding((List<Unit> Chaikas, Building Target, int Waited) landing)
	{
		var (chaikas, target, waited) = landing;
		var battlefield = _colony.Battlefield;
		chaikas.RemoveAll(c => !IsInstanceValid(c) || !c.IsAlive);
		if (chaikas.Count == 0 || !IsInstanceValid(target) || target.Faction == _colony.Team)
		{
			_landing = null;
			return;
		}
		if (chaikas.Exists(battlefield.IsSeating) && waited < SeatingThoughts)
		{
			_landing = (chaikas, target, waited + 1);
			return;
		}
		_landing = null;
		Dispatch(target, chaikas, onFoot: Overland(target));
	}

	/// <summary>Посилає на ціль чайки й (onFoot) усіх вільних воїнів пішки.</summary>
	private void Dispatch(Building target, IEnumerable<Unit> chaikas, bool onFoot)
	{
		var team = _colony.Team;
		var squad = onFoot ? _colony.Battlefield.Available(team).Where(u => u.IsWarrior).ToList() : new List<Unit>();
		var counts = squad.GroupBy(u => u.Stats.TypeId).Select(g => (g.Key, g.Count())).ToList();
		var boats = chaikas.ToList();
		if (_colony.Battlefield.Dispatch(target, team, counts, boats))
			GD.Print($"[суперник] {team} іде на «{target.LevelDef.Name}» ({target.Faction}): {squad.Count}"
				+ (boats.Count > 0 ? $", чайок {boats.Count} (десант {boats.Sum(b => b.Passengers.Count)})" : ""));
	}

	/// <summary>Скільки чужих будівель за річкою перевіряти, чи допливе туди чайка (пошук шляху водою — недешевий).</summary>
	private const int OverseasChecks = 4;

	/// <summary>
	/// Ціль — та, що ближче й слабше захищена; де захисників більше, ніж піде на неї, — не йдемо. За річкою — лише та,
	/// до якої допливе вільна чайка, а йде на неї стільки, скільки сяде в чайки.
	/// </summary>
	private Building? PickTarget(List<Unit> squad, List<Unit> boats)
	{
		var center = _colony.GuildHall!.GlobalPosition;
		int seats = Mathf.Min(boats.Sum(b => b.Stats.Capacity), squad.Count(u => u.Stats.BoatSlots > 0));
		int overseasChecked = 0;
		foreach (var (building, _) in _colony.Buildings
			.Where(b => b.Faction != _colony.Team && !b.IsStructure)
			.Select(b => (Building: b, Defenders: Defenders(b)))
			.OrderBy(t => t.Building.GlobalPosition.DistanceTo(center) / 10f + t.Defenders * 3f)
			.Where(t => t.Defenders < (Overland(t.Building) ? squad.Count : seats)))
		{
			if (Overland(building))
				return building;
			if (overseasChecked++ >= OverseasChecks)
				break;
			if (boats.Exists(b => _colony.Battlefield.CanLandNear(b, building)))
				return building;
		}
		return null;
	}

	/// <summary>Чи живе десь суперник на іншому березі: тоді без чайок до нього не дістатися, і верфі треба більше.</summary>
	private bool RivalsOverseas => _colony.Buildings.Any(b => b.Def.Id == BuildingIds.GuildHall && b.Faction != _colony.Team
		&& b.Faction.IsPlayer() && !Overland(b));

	/// <summary>Скільки чужих воїнів стоїть біля будівлі (хто її боронитиме).</summary>
	private int Defenders(Building building)
	{
		const float Radius = 10f;
		int count = 0;
		foreach (var unit in _colony.Battlefield.Units)
		{
			if (unit.Team == building.Faction && unit.IsWarrior && unit.GlobalPosition.DistanceTo(building.GlobalPosition) <= Radius)
				count++;
		}
		return count;
	}
}
