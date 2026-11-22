using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Похід короля — у всіх режимах. Щоразу на кожен king.every_days-й день на кожне живе місто — і людей,
/// і ботів — іде коронне військо, у king.army_factor раза більше за воїнів цього міста
/// (не менше min_army, не більше max_army), одразу на кілька найважливіших будівель: до max_targets різних видів з
/// king.targets (за чергою списку, кожного виду найближчу до Ратуші). Ратушу не чіпає.
/// Склад — як набір застав (recruit). Окремого воїна-короля немає, а гравець чує про «велике коронне військо»: у 1648 р.
/// тривало безкоролів'я, тож «король» — лише в назвах коду.
/// Військо приходить з краю карти (з того, що навпроти Ратуші міста по горизонталі, — найближча прохідна клітинка
/// західного краю), а коли бої скінчились — допомагає своїм в інших боях походу або вертається туди ж і зникає.
/// Напередодні гонець попереджає гравця. Воїни походу — коронні, але без дому (<see cref="Unit.KingsHost"/>):
/// застави їх не рахують і в свої хвилі не беруть; у збереженні — позначка (UnitSave.King).
/// Без випадковості, крім складу війська (GD.Rand, як і весь набір), — однаково в кожній копії мережевої гри.
/// </summary>
public sealed class KingsHost
{
	/// <summary>Раз на стільки ігрових секунд вільні воїни походу вирішують, куди їм.</summary>
	private const float ThinkSeconds = 0.5f;
	/// <summary>Ближче за це до краю карти — військо пішло (зникає).</summary>
	private const float ExitReach = 2f;
	/// <summary>Воїни з'являються рядами по стільки, з кроком SpawnSpacing м.</summary>
	private const int SpawnRow = 5;
	private const float SpawnSpacing = 1.2f;

	private readonly World _world;
	private readonly HashSet<Unit> _leaving = new();
	private float _think;
	/// <summary>--king-now=N: похід через N ігрових секунд після старту (показати, не чекаючи king.every_days днів); інакше — ніколи.</summary>
	private float _showIn = float.TryParse(CommandLine.Value("--king-now"), System.Globalization.NumberStyles.Float,
		System.Globalization.CultureInfo.InvariantCulture, out float seconds) ? Mathf.Max(seconds, 0.01f) : -1f;
	/// <summary>Військо походу на полі (для повідомлення «пішло» — раз, коли зникне останній).</summary>
	private bool _onField;

	public KingsHost(World world) => _world = world;

	private KingDef Def => _world.Balance.King;

	/// <summary>Раз на скільки днів (king.every_days); --king-every=N — для перевірок, щоб не чекати так довго.</summary>
	private int EveryDays => int.TryParse(CommandLine.Value("--king-every"), out int every) ? every : Def.EveryDays;

	/// <summary>Нова доба (кличе світ): напередодні походу — гонець, у день походу — військо.</summary>
	public void OnDay(int day)
	{
		int every = EveryDays;
		if (every <= 0)
			return;
		if ((day + 1) % every == 0 && _world.LocalColony.IsAlive)
			_world.LocalColony.ShowMessage(Text.Tr("Гонець: завтра на нас іде велике коронне військо! Бережіть ринок, кузні, ферми, пекарні й табори"), 10f);
		if (day % every == 0)
			March(day);
	}

