using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Житель з файлу (скелет і анімації на місці). Кліп вибирає сам за рухом: стоїть — Still, іде — Moving.
/// Які кліпи зациклені — у налаштуваннях імпорту GLB (.glb.import). Воїни замість цього — сцени з AnimationTree (UnitView).
/// AnimationPlayer просуває <see cref="AnimationLod"/>: поза кадром — ні, далеко від камери — рідше.
/// </summary>
public partial class Actor : Node3D
{
	private const float MoveThreshold = 0.3f;
	private const float StopDelay = 0.15f;

	private readonly AnimationPlayer? _player;
	private AnimationLod? _lod;
	private Vector3 _last;
	private float _moving;
	private string _current = "";

	public string Still { get; set; } = "idle";
	public string Moving { get; set; } = "walk";

	public Actor() { }

	public Actor(Node3D model)
	{
		Name = "Actor";
		AddChild(model);
		_player = model.FindChild("AnimationPlayer", recursive: true, owned: false) as AnimationPlayer;
	}

	public override void _Ready()
	{
		_last = GlobalPosition;
		if (_player is not null)
			_lod = AnimationLod.Attach(this, new[] { _player });
	}

	public override void _Process(double delta)
	{
		if (_player is null)
			return;
		float dt = (float)delta;
		var step = GlobalPosition - _last;
		step.Y = 0;
		_last = GlobalPosition;
		_moving = dt > 0 && step.Length() / dt > MoveThreshold ? StopDelay : _moving - dt;
		Play(_moving > 0 ? Moving : Still);
		_lod?.Update(delta);
	}

	private void Play(string clip)
	{
		if (clip == _current || !_player!.HasAnimation(clip))
			return;
		_current = clip;
		_player.Play(clip);
	}
}
