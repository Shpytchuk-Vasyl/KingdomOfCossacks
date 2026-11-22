using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Куля самопала (або вежі). Летить прямо, влучає в першого ворога або ворожу споруду
/// на своєму шляху. Тому свій частокіл — це ще й укриття від ворожих куль.
/// Зі шкодою своїм (<see cref="IBattlefield.FriendlyFire"/>) куля воїна б'є першого, в кого влучила, — і свого;
/// крізь свої стіни летить усе одно (стріляють з-за частоколу), а куля вежі йде згори, понад головами своїх.
/// </summary>
public partial class Bullet : Node3D
{
	// Промах летить трохи далі дальності пострілу, але не через усе поле в чужі дуелі.
	private const float RangeOvershoot = 1.3f;

	private IBattlefield _battle = null!;
	private Team _team;
	private float _damage;
	private float _structureMultiplier;
	private UnitStats? _shooterStats;
	private Unit? _shooter;
	private Vector3 _velocity;
	private float _life;
	private float _maxLifetime;

	public void Setup(IBattlefield battle, Team team, float damage, Vector3 velocity, float range,
		float structureMultiplier = 0f, UnitStats? shooterStats = null, Unit? shooter = null)
	{
		_shooter = shooter;
		_battle = battle;
		_team = team;
		_damage = damage;
		_velocity = velocity;
		_structureMultiplier = structureMultiplier;
		_shooterStats = shooterStats;
		_maxLifetime = range * RangeOvershoot / velocity.Length();
	}

	/// <summary>Куля воїна: з position у бік direction, зі швидкістю, дальністю й шкодою його зброї.</summary>
	public static void Fire<TBattle>(TBattle battle, Unit shooter, Vector3 position, Vector3 direction)
		where TBattle : Node, IBattlefield
	{
		var bullet = new Bullet();
		bullet.Setup(battle, shooter.Team, shooter.EffectiveDamage, direction * shooter.Stats.BulletSpeed,
			shooter.Stats.Range, shooter.Stats.StructureMultiplier, shooter.Stats, shooter);
		battle.AddChild(bullet);
		bullet.GlobalPosition = position;
	}

	public override void _Ready()
	{
		AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.08f, Height = 0.16f },
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1f, 0.9f, 0.4f),
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			},
		});
	}

	public override void _PhysicsProcess(double delta)
	{
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled)
			return;
		float dt = Sim.Delta(delta);
		var from = GlobalPosition;
		var to = from + _velocity * dt;
		var a = new Vector2(from.X, from.Z);
		var b = new Vector2(to.X, to.Z);

		// Перевіряємо весь відрізок польоту за кадр, щоб швидка куля не «проскакувала» крізь ціль.
		// Індексом, а не foreach: інтерфейсний перелік виділяв би пам'ять на кожну кулю щотику.
		Unit? hit = null;
		var units = _battle.Units;
		bool friendlyFire = _shooter is not null && _battle.FriendlyFire;
		for (int i = 0; i < units.Count; i++)
		{
			var unit = units[i];
			if (unit.Team == _team && !friendlyFire || unit == _shooter || !unit.IsAlive)
				continue;

			var center = new Vector2(unit.GlobalPosition.X, unit.GlobalPosition.Z);
			if (DistanceToSegment(center, a, b) < unit.HitRadius)
			{
				hit = unit;
				break;
			}
		}

		if (hit is not null)
		{
			// «Заговорений від куль» (характерник): частина куль відскакує з іскрою.
			if (hit.Stats.BulletWard > 0f && GD.Randf() < hit.Stats.BulletWard)
			{
				Ricochet(to);
				SimNode.Remove(this);
				return;
			}
			float bonus = _shooterStats?.BonusAgainst(hit.Stats) ?? 1f;
			hit.TakeDamage(_damage * bonus);
			SimNode.Remove(this);
			return;
		}

		var structures = _battle.Structures;
		for (int i = 0; i < structures.Count; i++)
		{
			var structure = structures[i];
			if (structure.Faction == _team || !structure.IsStanding)
				continue;

			var center = new Vector2(structure.GlobalPosition.X, structure.GlobalPosition.Z);
			if (DistanceToSegment(center, a, b) < structure.StructureRadius)
			{
				structure.TakeStructureDamage(_damage * _structureMultiplier);
				SimNode.Remove(this);
				return;
			}
		}

		GlobalPosition = to;
		_life += dt;
		if (_life > _maxLifetime)
			SimNode.Remove(this);
	}

	/// <summary>Іскра на місці кулі, що відскочила від заговореного: спалах на десяту частку секунди.</summary>
	private void Ricochet(Vector3 at)
	{
		if (GetParent() is not Node3D field)
			return;
		var spark = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f, RadialSegments = 8, Rings = 4 },
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1f, 0.95f, 0.6f),
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		field.AddChild(spark);
		spark.GlobalPosition = at;
		var tween = spark.CreateTween();
		tween.TweenProperty(spark, "scale", Vector3.One * 2.2f, 0.12f);
		tween.Parallel().TweenProperty(spark, "transparency", 1f, 0.12f);
		tween.TweenCallback(Callable.From(spark.QueueFree));
	}

	private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
	{
		var ab = b - a;
		float lengthSquared = ab.LengthSquared();
		float t = lengthSquared < 1e-6f ? 0f : Mathf.Clamp((p - a).Dot(ab) / lengthSquared, 0f, 1f);
		return p.DistanceTo(a + ab * t);
	}
}