	/// <summary>Похід: на кожне живе місто — своє військо, загонами на його найважливіші будівлі.</summary>
	public void March(int day)
	{
		var battlefield = _world.Battlefield;
		foreach (var city in _world.Colonies.ToList())
		{
			if (!city.IsAlive)
				continue;
			var targets = Targets(city);
			if (targets.Count == 0)
				continue;
			int ours = battlefield.AllUnits.Count(u => u.Team == city.Team && u.IsWarrior);
			int size = Mathf.Clamp(Mathf.CeilToInt(ours * Def.ArmyFactor), Def.MinArmy, Def.MaxArmy);
			var host = Raise(Entry(city), size);

			// Загони порівну, у кожному — усі види (по черзі за типом).
			var groups = targets.Select(_ => new List<Unit>()).ToList();
			int next = 0;
			foreach (var unit in host.OrderBy(u => u.Stats.TypeId, System.StringComparer.Ordinal).ThenBy(u => u.SimId))
				groups[next++ % groups.Count].Add(unit);
			for (int i = 0; i < targets.Count; i++)
				battlefield.Attack(targets[i], Team.Royals, groups[i]);
			_onField = true;

			string names = string.Join(", ", targets.Select(t => $"«{t.LevelDef.Name}»"));
			GD.Print($"[король] день {day}: на {city.Team} — {size} (наших воїнів {ours}) → {names}");
			if (city == _world.LocalColony)
			{
				Audio.AudioManager.Play(Audio.Sound.Horn);
				city.ShowMessage(Text.Tr("Велике коронне військо іде на нас! {0} воїнів — на {1}", size, names), 10f);
			}
		}
	}

	/// <summary>Щотакту (кличе світ): вільні воїни походу — на допомогу в інший бій походу або назад за край карти.</summary>
	public void Update(float dt)
	{
		if (_showIn > 0 && (_showIn -= dt) <= 0)
			March(_world.Day);
		_think -= dt;
		if (_think > 0)
			return;
		_think = ThinkSeconds;
		var battlefield = _world.Battlefield;
		bool any = false;
		foreach (var unit in battlefield.Units.Where(u => u.KingsHost && u.IsAlive).ToList())
		{
			any = true;
			if (unit.Fight is not null || unit.IsPlayerControlled)
			{
				_leaving.Remove(unit);
				continue;
			}
			if (NearestHostFight(unit) is { } site)
			{
				_leaving.Remove(unit);
				battlefield.Attack(site, Team.Royals, new[] { unit });
				continue;
			}
			if (unit.IsMarching)
				continue;
			// Дійшов до краю (чи далі не пройти) — пішов; ще не йде — у дорогу.
			if (_leaving.Contains(unit) || unit.GlobalPosition.DistanceTo(Exit(unit)) <= ExitReach)
			{
				_leaving.Remove(unit);
				unit.Withdraw();
				continue;
			}
			_leaving.Add(unit);
			unit.MarchTo(Exit(unit));
		}
		_leaving.RemoveWhere(u => !GodotObject.IsInstanceValid(u) || !u.IsAlive);
		if (_onField && !any)
		{
			GD.Print("[король] військо походу пішло");
			if (_world.LocalColony.IsAlive)
				_world.LocalColony.ShowMessage(Text.Tr("Коронне військо пішло з наших земель"), 6f);
		}
		_onField = any;
	}

	/// <summary>
	/// Цілі в місті: по черзі видів з king.targets — кожного виду найближча до Ратуші діюча будівля, далі другі такого
	/// виду, до max_targets. Жодної такої — будь-які інші будівлі (не стіни й не Ратуша), найближчі до Ратуші. Де вже
	/// йде чужий бій (суперник нападає), — не туди: сторони в одному бою не мішаються.
	/// </summary>
	private List<Building> Targets(Colony city)
	{
		var hall = city.GuildHall!.GlobalPosition;
		var own = _world.Buildings
			.Where(b => b.Faction == city.Team && !b.IsStructure && b.Def.Id != BuildingIds.GuildHall && _world.Battlefield.FightAt(b) is null)
			.OrderBy(b => b.GlobalPosition.DistanceSquaredTo(hall)).ThenBy(b => b.Tile.X).ThenBy(b => b.Tile.Y)
			.ToList();
		var targets = new List<Building>();
		bool added = true;
		while (added && targets.Count < Def.MaxTargets)
		{
			added = false;
			foreach (string id in Def.Targets)
			{
				if (targets.Count >= Def.MaxTargets)
					break;
				if (own.FirstOrDefault(b => b.Def.Id == id && b.State == BuildingState.Active && !targets.Contains(b)) is { } building)
				{
					targets.Add(building);
					added = true;
				}
			}
		}
		if (targets.Count == 0)
			targets.AddRange(own.Take(Def.MaxTargets));
		return targets;
	}

