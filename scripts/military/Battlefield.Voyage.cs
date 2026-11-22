using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Похід чайки з десантом: посадка, плавання до цілі, висадка, бій, повернення на борт і додому; загибель чайки.
/// </summary>
public partial class Battlefield
{
	private enum VoyageStage
	{
		/// <summary>Чайка стоїть, посаджені йдуть до неї й сідають (без ліку часу).</summary>
		Seating,
		/// <summary>Чайка з десантом пливе до бою.</summary>
		Sailing,
		/// <summary>Десант на березі б'ється, чайка чекає поруч.</summary>
		Ashore,
		/// <summary>Бій скінчився: десант іде до місця висадки й сідає.</summary>
		Reboarding,
		/// <summary>Чайка везе десант додому.</summary>
		Returning,
	}

	private sealed class Voyage
	{
		public Voyage(Unit chaika) => Chaika = chaika;

		public Unit Chaika { get; }
		/// <summary>Куди везуть десант.</summary>
		public Building? Target { get; set; }
		public VoyageStage Stage { get; set; }
		/// <summary>Берег, де десант сідає чи де висадився.</summary>
		public Vector3 Pier { get; set; }
		public float Timer { get; set; }
	}

	/// <summary>
	/// Рейси в порядку, в якому їх почали: у цьому порядку їх обходить такт, а від нього залежить порядок кидків (хто
	/// куди стане на березі). Тому список, а не словник: порядку обходу словника .NET не обіцяє. Рейсів одиниці, тож
	/// пошук — простим циклом (<see cref="VoyageOf"/>).
	/// </summary>
	private readonly List<Voyage> _voyages = new();

	private readonly List<Voyage> _voyagesNow = new();

	private int VoyageIndex(Unit chaika)
	{
		for (int i = 0; i < _voyages.Count; i++)
		{
			if (_voyages[i].Chaika == chaika)
				return i;
		}
		return -1;
	}

	/// <summary>Рейс цієї чайки; немає — null.</summary>
	private Voyage? VoyageOf(Unit chaika)
	{
		int index = VoyageIndex(chaika);
		return index >= 0 ? _voyages[index] : null;
	}

	/// <summary>Новий рейс чайки: замість її теперішнього — на тому самому місці в черзі, інакше — у кінець.</summary>
	private void SetVoyage(Voyage voyage)
	{
		int index = VoyageIndex(voyage.Chaika);
		if (index >= 0)
			_voyages[index] = voyage;
		else
			_voyages.Add(voyage);
	}

	private void RemoveVoyage(Unit chaika)
	{
		int index = VoyageIndex(chaika);
		if (index >= 0)
			_voyages.RemoveAt(index);
	}

	/// <summary>
	/// Чи зайнятий воїн перевезенням: посаджений на чайку (на борту чи йде до неї) або чайка в поході.
	/// Чайка, що стоїть і чекає своїх посаджених, вільна — її можна послати.
	/// </summary>
	private bool OnVoyage(Unit unit) =>
		unit.Carrier is not null || VoyageOf(unit) is { } voyage && voyage.Stage != VoyageStage.Seating;

	/// <summary>Чи допливе чайка з десантом до берега біля цілі.</summary>
	public bool CanLandNear(Unit chaika, Node3D target) => CanSailTo(chaika, target, LandingReachTiles);

	/// <summary>
	/// Чайка з десантом на борту рушає на target. false — туди не допливе (десант лишається на борту, чайка — вдома).
	/// </summary>
	private bool SendWithLanding(Unit chaika, Building target, bool attack)
	{
		if (!CanLandNear(chaika, target))
		{
			if (chaika.Team == Teams.Local)
				LocalCity.ShowMessage(Text.Tr("Чайка «{0}» туди не допливе — поруч немає води", ShipTitle(chaika)));
			if (!IsSeating(chaika))
				RemoveVoyage(chaika);
			return false;
		}

		// Хто ще чекав сходень удома — лишається, як є: чайка відпливає.
		Unmoor(chaika);
		SetVoyage(new Voyage(chaika) { Target = target, Stage = VoyageStage.Sailing });
		var fight = FightAt(target) ?? StartFight(target, chaika.Team);
		fight.Join(chaika, asAttacker: attack);
		return true;
	}

