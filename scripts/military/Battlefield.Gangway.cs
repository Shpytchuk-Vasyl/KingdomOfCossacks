using System;
using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Висадка й посадка без пристані: чайка підпливає до клітинки води впритул до берега, розвертається
/// носом до суходолу, і воїни по одному йдуть палубою з корми через ніс на берег — або навпаки, з берега на борт.
/// Поки йдуть сходні, чайка стоїть (<see cref="Unit.Berthing"/>) і лише стріляє з борту.
/// </summary>
public partial class Battlefield
{
	/// <summary>Через скільки секунд по сходнях рушає наступний воїн (кожен іде ~1–2 с).</summary>
	private const float GangwaySeconds = 1.2f;
	/// <summary>Звідки на палубі сходить воїн: ближче до корми, щоб пройти чайкою до носа.</summary>
	private const float DeckFromCenter = 0.9f;
	/// <summary>Як швидко чайка розвертається носом до берега, °/с.</summary>
	private const float NoseTurnSpeed = 110f;
	/// <summary>На скільки чайка стає ближче до берега від середини своєї клітинки води, м.</summary>
	private const float BerthShift = 0.4f;
	/// <summary>Гравець тисне «Висадка»: берег шукаємо лише так близько, клітинок.</summary>
	private const int PlayerBerthTiles = 2;

	/// <summary>Місце висадки: Shore — суходіл, куди сходять; Mooring — де стоїть чайка; Heading — з води на берег.</summary>
	private readonly record struct Berth(Vector3 Shore, Vector3 Mooring, Vector3 Heading);

	/// <summary>Хто чекає сходень: Off — сходить на берег (тоді Ashore — що далі), інакше — сідає з берега.</summary>
	private sealed record Step(Unit Unit, bool Off, Action<Unit>? Ashore);

	private sealed class Mooring
	{
		public Mooring(Unit chaika, Berth berth)
		{
			Chaika = chaika;
			Berth = berth;
		}

		public Unit Chaika { get; }
		public Berth Berth { get; }
		/// <summary>Чайка стоїть носом до берега — сходні відкрито.</summary>
		public bool Ready { get; set; }
		public float Cooldown { get; set; }
		public List<Step> Waiting { get; } = new();
		public List<Step> Walking { get; } = new();

		public bool IsIdle => Waiting.Count == 0 && Walking.Count == 0;

		public bool Has(Unit unit) => Waiting.Exists(s => s.Unit == unit) || Walking.Exists(s => s.Unit == unit);
	}

	/// <summary>
	/// Швартування в порядку, в якому чайки стали до берега: у цьому порядку їх обходить такт, а від нього залежить
	/// порядок кидків (StartStep). Тому список, а не словник: порядку обходу словника .NET не обіцяє. Чайок біля берега
	/// одиниці, тож пошук — простим циклом (<see cref="MooringOf"/>).
	/// </summary>
	private readonly List<Mooring> _moorings = new();
	private readonly List<Mooring> _mooringsNow = new();
	private readonly List<Step> _stepsNow = new();

	private int MooringIndex(Unit chaika)
	{
		for (int i = 0; i < _moorings.Count; i++)
		{
			if (_moorings[i].Chaika == chaika)
				return i;
		}
		return -1;
	}

	/// <summary>Швартування цієї чайки; не стоїть і не стає до берега — null.</summary>
	private Mooring? MooringOf(Unit chaika)
	{
		int index = MooringIndex(chaika);
		return index >= 0 ? _moorings[index] : null;
	}

	/// <summary>Прибирає швартування чайки зі списку й повертає його (не було — null).</summary>
	private Mooring? RemoveMooring(Unit chaika)
	{
		int index = MooringIndex(chaika);
		if (index < 0)
			return null;
		var mooring = _moorings[index];
		_moorings.RemoveAt(index);
		return mooring;
	}

