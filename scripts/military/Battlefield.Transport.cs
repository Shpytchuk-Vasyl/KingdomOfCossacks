using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Net;

namespace KingdomOfCossacks.Military;

/// <summary>Що зараз можна робити з чайкою на її панелі.</summary>
public enum ChaikaDuty
{
	/// <summary>Стоїть: можна садити й висаджувати.</summary>
	Docked,
	/// <summary>Пливе (додому чи на місце) — посадити, коли стане.</summary>
	Moving,
	/// <summary>У поході чи в бою — десант не чіпаємо.</summary>
	Away,
}

/// <summary>
/// Чайка-перевізник. Гравець торкається чайки й садить на неї воїнів: козака й кобзаря — по місцю,
/// гармаша з гарматою — на два, вершник не сідає. Чайка стає носом до берега, посаджені йдуть до неї й по одному
/// сходять на борт (Battlefield.Gangway) і сидять, поки їх не висадять: на борту їх немає серед Units, вони
/// не воюють і не рахуються вільними. Послана в напад чайка пливе з тими, хто на борту, до води біля цілі,
/// стає носом до берега з боку цілі, і десант по одному сходить — і лише тоді йде в бій. Під керуванням гравця
/// чайка сама не висаджує: гравець тисне «Висадка», коли підпливе. Після бою десант так само сідає назад,
/// і чайка везе його додому — він так і лишається на борту. Затонула чайка — гине й десант на борту.
/// </summary>
public partial class Battlefield
{
	private const int LandingSearchTiles = 4;
	/// <summary>Шукати берег ширше, коли чайці далі нікуди пливти (кінець шляху, удома).</summary>
	private const int WideSearchTiles = 7;
	private const float BoardDistance = 1.2f;
	private const float BoardLooseDistance = 4f;
	/// <summary>На скільки клітинок від верфі спускають нову чайку; ближче за півтора такі відстані — вона вдома.</summary>
	private const int LaunchTiles = 6;

	/// <summary>Хто сідає на чайку, у порядку панелі: спершу ті, хто займає одне місце.</summary>
	public static readonly string[] SeatOrder = { UnitIds.Cossack, UnitIds.Kharakternyk, UnitIds.Kobzar, UnitIds.Gunner };

	/// <summary>Воїни на борту чайок — поза _units.</summary>
	private readonly List<Unit> _aboard = new();

	private readonly List<Unit> _passengersNow = new();

	/// <summary>Усі воїни, разом із тими, хто на борту чайок (збереження, гарнізони, панель війська).</summary>
	public IEnumerable<Unit> AllUnits => _units.Concat(_aboard);

	private int LandingReachTiles => Mathf.CeilToInt(_colony.Balance.Military.LandingReach / _colony.Map.TileSize);

	// ── Панель чайки ───────────────────────────────────────────────────────────

	/// <summary>Свої чайки на воді за ім'ям.</summary>
	public IEnumerable<Unit> Chaikas(Team team) =>
		_units.Where(u => u.Team == team && u.IsNaval && u.IsAlive).OrderBy(u => u.ShipName, System.StringComparer.Ordinal);

	/// <summary>Скільки місць зайнято на чайці (і тими, хто ще йде до неї; хто вже сходить — ні).</summary>
	public static int UsedSeats(Unit chaika) => chaika.Passengers.Where(u => !u.Disembarking).Sum(u => u.Stats.BoatSlots);

	/// <summary>Чи можна зараз садити й висаджувати (чайка, що стає носом до берега, — уже «стоїть»).</summary>
	public ChaikaDuty DutyOf(Unit chaika) =>
		chaika.Fight is not null || OnVoyage(chaika) ? ChaikaDuty.Away
		: chaika.IsMarching && !chaika.Berthing ? ChaikaDuty.Moving
		: ChaikaDuty.Docked;

