using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Net;

/// <summary>
/// Наказ гравця (lockstep): усе, що змінює гру, — поставити, покращити чи знести будівлю, працівник «+»/«−»,
/// виробництво, торгівля, швидкість, напад, чайки, вміння, керування воїном. У мережевій грі наказ іде мережею
/// й виконується на всіх пристроях на тому самому такті (<see cref="Lockstep"/>); без мережі — одразу.
/// Будівлі — за клітинкою (на клітинці одна будівля), воїни — за <see cref="SimIds"/>: так наказ однаково
/// знаходить ту саму будівлю чи воїна на кожному пристрої. Мережею — масивом Godot (<see cref="ToVariant"/>).
/// </summary>
public abstract record GameCommand(Team Team)
{
	/// <summary>Виконати на цьому пристрої (під <see cref="Lockstep.Executing"/> — перехоплення наказів вимкнено).</summary>
	public abstract void Execute(World world);

	protected abstract string Kind { get; }

	protected abstract IEnumerable<Variant> Args();

	public Godot.Collections.Array ToVariant()
	{
		var array = new Godot.Collections.Array { Kind, (int)Team };
		foreach (var arg in Args())
			array.Add(arg);
		return array;
	}

	public static GameCommand FromVariant(Godot.Collections.Array a)
	{
		var team = (Team)a[1].AsInt32();
		return a[0].AsString() switch
		{
			PlaceCommand.Id => new PlaceCommand(team, a[2].AsString(), a[3].AsVector2I()),
			UpgradeCommand.Id => new UpgradeCommand(team, a[2].AsVector2I()),
			DemolishCommand.Id => new DemolishCommand(team, a[2].AsVector2I()),
			WorkerCommand.Id => new WorkerCommand(team, a[2].AsVector2I(), a[3].AsBool()),
			ChoiceCommand.Id => new ChoiceCommand(team, a[2].AsVector2I(), a[3].AsInt32()),
			TradeCommand.Id => new TradeCommand(team, (ResourceType)a[2].AsInt32(), a[3].AsBool()),
			SpeedCommand.Id => new SpeedCommand(team, a[2].AsInt32()),
			DispatchCommand.Id => new DispatchCommand(team, a[2].AsVector2I(),
				a[3].AsGodotDictionary().Select(kv => (kv.Key.AsString(), kv.Value.AsInt32())).ToList(),
				a[4].AsInt64Array()),
			SeatCommand.Id => new SeatCommand(team, a[2].AsInt64(), a[3].AsString(), a[4].AsBool()),
			UnseatAllCommand.Id => new UnseatAllCommand(team, a[2].AsInt64()),
			LandCommand.Id => new LandCommand(team, a[2].AsInt64()),
			AbilityCommand.Id => new AbilityCommand(team, a[2].AsInt64()),
			ControlCommand.Id => new ControlCommand(team, a[2].AsInt64(), a[3].AsBool()),
			ControlInputCommand.Id => new ControlInputCommand(team, a[2].AsInt64(), a[3].AsVector2(), a[4].AsVector2(), a[5].AsBool(), a[6].AsBool()),
			var kind => throw new System.InvalidOperationException($"Невідомий наказ: {kind}"),
		};
	}

	/// <summary>Будівля на клітинці, якщо вона цієї сторони.</summary>
	protected Building? OwnAt(World world, Vector2I tile) =>
		world.ByTile.TryGetValue(tile, out var building) && building.Faction == Team ? building : null;

	protected Colony? City(World world) => world.ColonyOf(Team);
}

public sealed record PlaceCommand(Team Team, string BuildingId, Vector2I Tile) : GameCommand(Team)
{
	public const string Id = "place";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { BuildingId, Tile };

	public override void Execute(World world) => City(world)?.TryPlace(world.Balance.Get(BuildingId), Tile);
}

public sealed record UpgradeCommand(Team Team, Vector2I Tile) : GameCommand(Team)
{
	public const string Id = "upgrade";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Tile };

	public override void Execute(World world)
	{
		if (OwnAt(world, Tile) is { } building)
			City(world)?.Upgrade(building);
	}
}

public sealed record DemolishCommand(Team Team, Vector2I Tile) : GameCommand(Team)
{
	public const string Id = "demolish";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Tile };

	public override void Execute(World world)
	{
		if (OwnAt(world, Tile) is { } building)
			City(world)?.Demolish(building);
	}
}

/// <summary>Працівник «+» (Add) чи «−».</summary>
public sealed record WorkerCommand(Team Team, Vector2I Tile, bool Add) : GameCommand(Team)
{
	public const string Id = "worker";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Tile, Add };

	public override void Execute(World world)
	{
		if (OwnAt(world, Tile) is not { } building || City(world) is not { } city)
			return;
		if (Add)
			city.AddWorker(building);
		else
			city.RemoveWorker(building);
	}
}