	/// <summary>
	/// Місце висадки біля near: клітинка суходолу (прохідна для team) з сусідньою по стороні клітинкою води, до якої
	/// чайка допливе, найближча до toward. Краще трава, ніж ліс, і щоб за кормою теж була вода — чайка не стоїть кормою на березі.
	/// </summary>
	private Berth? FindBerth(Unit chaika, Vector3 toward, int radius)
	{
		var near = chaika.GlobalPosition;
		var team = chaika.Team;
		var map = _colony.Map;
		var start = map.WorldToTile(near);
		if (!map.IsSwimmable(start) && map.NearestWater(start, 2) is { } water)
			start = water;
		if (!map.IsSwimmable(start))
			return null;
		var reachable = WaterAround(start, radius + 1);
		var sides = new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };
		Berth? best = null;
		float bestScore = float.MaxValue;
		for (int x = start.X - radius; x <= start.X + radius; x++)
			for (int y = start.Y - radius; y <= start.Y + radius; y++)
			{
				var land = new Vector2I(x, y);
				if ((land - start).LengthSquared() > radius * radius || !map.IsPassable(land, team))
					continue;
				var shore = map.TileGround(land);
				// У ліс носом не стають: дерева налазять на човен, а воїнам продиратися — краще чиста трава поруч.
				float rough = map.TerrainAt(land) == Terrain.Forest ? 8f : 0f;
				foreach (var side in sides)
				{
					var berth = land - side;
					if (!reachable.Contains(berth))
						continue;
					var mooring = map.TileCenter(berth);
					// Головне — ближче до цілі; трохи важить і відстань від чайки, щоб не скакати через пів карти.
					float score = FlatDistance(shore, toward) + 0.5f * FlatDistance(mooring, near) + rough
						+ (reachable.Contains(berth - side) ? 0f : 3f);
					if (score < bestScore)
					{
						bestScore = score;
						// Чайка — трохи ближче до берега за середину клітинки: ніс (BowReach) лягає на пісок.
						var heading = ShoreNormal(berth, side);
						if (BerthTaken(chaika, mooring + heading * BerthShift))
							continue;
						best = new Berth(shore, mooring + heading * BerthShift, heading);
					}
				}
			}
		return best;
	}

	/// <summary>Тут уже стоїть чи стає інша чайка (дві біля однієї верфі не стають в одне місце).</summary>
	private bool BerthTaken(Unit chaika, Vector3 mooring)
	{
		foreach (var other in _units)
		{
			if (other == chaika || !other.IsNaval || !other.IsAlive)
				continue;
			var at = MooringOf(other) is { } theirs ? theirs.Berth.Mooring : other.GlobalPosition;
			if (FlatDistance(at, mooring) < SpreadDistance)
				return true;
		}
		return false;
	}

	/// <summary>
	/// Куди дивитись носом з клітинки води berth: від води до суходолу довкола (вісім сусідів), щоб на косому березі
	/// чайка ставала впоперек берега, а не по осі клітинок. Довкола суходолу порівну з усіх боків — просто side.
	/// </summary>
	private Vector3 ShoreNormal(Vector2I berth, Vector2I side)
	{
		var map = _colony.Map;
		var sum = Vector2.Zero;
		for (int dx = -1; dx <= 1; dx++)
			for (int dy = -1; dy <= 1; dy++)
			{
				var offset = new Vector2I(dx, dy);
				if (offset != Vector2I.Zero && map.InBounds(berth + offset) && !map.IsSwimmable(berth + offset))
					sum += new Vector2(dx, dy).Normalized();
			}
		// Обраний берег — у пріоритеті: нормаль не може відвернути ніс від нього більш як на 45°.
		var direction = sum.LengthSquared() > 0.01f ? sum.Normalized() : new Vector2(side.X, side.Y);
		var main = new Vector2(side.X, side.Y);
		if (direction.Dot(main) < 0.7f)
			direction = (direction + main * 2f).Normalized();
		return new Vector3(direction.X, 0, direction.Y);
	}

	/// <summary>Вода, куди чайка допливе від start, не далі radius клітинок по кожній осі.</summary>
	private HashSet<Vector2I> WaterAround(Vector2I start, int radius)
	{
		var map = _colony.Map;
		var seen = new HashSet<Vector2I> { start };
		var queue = new Queue<Vector2I>();
		queue.Enqueue(start);
		var steps = new[] { Vector2I.Up, Vector2I.Down, Vector2I.Left, Vector2I.Right };
		while (queue.Count > 0)
		{
			var tile = queue.Dequeue();
			foreach (var step in steps)
			{
				var next = tile + step;
				if (Mathf.Abs(next.X - start.X) <= radius && Mathf.Abs(next.Y - start.Y) <= radius
					&& map.IsSwimmable(next) && seen.Add(next))
					queue.Enqueue(next);
			}
		}
		return seen;
	}

	/// <summary>
	/// Чайка пливе до місця й стає носом до берега. Уже стояла десь — відпливає звідти (<see cref="Unmoor"/>), а нове
	/// швартування лишається на її місці в черзі обходу.
	/// </summary>
	private Mooring Moor(Unit chaika, Berth berth)
	{
		int place = MooringIndex(chaika);
		Unmoor(chaika);
		var mooring = new Mooring(chaika, berth);
		if (place >= 0)
			_moorings.Insert(Mathf.Min(place, _moorings.Count), mooring);
		else
			_moorings.Add(mooring);
		chaika.Berth(berth.Mooring);
		return mooring;
	}

	/// <summary>Швартування чайки зараз або нове біля неї (берег — найближчий до toward). null — берега поруч немає.</summary>
	private Mooring? EnsureMooring(Unit chaika, Vector3 toward, int radius)
	{
		if (MooringOf(chaika) is { } mooring)
			return mooring;
		return FindBerth(chaika, toward, radius) is { } berth ? Moor(chaika, berth) : null;
	}

	/// <summary>
	/// Чайка відпливає: хто ще чекав зійти — лишається на борту, хто чекав сісти — стоїть на березі,
	/// хто вже йде сходнями — доходить сам (зійшов — іде далі, як мав).
	/// </summary>
	private void Unmoor(Unit chaika)
	{
		if (RemoveMooring(chaika) is not { } mooring)
			return;
		chaika.Unberth();
		foreach (var step in mooring.Waiting)
			step.Unit.Disembarking = false;
		foreach (var step in mooring.Walking)
			FinishStep(mooring, step);
	}

	/// <summary>Десантник з борту — у чергу на сходні; зійде — далі ashore (у бій, додому).</summary>
	private static void QueueStepOff(Mooring mooring, Unit unit, Action<Unit> ashore)
	{
		if (mooring.Has(unit))
			return;
		unit.Disembarking = true;
		mooring.Waiting.Add(new Step(unit, true, ashore));
	}

	/// <summary>Воїн дійшов до берега біля чайки — у чергу сідати.</summary>
	private static void QueueStepOn(Mooring mooring, Unit unit)
	{
		if (mooring.Has(unit))
			return;
		unit.StopMarching();
		mooring.Waiting.Add(new Step(unit, false, null));
	}

	/// <summary>Щотику: чайки підпливають і розвертаються, сходнями йде по одному воїну.</summary>
	private void UpdateMoorings(float dt)
	{
		_mooringsNow.Clear();
		_mooringsNow.AddRange(_moorings);
		foreach (var mooring in _mooringsNow)
		{
			var chaika = mooring.Chaika;
			if (!IsInstanceValid(chaika) || !chaika.IsAlive)
			{
				RemoveMooring(chaika);
				continue;
			}
			// Гравець повів чайку геть — сходні прибрано. Усі зійшли чи сіли, і рейсу немає (вдома) — чайка знову
			// вільна: стоїть, де стала, але бій чи наказ можуть її повести.
			if (!chaika.Berthing || mooring.Ready && mooring.IsIdle && VoyageOf(chaika) is null)
			{
				Unmoor(chaika);
				continue;
			}
			// Хто зник з черги (загинув, пішов у бій пішки, висаджений інакше) — геть із неї.
			mooring.Waiting.RemoveAll(s => !IsInstanceValid(s.Unit) || !s.Unit.IsAlive || s.Unit.Carrier != chaika);

			if (!mooring.Ready)
			{
				if (chaika.IsMarching)
					continue;
				mooring.Ready = chaika.TurnToward(mooring.Berth.Heading, NoseTurnSpeed, dt);
				continue;
			}

			_stepsNow.Clear();
			_stepsNow.AddRange(mooring.Walking);
			foreach (var step in _stepsNow)
			{
				if (!IsInstanceValid(step.Unit) || !step.Unit.IsAlive)
					mooring.Walking.Remove(step);
				else if (!step.Unit.IsMarching || step.Unit.Carrier != chaika)
				{
					mooring.Walking.Remove(step);
					FinishStep(mooring, step);
				}
			}

			mooring.Cooldown -= dt;
			if (mooring.Cooldown > 0f || mooring.Waiting.Count == 0)
				continue;
			var next = mooring.Waiting[0];
			mooring.Waiting.RemoveAt(0);
			StartStep(mooring, next);
			mooring.Cooldown = GangwaySeconds;
		}
	}

	/// <summary>Воїн ступає на сходні: з корми через ніс на берег, або з берега через ніс на палубу.</summary>
	private void StartStep(Mooring mooring, Step step)
	{
		var chaika = mooring.Chaika;
		var unit = step.Unit;
		var forward = chaika.Facing;
		var side = forward.Cross(Vector3.Up);
		var bow = chaika.GlobalPosition + forward * Unit.BowReach;
		var deck = chaika.GlobalPosition - forward * DeckFromCenter;
		float spread = (float)GD.RandRange(-0.5, 0.5);
		unit.Deck = chaika;
		if (step.Off)
		{
			Disembark(unit, deck);
			unit.Yaw = chaika.Yaw;
			unit.WalkPath(chaika.GlobalPosition, bow, mooring.Berth.Shore + side * spread + forward * 0.3f);
		}
		else
			unit.WalkPath(bow, chaika.GlobalPosition, deck);
		mooring.Walking.Add(step);
	}

	/// <summary>Дійшов сходнями: зійшов — далі, як мав (бій, додому); зійшов на палубу — сів.</summary>
	private void FinishStep(Mooring mooring, Step step)
	{
		var unit = step.Unit;
		unit.Deck = null;
		if (!IsInstanceValid(unit) || !unit.IsAlive)
			return;
		if (step.Off)
		{
			unit.Disembarking = false;
			step.Ashore?.Invoke(unit);
		}
		else if (unit.Carrier == mooring.Chaika && mooring.Chaika.Berthing)
			Board(unit, mooring.Chaika);
	}

	/// <summary>Чи сходить хтось із цієї чайки сходнями чи чекає своєї черги.</summary>
	private bool IsGangwayBusy(Unit chaika) => MooringOf(chaika) is { } mooring && !mooring.IsIdle;

	/// <summary>Чайка, сходнями якої зараз хтось іде (для знімків висадки, --screenshot-follow=gangway).</summary>
	public Unit? GangwayChaika()
	{
		foreach (var mooring in _moorings)
		{
			if (mooring.Walking.Count > 0 && IsInstanceValid(mooring.Chaika))
				return mooring.Chaika;
		}
		return null;
	}

	/// <summary>Чи стоїть чи стає чайка зараз біля берега (для автотестів і панелі).</summary>
	public bool IsMoored(Unit chaika) => MooringOf(chaika) is { } mooring && mooring.Ready;
}