	/// <summary>Військо походу: size воїнів за вагами набору Корони, рядами біля точки входу.</summary>
	private List<Unit> Raise(Vector3 entry, int size)
	{
		var battlefield = _world.Battlefield;
		var recruit = (_world.Royal ?? _world.Balance.Royal).Recruit;
		var host = new List<Unit>(size);
		for (int i = 0; i < size; i++)
		{
			var spot = entry + new Vector3(i / SpawnRow * SpawnSpacing, 0, (i % SpawnRow - SpawnRow / 2) * SpawnSpacing);
			if (!Standable(spot))
				spot = entry;
			var unit = battlefield.SpawnAt(Team.Royals, RoyalAi.PickRecruit(recruit), spot);
			unit.KingsHost = true;
			host.Add(unit);
		}
		return host;
	}

	/// <summary>Звідки приходить військо на місто: прохідна клітинка західного краю, найближча до рядка його Ратуші.</summary>
	private Vector3 Entry(Colony city) => EdgeNear(city.GuildHall!.GlobalPosition);

	/// <summary>Куди воїн походу вертається: той самий західний край, навпроти того, де він зараз.</summary>
	private Vector3 Exit(Unit unit) => EdgeNear(unit.GlobalPosition);

	/// <summary>
	/// Прохідна клітинка західного краю, найближча до рядка position, — на тому самому суходолі: на розділеній річкою
	/// карті західний край може бути чужим берегом, тоді військо приходить з найближчого краю свого берега.
	/// </summary>
	private Vector3 EdgeNear(Vector3 position)
	{
		var map = _world.Map;
		var from = map.WorldToTile(position);
		bool Fits(Vector2I tile) => map.IsWalkable(tile) && !map.IsOccupied(tile) && map.IsPassable(tile, Team.Royals)
			&& map.SameLand(map.TileCenter(tile), position);
		int row = Mathf.Clamp(from.Y, 0, map.Height - 1);
		// Лише західна чверть: далі на схід — уже берег річки посеред карти, а не край.
		for (int x = 0; x < map.Width / 4; x++)
		{
			for (int d = 0; d < map.Height; d++)
			{
				for (int side = d == 0 ? 1 : -1; side <= 1; side += 2)
				{
					var tile = new Vector2I(x, row + side * d);
					if (Fits(tile))
						return map.TileCenter(tile);
				}
			}
		}
		Vector2I? nearest = null;
		for (int x = 0; x < map.Width; x++)
			for (int y = 0; y < map.Height; y++)
			{
				var tile = new Vector2I(x, y);
				bool edge = x == 0 || y == 0 || x == map.Width - 1 || y == map.Height - 1;
				if (edge && Fits(tile) && (nearest is not { } best || (tile - from).LengthSquared() < (best - from).LengthSquared()))
					nearest = tile;
			}
		return nearest is { } found ? map.TileCenter(found) : position;
	}

	private bool Standable(Vector3 position)
	{
		var map = _world.Map;
		var tile = map.WorldToTile(position);
		return map.IsWalkable(tile) && !map.IsOccupied(tile) && map.IsPassable(tile, Team.Royals);
	}

	/// <summary>Найближча будівля, за яку ще б'ються воїни походу (і вона ще не коронна).</summary>
	private Building? NearestHostFight(Unit unit)
	{
		Building? best = null;
		float bestDistance = float.MaxValue;
		foreach (var fight in _world.Battlefield.Fights)
		{
			if (fight.AttackerTeam != Team.Royals || fight.Site is not Building site || site.Faction == Team.Royals
				|| !fight.Attackers.Any(u => u.KingsHost))
				continue;
			float distance = unit.GlobalPosition.DistanceSquaredTo(site.GlobalPosition);
			if (distance < bestDistance)
			{
				best = site;
				bestDistance = distance;
			}
		}
		return best;
	}
}
