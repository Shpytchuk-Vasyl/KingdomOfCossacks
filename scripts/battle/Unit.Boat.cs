using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Чайка біля берега й сходні: чайка підпливає й стає носом до берега, воїни по одному йдуть палубою
/// з корми через ніс на берег (чи навпаки — сідають). Черга й місце — у Battlefield (Gangway), тут — лише рух.
/// </summary>
public partial class Unit
{
	/// <summary>Палуба над водою: воїн, що йде сходнями, ступає по ній, а не бреде дном.</summary>
	private const float DeckHeight = 0.22f;
	/// <summary>Від середини чайки до носа (чайка ~2,9 м завдовжки): далі за це — уже берег.</summary>
	public const float BowReach = 1.35f;

	/// <summary>
	/// Чайка швартується чи стоїть носом до берега: бій і наказ іти не зрушують її з місця (вона лише стріляє
	/// з борту), поки гравець сам не попливе геть (тоді швартування скасовується).
	/// </summary>
	public bool Berthing { get; private set; }

	/// <summary>Чайка, палубою якої воїн зараз іде сходнями (на борт чи на берег); null — по землі.</summary>
	public Unit? Deck { get; set; }

	/// <summary>Десантник, якого вже поставили в чергу сходити на берег: на панелі його місце вільне.</summary>
	public bool Disembarking { get; set; }

	/// <summary>Чайка пливе до місця біля берега й стоїть там, доки <see cref="Unberth"/>.</summary>
	public void Berth(Vector3 mooring)
	{
		Berthing = true;
		_destination = mooring;
		StructureTarget = null;
		Repath();
	}

	public void Unberth() => Berthing = false;

	/// <summary>Іде точно цими точками, без пошуку шляху (сходні: палуба → ніс → берег).</summary>
	public void WalkPath(params Vector3[] points)
	{
		_path.Clear();
		foreach (var point in points)
			_path.Enqueue(point);
		_destination = points.Length > 0 ? points[^1] : null;
		PathBlocked = false;
		StructureTarget = null;
		Target = null;
	}

	/// <summary>Повертається до напрямку не швидше за degreesPerSecond. true — уже дивиться туди.</summary>
	public bool TurnToward(Vector3 direction, float degreesPerSecond, float dt)
	{
		float step = Mathf.DegToRad(degreesPerSecond) * dt;
		float delta = TurnTo(direction);
		Yaw += Mathf.Clamp(delta, -step, step);
		return Mathf.Abs(delta) <= step;
	}

	/// <summary>Чайка біля берега: допливає до місця, а далі стоїть і б'є з борту, не розвертаючись.</summary>
	private void ProcessBerthed(float dt)
	{
		if (_path.Count > 0)
		{
			FollowPath(dt);
			return;
		}
		if (Target is { IsAlive: true } target && IsInstanceValid(target) && _reload <= 0 && Stats.Damage > 0)
		{
			var toTarget = Flat(target.GlobalPosition - GlobalPosition);
			if (toTarget.Length() <= Stats.Range && toTarget.LengthSquared() > 0.0001f)
				FireAtClear(target, toTarget.Normalized());
		}
	}

	/// <summary>Висота воїна на сходнях: над корпусом чайки — палуба, далі — земля.</summary>
	private float DeckFloor(float ground)
	{
		if (Deck is not { } boat || !IsInstanceValid(boat))
			return ground;
		var along = Flat(GlobalPosition - boat.GlobalPosition);
		return along.Length() <= BowReach ? Mathf.Max(ground, boat.GlobalPosition.Y + DeckHeight) : ground;
	}
}
