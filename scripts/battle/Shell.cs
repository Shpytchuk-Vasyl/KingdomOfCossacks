using System.Linq;
using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Гарматне ядро. Летить по дузі в точку й вибухає: б'є всіх ворогів у радіусі
/// і руйнує стіни та вежі (з великим множником). Зі шкодою своїм (<see cref="IBattlefield.FriendlyFire"/>)
/// вибух не розбирає, хто свій: б'є всіх воїнів у радіусі. Свої стіни й вежі однаково не чіпає.
/// </summary>
public partial class Shell : Node3D
{
	private const float ArcFactor = 0.25f;
	private const float FlashSeconds = 0.25f;

	private IBattlefield _battle = null!;
	private Team _team;
	private UnitStats _stats = null!;
	private float _damage;
	private Vector3 _from;
	private Vector3 _to;
	private float _duration;
	private float _time;
	private MeshInstance3D _ball = null!;
	private MeshInstance3D? _flash;

	public void Setup(IBattlefield battle, Team team, UnitStats stats, float damage, Vector3 from, Vector3 to)
	{
		_battle = battle;
		_team = team;
		_stats = stats;
		_damage = damage;
		_from = from;
		_to = new Vector3(to.X, 0.2f, to.Z);
		_duration = Mathf.Max(_from.DistanceTo(_to) / Mathf.Max(stats.BulletSpeed, 1f), 0.2f);
	}

	/// <summary>Ядро гармаша в точку target: вилітає з дула гармати перед гармашем, а не з-над його голови.</summary>
	public static void Fire<TBattle>(TBattle battle, Unit shooter, Vector3 target) where TBattle : Node, IBattlefield
	{
		var shell = new Shell();
		shell.Setup(battle, shooter.Team, shooter.Stats, shooter.EffectiveDamage, shooter.ShellOrigin, target);
		battle.AddChild(shell);
	}

	public override void _Ready()
	{
		_ball = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f },
			MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.1f, 0.1f, 0.1f) },
		};
		AddChild(_ball);
		GlobalPosition = _from;
		Audio.AudioManager.Play(Audio.Sound.Cannon, _from);
	}

	public override void _PhysicsProcess(double delta)
	{
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled)
			return;
		_time += Sim.Delta(delta);
		if (_flash is not null)
		{
			if (_time > _duration + FlashSeconds)
				SimNode.Remove(this);
			return;
		}

		float k = Mathf.Min(_time / _duration, 1f);
		float arc = _from.DistanceTo(_to) * ArcFactor * 4f * k * (1f - k);
		GlobalPosition = _from.Lerp(_to, k) + Vector3.Up * arc;
		if (k >= 1f)
			Explode();
	}

	private void Explode()
	{
		Audio.AudioManager.Play(Audio.Sound.Explosion, _to);
		var center = new Vector2(_to.X, _to.Z);
		var victims = _battle.Units
			.Where(u => (u.Team != _team || _battle.FriendlyFire) && u.IsAlive && Flat(u.GlobalPosition).DistanceTo(center) <= _stats.SplashRadius)
			.ToList();
		foreach (var unit in victims)
			unit.TakeDamage(_damage * _stats.BonusAgainst(unit.Stats));

		var structures = _battle.Structures
			.Where(s => s.Faction != _team && s.IsStanding
				&& Flat(s.GlobalPosition).DistanceTo(center) <= _stats.SplashRadius + s.StructureRadius)
			.ToList();
		foreach (var structure in structures)
			structure.TakeStructureDamage(_damage * _stats.StructureMultiplier);

		_ball.Visible = false;
		_flash = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = _stats.SplashRadius, Height = _stats.SplashRadius },
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1f, 0.6f, 0.2f, 0.45f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			},
		};
		AddChild(_flash);
	}

	private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
}