	/// <summary>Посаджені, що не встигли сісти, коли чайка рушила, ідуть у бій пішки. Повертає, скільки пішло.</summary>
	private int WalkersJoin(Unit chaika, Building target)
	{
		_passengersNow.Clear();
		_passengersNow.AddRange(chaika.Passengers.Where(u => !u.IsAboard));
		foreach (var unit in _passengersNow)
		{
			Release(unit);
			var fight = FightAt(target) ?? StartFight(target, unit.Team);
			fight.Join(unit, asAttacker: target.Faction != unit.Team);
		}
		return _passengersNow.Count;
	}

	/// <summary>Щотику: посадка, висадка біля бою, повернення додому.</summary>
	private void UpdateVoyages(float dt)
	{
		_voyagesNow.Clear();
		_voyagesNow.AddRange(_voyages);
		foreach (var voyage in _voyagesNow)
		{
			if (!IsInstanceValid(voyage.Chaika) || !voyage.Chaika.IsAlive)
				continue;
			switch (voyage.Stage)
			{
				case VoyageStage.Seating:
					SeatArrivals(voyage);
					break;
				case VoyageStage.Sailing:
					TryLand(voyage);
					break;
				case VoyageStage.Reboarding when Gather(voyage, dt):
					SailHome(voyage);
					break;
				case VoyageStage.Returning when !voyage.Chaika.IsMarching && !voyage.Chaika.IsPlayerControlled:
					ArriveHome(voyage);
					break;
			}
		}
	}

	/// <summary>Посадка біля верфі: хто дійшов — у чергу на сходні; хто застряг (не дійти) — іде назад до табору.</summary>
	private void SeatArrivals(Voyage voyage)
	{
		var chaika = voyage.Chaika;
		var mooring = EnsureMooring(chaika, voyage.Pier, WideSearchTiles);
		_passengersNow.Clear();
		_passengersNow.AddRange(chaika.Passengers);
		foreach (var unit in _passengersNow)
		{
			if (unit.IsAboard || unit.Deck is not null || mooring is not null && mooring.Has(unit))
				continue;
			float distance = FlatDistance(unit.GlobalPosition, voyage.Pier);
			if (mooring is not null && (distance <= BoardDistance || !unit.IsMarching && distance <= BoardLooseDistance))
			{
				QueueStepOn(mooring, unit);
			}
			else if (!unit.IsMarching)
			{
				Release(unit);
				GoHome(unit);
				if (chaika.Team == Teams.Local)
					LocalCity.ShowMessage(Text.Tr("{0} не може дійти до чайки «{1}»", unit.Stats.Name, ShipTitle(chaika)));
			}
		}
		ForgetIdleSeating(chaika);
	}

	/// <summary>
	/// Після бою: хто дійшов до берега біля носа чайки — сходнями на борт. true, коли сіли всі або вийшов час
	/// (решта, хто ще не на сходнях, іде додому пішки).
	/// </summary>
	private bool Gather(Voyage voyage, float dt)
	{
		voyage.Timer += dt;
		var chaika = voyage.Chaika;
		var mooring = EnsureReboardMooring(voyage);
		_passengersNow.Clear();
		_passengersNow.AddRange(chaika.Passengers);
		bool waiting = false;
		foreach (var unit in _passengersNow)
		{
			if (unit.IsAboard)
				continue;
			waiting = true;
			if (mooring is null || unit.Deck is not null || mooring.Has(unit))
				continue;
			float distance = FlatDistance(unit.GlobalPosition, voyage.Pier);
			if (distance <= BoardDistance || !unit.IsMarching && distance <= BoardLooseDistance)
				QueueStepOn(mooring, unit);
			else if (!unit.IsMarching)
				unit.MarchTo(voyage.Pier + SimRandom.Offset(0.4f));
		}
		if (!waiting && !IsGangwayBusy(chaika))
			return true;
		if (voyage.Timer < _colony.Balance.Military.BoardingSeconds)
			return false;

		// Час вийшов: хто вже на сходнях — сідає; решта — додому пішки.
		if (mooring is not null && mooring.Walking.Count > 0)
			return false;
		foreach (var unit in _passengersNow.Where(u => !u.IsAboard && u.IsAlive))
		{
			Release(unit);
			GoHome(unit);
		}
		return true;
	}