	/// <summary>Свою чайку (не в бою — у бою торкання бере її під керування, LocalControl) під пальцем — для панелі чайки.</summary>
	public Unit? PickChaika(Vector2 screenPosition) =>
		Unit.PickOnScreen(Camera, _units.Where(c => c.Team == Teams.Local && c.IsNaval && c.Fight is null), screenPosition,
			LocalControl.PickRadiusPixels * LocalControl.NavalFollowScale, height: 0.5f);

	/// <summary>
	/// Садить на чайку найближчого вільного воїна типу typeId: він іде до берега біля чайки й сідає.
	/// null — посадили; інакше — чому ні (для підказки гравцеві).
	/// </summary>
	public string? Seat(Unit chaika, string typeId)
	{
		if (Lockstep.ShouldSend(chaika.Team))
		{
			Lockstep.Send(new SeatCommand(chaika.Team, chaika.SimId, typeId, Seat: true));
			return null;
		}
		if (DutyOf(chaika) != ChaikaDuty.Docked)
			return Text.Tr("Чайка не стоїть — посадите, коли вона стане біля берега");
		var stats = _colony.Balance.Military.Units[typeId].ToStats(typeId);
		if (stats.BoatSlots <= 0)
			return Text.Tr("Вершники в чайку не сідають — кінь не влізе");
		if (UsedSeats(chaika) + stats.BoatSlots > chaika.Stats.Capacity)
			return Text.Tr("На чайці немає місця");
		var unit = Available(chaika.Team, typeId).MinBy(u => FlatDistance(u.GlobalPosition, chaika.GlobalPosition));
		if (unit is null)
			return Text.Tr("Вільних немає: {0}", stats.Name);

		if (VoyageOf(chaika) is not { } voyage)
		{
			// Чайка стає носом до берега з того боку, звідки йдуть воїни.
			if (EnsureMooring(chaika, unit.GlobalPosition, WideSearchTiles) is not { } mooring)
				return Text.Tr("До чайки не підійти з берега");
			voyage = new Voyage(chaika) { Stage = VoyageStage.Seating, Pier = mooring.Berth.Shore };
			_voyages.Add(voyage);
		}
		unit.Carrier = chaika;
		chaika.Passengers.Add(unit);
		unit.MarchTo(voyage.Pier + SimRandom.Offset(0.4f));
		return null;
	}

	/// <summary>Висаджує з чайки одного воїна типу typeId (спершу того, хто ще не сів). false — нема кого.</summary>
	public bool Unseat(Unit chaika, string typeId)
	{
		if (Lockstep.ShouldSend(chaika.Team))
		{
			Lockstep.Send(new SeatCommand(chaika.Team, chaika.SimId, typeId, Seat: false));
			return true;
		}
		if (DutyOf(chaika) != ChaikaDuty.Docked)
			return false;
		var unit = chaika.Passengers.Where(u => u.Stats.TypeId == typeId && !u.Disembarking).OrderBy(u => u.IsAboard).FirstOrDefault();
		if (unit is null)
			return false;
		LetOff(chaika, unit);
		ForgetIdleSeating(chaika);
		return true;
	}

	/// <summary>Висаджує всіх: чайка стає носом до берега, вони по одному сходять і йдуть до своїх таборів.</summary>
	public void UnseatAll(Unit chaika)
	{
		if (Lockstep.ShouldSend(chaika.Team))
		{
			Lockstep.Send(new UnseatAllCommand(chaika.Team, chaika.SimId));
			return;
		}
		if (DutyOf(chaika) != ChaikaDuty.Docked)
			return;
		_passengersNow.Clear();
		_passengersNow.AddRange(chaika.Passengers.Where(u => !u.Disembarking));
		foreach (var unit in _passengersNow)
			LetOff(chaika, unit);
		ForgetIdleSeating(chaika);
	}

	/// <summary>Для автотестів (як гравець на панелі): садить на чайку вільних — козаків, кобзарів, потім гармашів, скільки влізе.</summary>
	public void FillChaika(Unit chaika)
	{
		foreach (string typeId in SeatOrder)
		{
			while (Seat(chaika, typeId) is null)
			{
			}
		}
	}

