using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Королівське військо. Застави поступово набирають воїнів (жовнірів, гусарів, гармашів —
/// за вагами з балансу) до ліміту, а з певного дня король регулярно посилає хвилі
/// на найближчу до свого табору будівлю міста (міст кілька — щоразу іншого, <see cref="PickCity"/>). Кожна наступна хвиля більша.
/// Коли на коронну будівлю без захисників іде збройний загін, застава поруч наймає воїнів на сполох (<see cref="CallToArms"/>).
/// </summary>
public sealed class RoyalAi
{
	private readonly Colony _colony;
	private readonly RoyalDef? _def;
	private float _nextSpawnDay;
	private int _wave;
	/// <summary>На яке місто йшла остання хвиля (протистояння не зберігається, тож і це — ні).</summary>
	private Team? _lastCity;

	/// <summary>def = null — мирна гра без короля.</summary>
	public RoyalAi(Colony colony, RoyalDef? def)
	{
		_colony = colony;
		_def = def;
		NextAttackDay = def?.FirstAttackDay ?? float.MaxValue;
		_nextSpawnDay = 1 + (def?.SpawnIntervalDays ?? 0);
	}

	public float NextAttackDay { get; private set; }
	public bool IsDefeated => !Outposts().Any();
	public int OutpostCount => Outposts().Count();

	public void Update(float day)
	{
		if (_def is null || IsDefeated)
			return;

		if (day >= _nextSpawnDay)
		{
			_nextSpawnDay += _def.SpawnIntervalDays;
			Recruit();
		}

		if (day >= NextAttackDay)
		{
			NextAttackDay += _def.AttackIntervalDays;
			LaunchWave();
		}
	}

	public Campaign.RoyalAiSave Save() => new() { NextAttackDay = NextAttackDay, NextSpawnDay = _nextSpawnDay, Wave = _wave };

	public void Restore(Campaign.RoyalAiSave save)
	{
		NextAttackDay = save.NextAttackDay;
		_nextSpawnDay = save.NextSpawnDay;
		_wave = save.Wave;
	}

	public void SpawnStartTroops()
	{
		for (int i = 0; i < (_def?.StartTroops ?? 0); i++)
			Recruit();
	}

	private void Recruit()
	{
		if (_def is null)
			return;

		var battlefield = _colony.Battlefield;
		// Військо походу короля — не залоги застав.
		if (battlefield.Units.Count(u => u.Team == Team.Royals && !u.KingsHost) >= _def.TroopLimit)
			return;

		var outpost = Outposts().FirstOrDefault(b => battlefield.CountHomed(b) < GarrisonOf(b));
		if (outpost is not null)
			battlefield.SpawnUnit(Team.Royals, PickRecruit(_def.Recruit), outpost);
	}

	/// <summary>
	/// Випадковий тип воїна з урахуванням ваг набору (жовнірів багато, гусарів і гармашів менше) — для застав і походу
	/// короля. Один кидок, а ваги — у порядку з JSON, тож тип однаковий на кожному пристрої.
	/// </summary>
	public static string PickRecruit(OrderedDictionary<string, int> recruit)
	{
		int roll = GD.RandRange(0, recruit.Values.Sum() - 1);
		foreach (var (unitId, weight) in recruit)
		{
			if (roll < weight)
				return unitId;
			roll -= weight;
		}
		return recruit.Keys.First();
	}

	private void LaunchWave()
	{
		var def = _def!;
		var battlefield = _colony.Battlefield;
		var idle = battlefield.Available(Team.Royals).Where(u => !u.KingsHost).ToList();
		int size = Mathf.Min(def.AttackersPerWave + def.WaveGrowth * _wave, idle.Count - def.KeepHome);
		if (size <= 0)
			return;

		// Ціль — звичайна будівля (стіни й вежі Корона не захоплює, а обходить), до якої з табору дійти суходолом:
		// за річку без чайок хвиля не піде.
		var camp = Outposts().First().GlobalPosition;
		var map = _colony.Map;
		var reachable = _colony.Buildings
			.Where(b => b.Faction.IsPlayer() && !b.IsStructure && map.SameLand(b.GlobalPosition, camp))
			.ToList();
		if (PickCity(reachable.Select(b => b.Faction).Distinct().OrderBy(t => t).ToList(), _lastCity) is not { } city)
			return;
		var target = reachable.Where(b => b.Faction == city).MinBy(b => b.GlobalPosition.DistanceSquaredTo(camp))!;

		_lastCity = city;
		_wave++;
		var attackers = idle.OrderBy(u => u.GlobalPosition.DistanceSquaredTo(target.GlobalPosition)).Take(size).ToList();
		battlefield.Attack(target, Team.Royals, attackers);
		// Ріг і «На нас напали!» — лише тому місту, на яке йде хвиля (на пристрої його гравця), а не кожному.
		if (city != Teams.Local)
			return;
		Audio.AudioManager.Play(Audio.Sound.Horn);
		var names = attackers.GroupBy(u => u.Stats.Name).Select(g => $"{g.Key} ×{g.Count()}");
		_colony.World.LocalColony.ShowMessage(Text.Tr("На нас напали! На «{0}» ідуть: {1}", target.LevelDef.Name, string.Join(", ", names)), 5f);
	}

	/// <summary>
	/// На яке місто йде хвиля. Одне — на нього. Кілька (протистояння) — випадкове, але не те, що минулого разу: інакше
	/// найближче до табору місто приймало б усі хвилі, а далеке жило б без Корони. Двоє міст отримують хвилі по черзі.
	/// Кидок — лише коли є з чого вибирати, щоб у кампанії послідовність випадковостей лишалась та сама.
	/// </summary>
	internal static Team? PickCity(List<Team> cities, Team? last)
	{
		if (cities.Count <= 1)
			return cities.Count == 1 ? cities[0] : null;
		var others = cities.Where(c => c != last).ToList();
		return others[GD.RandRange(0, others.Count - 1)];
	}

	/// <summary>
	/// Сполох: на коронну будівлю йде збройний загін, а захищати нікому. Застава, на яку напали, чи найближча
	/// застава в радіусі захисту від будівлі одразу наймає emergency воїнів зі свого рівня (у великих боях — більше).
	/// Ліміт війська (troop_limit) тут не діє: це не набір, а тривога. Застави поруч немає — нікого.
	/// </summary>
	public List<Unit> CallToArms(Building site)
	{
		var hired = new List<Unit>();
		if (AlarmPost(site) is not var (outpost, count))
			return hired;
		for (int i = 0; i < count; i++)
			hired.Add(_colony.Battlefield.SpawnUnit(Team.Royals, PickRecruit(_def!.Recruit), outpost));
		return hired;
	}

	/// <summary>Скільки воїнів найме сполох, якщо на цю будівлю піде збройний загін (панель нападу); 0 — нікого.</summary>
	public int AlarmGuards(Building site) => AlarmPost(site)?.Count ?? 0;

	/// <summary>Яка застава б'є на сполох за цю будівлю і скільки наймає; null — коронної застави поруч немає.</summary>
	private (Building Outpost, int Count)? AlarmPost(Building site)
	{
		if (_def is null || site.Faction != Team.Royals)
			return null;
		float radius = _colony.Balance.Military.DefenseRadius;
		var outpost = Outposts()
			.Where(b => b.LevelDef.Emergency > 0 && b.GlobalPosition.DistanceTo(site.GlobalPosition) <= radius)
			.MinBy(b => b.GlobalPosition.DistanceSquaredTo(site.GlobalPosition));
		return outpost is null ? null : (outpost, Mathf.RoundToInt(outpost.LevelDef.Emergency * _def.GarrisonScale));
	}

	/// <summary>Залога застави: з її рівня, а у великих боях вільної гри — більша.</summary>
	private int GarrisonOf(Building outpost) => Mathf.RoundToInt(outpost.LevelDef.Garrison * _def!.GarrisonScale);

	private IEnumerable<Building> Outposts() =>
		_colony.Buildings.Where(b => b.Faction == Team.Royals && b.LevelDef.Garrison > 0);
}