	/// <summary>
	/// Після бою чайка стоїть носом до берега, де висадила десант; відпливла (гравець повів) — стає носом до берега
	/// знову, ближче до десанту, і той іде туди.
	/// </summary>
	private Mooring? EnsureReboardMooring(Voyage voyage)
	{
		var chaika = voyage.Chaika;
		if (MooringOf(chaika) is { } moored)
			return moored;
		var ashore = chaika.Passengers.Where(u => !u.IsAboard && u.IsAlive).ToList();
		var toward = ashore.Count > 0
			? ashore.Aggregate(Vector3.Zero, (sum, u) => sum + u.GlobalPosition) / ashore.Count
			: chaika.GlobalPosition;
		var mooring = EnsureMooring(chaika, toward, WideSearchTiles);
		if (mooring is null)
			return null;
		voyage.Pier = mooring.Berth.Shore;
		foreach (var unit in ashore.Where(u => u.Fight is null && u.Deck is null))
			unit.MarchTo(voyage.Pier + SimRandom.Offset(0.4f));
		return mooring;
	}

	/// <summary>
	/// Чайка, що допливла до кінця шляху чи вже дістає до цілі пострілом, стає носом до берега з боку цілі
	/// (а не до протилежного берега річки), і десант по одному сходить. Під керуванням гравця — лише за «Висадка».
	/// </summary>
	private void TryLand(Voyage voyage)
	{
		var chaika = voyage.Chaika;
		if (chaika.Fight is not { } fight || chaika.IsPlayerControlled)
			return;
		var site = fight.Site.GlobalPosition;
		bool inReach = DistanceTo(chaika, fight.Site) <= _rules.ArriveRadius + chaika.Stats.Range;
		if (chaika.IsMarching && !inReach)
			return;
		int radius = chaika.IsMarching ? LandingSearchTiles : WideSearchTiles;
		if (FindBerth(chaika, site, radius) is { } berth)
			StartLanding(voyage, berth);
	}

	/// <summary>
	/// Висадка з чайки (гравець натиснув «Висадка», LocalControl; у мережевій грі — наказ LandCommand): чайка стає носом
	/// до найближчого берега (першим ділом — того, що перед носом), і десант по одному сходить у бій. null — висаджує;
	/// інакше — чому ні.
	/// </summary>
	public string? LandFrom(Unit chaika)
	{
		if (!chaika.Passengers.Exists(u => u.IsAboard && !u.Disembarking))
			return Text.Tr("На чайці немає десанту");
		if (VoyageOf(chaika) is not { } voyage)
		{
			// Чайка з десантом на борту б'ється, не пливши в похід (боронила свій берег): висаджує в цей самий бій.
			if (chaika.Fight?.Site is not Building site)
				return Text.Tr("Висаджувати можна лише в бою");
			voyage = new Voyage(chaika) { Target = site, Stage = VoyageStage.Sailing };
			_voyages.Add(voyage);
		}
		if (voyage.Stage is not (VoyageStage.Sailing or VoyageStage.Ashore))
			return Text.Tr("Бій скінчився — десант сідає на борт");
		var ahead = chaika.GlobalPosition + chaika.Facing * 2f * _colony.Map.TileSize;
		if (FindBerth(chaika, ahead, PlayerBerthTiles) is not { } berth)
			return Text.Tr("Підпливіть ближче до берега");
		StartLanding(voyage, berth);
		return null;
	}