	/// <summary>Хтось із посаджених ще йде до чайки чи сходнями (на борт чи на берег).</summary>
	public bool IsSeating(Unit chaika) => chaika.Passengers.Exists(u => !u.IsAboard) || IsGangwayBusy(chaika);

	/// <summary>
	/// Хто на борту — чайка стає носом до берега (з боку його табору), і він сходить сходнями й іде додому;
	/// хто ще йшов сідати — одразу додому.
	/// </summary>
	private void LetOff(Unit chaika, Unit unit)
	{
		if (unit.IsAboard)
		{
			var toward = unit.Home?.GlobalPosition ?? chaika.GlobalPosition;
			if (EnsureMooring(chaika, toward, WideSearchTiles) is { } mooring)
			{
				QueueStepOff(mooring, unit, GoAshoreHome);
				return;
			}
			// Берега поруч немає зовсім (чайка серед широкого плеса): сходить на найближчий суходіл.
			Disembark(unit, _colony.Map.NearestLand(chaika.GlobalPosition, chaika.Team, WideSearchTiles * 2) ?? chaika.GlobalPosition);
		}
		GoAshoreHome(unit);
	}

	private static void GoAshoreHome(Unit unit)
	{
		Release(unit);
		GoHome(unit);
	}

	/// <summary>Чайка без посаджених, що йдуть до неї чи сходнями, більше не «в посадці».</summary>
	private void ForgetIdleSeating(Unit chaika)
	{
		if (VoyageOf(chaika) is { Stage: VoyageStage.Seating } && !IsSeating(chaika))
			RemoveVoyage(chaika);
	}