/// <summary>Що робить будівля з вибором (кузня — інструменти чи зброя, табір — кого вчити).</summary>
public sealed record ChoiceCommand(Team Team, Vector2I Tile, int Index) : GameCommand(Team)
{
	public const string Id = "choice";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Tile, Index };

	public override void Execute(World world) => OwnAt(world, Tile)?.SetChoice(Index);
}

public sealed record TradeCommand(Team Team, ResourceType Resource, bool Buy) : GameCommand(Team)
{
	public const string Id = "trade";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { (int)Resource, Buy };

	public override void Execute(World world)
	{
		if (City(world) is not { } city)
			return;
		if (Buy)
			city.Buy(Resource);
		else
			city.Sell(Resource);
	}
}

/// <summary>Швидкість гри — одна на всіх.</summary>
public sealed record SpeedCommand(Team Team, int Speed) : GameCommand(Team)
{
	public const string Id = "speed";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Speed };

	public override void Execute(World world) => world.SetSpeed(Speed);
}

/// <summary>
/// Напад на будівлю (чи підмога своїй): скільки кого послати — у тому порядку, в якому воїни стають у бій (словник Godot
/// зберігає порядок), — і які саме чайки.
/// </summary>
public sealed record DispatchCommand(Team Team, Vector2I Target, IReadOnlyList<(string TypeId, int Count)> Counts, long[] Chaikas) : GameCommand(Team)
{
	public const string Id = "dispatch";
	protected override string Kind => Id;

	protected override IEnumerable<Variant> Args()
	{
		var counts = new Godot.Collections.Dictionary();
		foreach (var (type, count) in Counts)
			counts[type] = count;
		return new Variant[] { Target, counts, Chaikas };
	}

	public override void Execute(World world)
	{
		if (!world.ByTile.TryGetValue(Target, out var target))
			return;
		var chaikas = Chaikas.Select(world.UnitBySimId).OfType<Unit>().ToList();
		world.Battlefield.Dispatch(target, Team, Counts, chaikas.Count > 0 ? chaikas : null);
	}
}

/// <summary>Посадити (Seat) чи висадити одного воїна типу TypeId на чайці.</summary>
public sealed record SeatCommand(Team Team, long Chaika, string TypeId, bool Seat) : GameCommand(Team)
{
	public const string Id = "seat";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Chaika, TypeId, Seat };

	public override void Execute(World world)
	{
		if (world.UnitBySimId(Chaika) is not { } chaika || chaika.Team != Team)
			return;
		if (Seat)
			world.Battlefield.Seat(chaika, TypeId);
		else
			world.Battlefield.Unseat(chaika, TypeId);
	}
}

public sealed record UnseatAllCommand(Team Team, long Chaika) : GameCommand(Team)
{
	public const string Id = "unseat_all";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Chaika };

	public override void Execute(World world)
	{
		if (world.UnitBySimId(Chaika) is { } chaika && chaika.Team == Team)
			world.Battlefield.UnseatAll(chaika);
	}
}

/// <summary>«Висадка» з керованої чайки.</summary>
public sealed record LandCommand(Team Team, long Chaika) : GameCommand(Team)
{
	public const string Id = "land";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Chaika };

	public override void Execute(World world)
	{
		if (world.UnitBySimId(Chaika) is { } chaika && chaika.Team == Team)
			world.Battlefield.LandFrom(chaika);
	}
}

/// <summary>Вміння воїна (морок характерника).</summary>
public sealed record AbilityCommand(Team Team, long Unit) : GameCommand(Team)
{
	public const string Id = "ability";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Unit };

	public override void Execute(World world)
	{
		if (world.UnitBySimId(Unit) is { } unit && unit.Team == Team)
			unit.UseAbility();
	}
}

/// <summary>Узяти воїна під керування (Take) чи відпустити.</summary>
public sealed record ControlCommand(Team Team, long Unit, bool Take) : GameCommand(Team)
{
	public const string Id = "control";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Unit, Take };

	public override void Execute(World world)
	{
		if (world.UnitBySimId(Unit) is { } unit && unit.Team == Team)
			world.Battlefield.ApplyControl(unit, Take);
	}
}

/// <summary>
/// Що робить керований воїн цей хід (мережева гра): куди йде (Move — по землі, x/z, довжина 0–1), куди цілиться
/// (Aim — по землі, одиничний; нуль — не цілиться), чи б'є (Fire) і чи тримає приціл (Aiming, для смуги прицілу).
/// </summary>
public sealed record ControlInputCommand(Team Team, long Unit, Vector2 Move, Vector2 Aim, bool Fire, bool Aiming) : GameCommand(Team)
{
	public const string Id = "input";
	protected override string Kind => Id;
	protected override IEnumerable<Variant> Args() => new Variant[] { Unit, Move, Aim, Fire, Aiming };

	public override void Execute(World world)
	{
		if (world.UnitBySimId(Unit) is { IsPlayerControlled: true } unit && unit.Team == Team)
			unit.ApplyRemoteInput(new Vector3(Move.X, 0, Move.Y), new Vector3(Aim.X, 0, Aim.Y), Fire, Aiming);
	}
}