	/// <summary>Чайка стає носом до берега; усі, хто на борту, — у чергу на сходні, а зійшовши, — у бій.</summary>
	private void StartLanding(Voyage voyage, Berth berth)
	{
		var chaika = voyage.Chaika;
		voyage.Pier = berth.Shore;
		voyage.Stage = VoyageStage.Ashore;
		var mooring = Moor(chaika, berth);
		_passengersNow.Clear();
		_passengersNow.AddRange(chaika.Passengers.Where(u => u.IsAboard && !u.Disembarking));
		foreach (var unit in _passengersNow)
			QueueStepOff(mooring, unit, u => LandedInto(voyage, u));
		if (chaika.Team == Teams.Local)
		{
			CossackLandings++;
			LocalCity.ShowMessage(Text.Tr("Чайка «{0}» висаджує десант: {1}", ShipTitle(chaika), _passengersNow.Count));
		}
	}

	/// <summary>Десантник зійшов на берег: у бій за ціль походу; бій уже скінчився — назад на чайку (чи додому).</summary>
	private void LandedInto(Voyage voyage, Unit unit)
	{
		if (voyage.Target is { } target && FightAt(target) is { } fight)
		{
			fight.Join(unit, asAttacker: fight.AttackerTeam == unit.Team);
			return;
		}
		if (VoyageOf(voyage.Chaika) == voyage && voyage.Stage == VoyageStage.Reboarding)
		{
			unit.MarchTo(voyage.Pier + SimRandom.Offset(0.4f));
			return;
		}
		GoAshoreHome(unit);
	}

	/// <summary>Бій, у якому була чайка-перевізник, скінчився. true — чайка не йде додому сама.</summary>
	private bool OnVoyageFightEnded(Unit chaika)
	{
		if (VoyageOf(chaika) is not { } voyage)
			return false;

		if (voyage.Stage == VoyageStage.Ashore)
		{
			// Чекає свій десант біля місця висадки; хто ще не зійшов — лишається на борту.
			voyage.Stage = VoyageStage.Reboarding;
			voyage.Timer = 0;
			if (MooringOf(chaika) is { } mooring)
			{
				foreach (var step in mooring.Waiting)
					step.Unit.Disembarking = false;
				mooring.Waiting.RemoveAll(s => s.Off);
			}
			else
				chaika.StopMarching();
			EnsureReboardMooring(voyage);
			return true;
		}

		// Бій скінчився, поки чайка пливла: везе десант назад.
		voyage.Stage = VoyageStage.Returning;
		return false;
	}

	/// <summary>Десантник після бою йде не додому, а до своєї чайки — на берег біля її носа.</summary>
	private bool ReturnToBoat(Unit unit)
	{
		if (unit.Carrier is not { } chaika || VoyageOf(chaika) is not { } voyage
			|| voyage.Stage is not (VoyageStage.Ashore or VoyageStage.Reboarding))
			return false;
		if (voyage.Stage == VoyageStage.Reboarding)
			EnsureReboardMooring(voyage);
		unit.MarchTo(voyage.Pier + SimRandom.Offset(0.4f));
		return true;
	}

	private void SailHome(Voyage voyage)
	{
		var chaika = voyage.Chaika;
		if (chaika.Home is null)
		{
			UnloadAt(voyage, voyage.Pier);
			return;
		}
		Unmoor(chaika);
		voyage.Stage = VoyageStage.Returning;
		chaika.MarchTo(chaika.Home.GlobalPosition + SimRandom.Offset(2.5f));
	}

	/// <summary>Чайка вдома: десант лишається на борту, поки гравець його не висадить.</summary>
	private void ArriveHome(Voyage voyage)
	{
		var chaika = voyage.Chaika;
		RemoveVoyage(chaika);
		int count = chaika.Passengers.Count(u => u.IsAboard);
		if (chaika.Team == Teams.Local && count > 0)
			LocalCity.ShowMessage(Text.Tr("Чайка «{0}» повернулася, на борту: {1}", ShipTitle(chaika), count));
	}