	/// <summary>Номери для імен, коли вільних не лишилося: «Покрова II».</summary>
	private static readonly string[] ShipNumerals = { "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };

	/// <summary>
	/// Ім'я для нової чайки: вільне з chaika_names навмання, а як усі зайняті — з номером («Покрова II»).
	/// Ім'я — українське, як у даних: воно частина стану гри й збереження, однакове на всіх пристроях;
	/// перекладає його лише показ (<see cref="ShipTitle(string)"/>).
	/// </summary>
	private string NextChaikaName(Team team)
	{
		var taken = _units.Where(u => u.Team == team && u.IsNaval).Select(u => u.ShipName).ToHashSet();
		var names = _colony.Balance.Military.ChaikaNames;
		var free = names.Where(n => !taken.Contains(n)).ToList();
		if (free.Count > 0)
			return free[(int)(GD.Randi() % (uint)free.Count)];
		foreach (string numeral in ShipNumerals)
		{
			foreach (string name in names)
			{
				string candidate = $"{name} {numeral}";
				if (!taken.Contains(candidate))
					return candidate;
			}
		}
		return Text.Tr("Чайка {0}", taken.Count + 1);
	}

	/// <summary>
	/// Ім'я чайки мовою гравця: ім'я з chaika_names — ключ перекладу (англійською — транслітерація), номер
	/// («Покрова II» → «Pokrova II») лишається як є.
	/// </summary>
	public static string ShipTitle(Unit chaika) => ShipTitle(chaika.ShipName);

	/// <inheritdoc cref="ShipTitle(Unit)"/>
	public static string ShipTitle(string name)
	{
		int space = name.LastIndexOf(' ');
		if (space > 0 && System.Array.IndexOf(ShipNumerals, name[(space + 1)..]) >= 0)
			return Text.Tr(name[..space]) + name[space..];
		return Text.Tr(name);
	}

	private void Board(Unit unit, Unit chaika)
	{
		unit.StopMarching();
		unit.Target = null;
		unit.StructureTarget = null;
		unit.IsAboard = true;
		unit.Visible = false;
		unit.ProcessMode = ProcessModeEnum.Disabled;
		unit.GlobalPosition = chaika.GlobalPosition;
		_units.Remove(unit);
		_aboard.Add(unit);
	}

	private void Disembark(Unit unit, Vector3 position)
	{
		_aboard.Remove(unit);
		_units.Add(unit);
		unit.IsAboard = false;
		unit.Visible = true;
		unit.ProcessMode = ProcessModeEnum.Inherit;
		unit.GlobalPosition = position;
	}

	private static void Release(Unit unit)
	{
		unit.Carrier?.Passengers.Remove(unit);
		unit.Carrier = null;
		unit.Deck = null;
		unit.Disembarking = false;
	}

	private static void GoHome(Unit unit)
	{
		if (unit.Home is { } home)
			unit.MarchTo(home.GlobalPosition + SimRandom.Offset(2.5f));
	}

	// Чайки не стоять одна на одній: раз на SpreadInterval вільна чайка, що впритул до іншої, відпливає на вільну воду.
	private const float SpreadInterval = 2f;
	private const float SpreadDistance = 1.8f;
	private const int SpreadTiles = 6;
	private float _spreadTimer;

	/// <summary>Клітинка води біля around (у радіусі radius клітинок), найближча до неї, де немає іншої чайки впритул.</summary>
	public Vector2I? FreeWaterTile(Vector2I around, int radius, Unit? except = null)
	{
		var map = _colony.Map;
		Vector2I? best = null;
		int bestDistance = int.MaxValue;
		for (int x = around.X - radius; x <= around.X + radius; x++)
			for (int y = around.Y - radius; y <= around.Y + radius; y++)
			{
				var tile = new Vector2I(x, y);
				int distance = (tile - around).LengthSquared();
				if (distance >= bestDistance || !map.IsSwimmable(tile))
					continue;
				var center = map.TileCenter(tile);
				bool taken = false;
				foreach (var other in _units)
				{
					if (other != except && other.IsNaval && other.IsAlive && FlatDistance(other.GlobalPosition, center) < SpreadDistance)
					{
						taken = true;
						break;
					}
				}
				if (!taken)
				{
					best = tile;
					bestDistance = distance;
				}
			}
		return best;
	}

	/// <summary>Вільні чайки, що стоять упритул одна до одної, розходяться — щоб на кожну можна було торкнутися.</summary>
	private void SpreadChaikas(float dt)
	{
		_spreadTimer -= dt;
		if (_spreadTimer > 0f)
			return;
		_spreadTimer = SpreadInterval;
		foreach (var chaika in _units)
		{
			if (!chaika.IsNaval || !chaika.IsAlive || chaika.IsMarching || chaika.IsPlayerControlled || chaika.Fight is not null || OnVoyage(chaika))
				continue;
			bool crowded = false;
			foreach (var other in _units)
			{
				if (other != chaika && other.IsNaval && other.IsAlive && FlatDistance(other.GlobalPosition, chaika.GlobalPosition) < SpreadDistance)
				{
					crowded = true;
					break;
				}
			}
			if (!crowded)
				continue;
			if (FreeWaterTile(_colony.Map.WorldToTile(chaika.GlobalPosition), SpreadTiles, chaika) is { } free)
			{
				chaika.MarchTo(_colony.Map.TileCenter(free));
				// По одній за раз: інакше дві сусідки попливуть на ту саму вільну клітинку.
				return;
			}
		}
	}

	// ── Збереження ─────────────────────────────────────────────────────────────

	/// <summary>Ім'я чайки зі збереження (старі збереження без імен лишають дане на верфі).</summary>
	public static void RestoreShipName(Unit chaika, string? name)
	{
		if (!string.IsNullOrEmpty(name))
			chaika.ShipName = name;
	}

	/// <summary>Десантник зі збереження: прив'язати до чайки, а хто був на борту — посадити.</summary>
	public void RestorePassenger(Unit unit, Unit chaika, bool aboard)
	{
		unit.Carrier = chaika;
		chaika.Passengers.Add(unit);
		if (aboard)
			Board(unit, chaika);
	}

	private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}