	/// <summary>Чайка без дому: усі з борту — на берег у точці shore і додому; рейс скінчено.</summary>
	private void UnloadAt(Voyage voyage, Vector3 shore)
	{
		var chaika = voyage.Chaika;
		RemoveVoyage(chaika);
		Unmoor(chaika);
		_passengersNow.Clear();
		_passengersNow.AddRange(chaika.Passengers);
		foreach (var unit in _passengersNow)
		{
			if (unit.IsAboard)
				Disembark(unit, shore + SimRandom.Offset(0.8f));
			Release(unit);
			GoHome(unit);
		}
	}

	/// <summary>
	/// Чайка затонула: хто на борту (і чекав сходень) — гине разом із нею. Хто вже на березі чи на сходнях — далі сам:
	/// у бій, куди везли, або додому.
	/// </summary>
	private void Shipwreck(Unit chaika)
	{
		var target = VoyageOf(chaika)?.Target;
		RemoveVoyage(chaika);
		RemoveMooring(chaika);
		_passengersNow.Clear();
		_passengersNow.AddRange(chaika.Passengers);
		var drowned = new List<Unit>();
		foreach (var unit in _passengersNow)
		{
			bool aboard = unit.IsAboard;
			Release(unit);
			if (aboard)
			{
				drowned.Add(unit);
				continue;
			}
			if (unit.Fight is not null)
				continue;
			if (target is not null && FightAt(target) is { } fight && fight.AttackerTeam == unit.Team)
				fight.Join(unit, asAttacker: true);
			else
				GoHome(unit);
		}
		foreach (var unit in drowned)
			unit.LoseHp(unit.Hp);
		if (chaika.Team == Teams.Local && drowned.Count > 0)
			LocalCity.ShowMessage(Text.Tr("Чайка «{0}» затонула разом із десантом: загинуло {1}", ShipTitle(chaika), drowned.Count));
	}

	/// <summary>
	/// Рейси зі збереження. Чайка в бою: десант на борту — пливе висаджуватись, на березі — б'ється й потім сяде.
	/// Чайка не в бою: удома — посаджені сідають (а хто вже сів, сидить), деінде — збирає десант і пливе додому.
	/// </summary>
	public void ResumeVoyages()
	{
		foreach (var chaika in _units.Where(u => u.IsNaval && u.Passengers.Count > 0).ToList())
		{
			var voyage = new Voyage(chaika);
			bool anyAboard = chaika.Passengers.Any(u => u.IsAboard);
			if (chaika.Fight is { } fight)
			{
				SetVoyage(voyage);
				voyage.Target = fight.Site as Building;
				voyage.Stage = anyAboard ? VoyageStage.Sailing : VoyageStage.Ashore;
				voyage.Pier = FindBerth(chaika, fight.Site.GlobalPosition, WideSearchTiles)?.Shore ?? chaika.GlobalPosition;
				// Бій відновлено раніше за посадку — шлях прокладено як для чайки без десанту; тепер — до берега біля цілі.
				if (anyAboard)
					chaika.MarchTo(fight.Site.GlobalPosition + SimRandom.Offset(3f));
				continue;
			}

			bool atHome = chaika.Home is null || DistanceTo(chaika, chaika.Home) <= LaunchTiles * 1.5f * _colony.Map.TileSize;
			bool walking = chaika.Passengers.Exists(u => !u.IsAboard);
			if (atHome && !walking)
				continue; // стоїть удома з десантом на борту
			SetVoyage(voyage);
			voyage.Stage = atHome ? VoyageStage.Seating : VoyageStage.Reboarding;
			var toward = chaika.Passengers.FirstOrDefault(u => !u.IsAboard)?.GlobalPosition ?? chaika.GlobalPosition;
			voyage.Pier = EnsureMooring(chaika, toward, WideSearchTiles)?.Berth.Shore ?? chaika.GlobalPosition;
			foreach (var unit in chaika.Passengers.Where(u => !u.IsAboard && u.Fight is null))
				unit.MarchTo(voyage.Pier + SimRandom.Offset(0.4f));
		}
	}
}
