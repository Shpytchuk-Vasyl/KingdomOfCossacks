using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Camera;

/// <summary>
/// Стратегічна камера. У режимі Авто висить високо під кутом, як ізометрія;
/// WASD / стрілки зсувають її, коліщатко миші наближає.
/// У режимі Контроль плавно опускається до вибраного юніта і йде за ним — згори й трохи ззаду (FollowDistance, FollowPitchDegrees),
/// або від першої особи (<see cref="FollowEyes"/>): камера в очах воїна, погляд — мишею чи пальцем (<see cref="Look"/>),
/// у кадрі — зброя (сцена viewModel у FollowEyes), а власне тіло — на шарі, якого камера не бачить.
/// </summary>
public partial class StrategyCamera : Camera3D
{
	[Export] public Vector3 Target { get; set; } = Vector3.Zero;
	[Export] public float Distance { get; set; } = 30f;
	[Export(PropertyHint.Range, "10,89")] public float PitchDegrees { get; set; } = 50f;
	[Export] public float YawDegrees { get; set; } = 45f;

	[Export] public float PanSpeed { get; set; } = 20f;
	[Export] public float MinDistance { get; set; } = 4f;
	[Export] public float MaxDistance { get; set; } = 60f;
	[Export] public float ZoomStep { get; set; } = 3f;

	/// <summary>
	/// Відстань за воїном у режимі Контроль. Людина ~0,7 м, тож 5 м — крупний план: воїна й ворогів поруч добре видно,
	/// а під кутом 55° видно ~10 м уперед: далі, ніж стріляє козак (9 м). Коліщатко чи щипок — у межах FollowMin/Max.
	/// </summary>
	[Export] public float FollowDistance { get; set; } = 5f;
	[Export] public float FollowMinDistance { get; set; } = 3f;
	[Export] public float FollowMaxDistance { get; set; } = 12f;
	[Export(PropertyHint.Range, "10,89")] public float FollowPitchDegrees { get; set; } = 55f;
	/// <summary>Камера дивиться трохи попереду воїна: він нижче центру, а вгорі видно, куди стріляти.</summary>
	[Export] public float FollowLookAhead { get; set; } = 1.2f;
	[Export] public float TransitionSpeed { get; set; } = 4f;

	private const float TouchPanFactor = 0.0022f;

	/// <summary>Чутливість миші від першої особи, градусів на піксель.</summary>
	[Export] public float MouseLookDegreesPerPixel { get; set; } = 0.15f;

	/// <summary>Чутливість пальця від першої особи (телефон), градусів на піксель.</summary>
	[Export] public float TouchLookDegreesPerPixel { get; set; } = 0.25f;

	/// <summary>Кут зору від першої особи: ширший за стратегічний, щоб бачити, хто збоку.</summary>
	[Export] public float FirstPersonFov { get; set; } = 72f;
	/// <summary>За скільки секунд камера «влітає» в очі воїна чи вилітає з них.</summary>
	[Export] public float EyesTransitionSeconds { get; set; } = 0.35f;
	/// <summary>Межі погляду вгору й униз, градуси.</summary>
	[Export] public float LookPitchMin { get; set; } = -70f;
	[Export] public float LookPitchMax { get; set; } = 55f;

	/// <summary>Шар, якого не бачить камера від першої особи (власне тіло воїна; той самий, що в UnitView).</summary>
	public uint HiddenInEyesLayer { get; set; } = 1u << 19;

	private float? _eyeHeight;
	private float _eyesBlend;
	private Transform3D _eyesFrom;
	private float _strategyFov = -1f;
	private Node3D? _viewModel;
	private float _kick;

	private Node3D? _follow;
	private float _followScale = 1f;
	private Vector3 _focus;
	private readonly Dictionary<int, Vector2> _touches = new();
	private float _pinchDistance;

	public bool IsFollowing => _follow is not null && IsInstanceValid(_follow);

	/// <summary>Камера в очах воїна.</summary>
	public bool IsFirstPerson => _eyeHeight is not null && IsFollowing;
	/// <summary>Камера згори долетіла до своєї цілі: що зараз на екрані, те там і лишиться.</summary>
	public bool IsSettled => !IsFollowing && _focus.DistanceSquaredTo(Target) < 0.25f;

	/// <summary>Куди дивиться камера від першої особи: поворот навколо вертикалі й нахил, радіани.</summary>
	public float LookYaw { get; set; }
	public float LookPitch { get; set; }

	/// <summary>Куди дивиться камера по землі (одиничний, без висоти).</summary>
	public Vector3 LookFlat => new(-Mathf.Sin(LookYaw), 0, -Mathf.Cos(LookYaw));

	/// <summary>Іти за воїном; distanceScale — для більших (чайка), щоб уміщалися в кадр.</summary>
	public void Follow(Node3D node, float distanceScale = 1f)
	{
		_follow = node;
		_followScale = distanceScale;
	}

	public void ReturnToStrategy()
	{
		LeaveEyes();
		_follow = null;
	}

	/// <summary>
	/// Від першої особи: камера летить в очі воїна (eyeHeight над ним) і дивиться туди ж, куди він (facing — його «вперед»).
	/// viewModel — зброя в кадрі (сцена в рамці камери; null — нічого).
	/// </summary>
	public void FollowEyes(Node3D node, float eyeHeight, Vector3 facing, PackedScene? viewModel)
	{
		_follow = node;
		_followScale = 1f;
		_eyeHeight = eyeHeight;
		_eyesBlend = 0f;
		_eyesFrom = GlobalTransform;
		LookYaw = Mathf.Atan2(-facing.X, -facing.Z);
		LookPitch = Mathf.DegToRad(-8f);
		if (_strategyFov < 0f)
			_strategyFov = Fov;
		CullMask &= ~HiddenInEyesLayer;
		_viewModel?.QueueFree();
		_viewModel = viewModel?.Instantiate<Node3D>();
		if (_viewModel is not null)
		{
			_viewModel.Visible = false;
			// Зброя в кадрі не кидає тіні: інакше під очима на землі висіла б тінь мушкета.
			foreach (var mesh in _viewModel.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
				mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			AddChild(_viewModel);
		}
	}

	/// <summary>З очей — назад угору (за воїном, якщо ще йдемо за ним).</summary>
	public void LeaveEyes()
	{
		if (_eyeHeight is null)
			return;
		_eyeHeight = null;
		CullMask |= HiddenInEyesLayer;
		if (_strategyFov > 0f)
			Fov = _strategyFov;
		_viewModel?.QueueFree();
		_viewModel = null;
	}

	/// <summary>Повернути погляд на стільки радіан (миша, палець): праворуч — додатне x, униз — додатне y.</summary>
	public void Look(Vector2 radians)
	{
		LookYaw -= radians.X;
		LookPitch = Mathf.Clamp(LookPitch - radians.Y, Mathf.DegToRad(LookPitchMin), Mathf.DegToRad(LookPitchMax));
	}

	/// <summary>Віддача зброї в кадрі (постріл, удар): смикається назад і вгору й повертається.</summary>
	public void Kick() => _kick = 1f;


	/// <summary>На телефоні екран у рази менший — камера ближче, щоб будівлі й люди не були крихітні.</summary>
	private const float PhoneDistanceFactor = 0.6f;

	public override void _Ready()
	{
		if (OS.HasFeature("mobile") || UI.ScreenSetup.EmulatingPhone)
			Distance = Mathf.Max(MinDistance, Distance * PhoneDistanceFactor);
		_focus = Target;
		Position = Target + Offset(Distance, PitchDegrees);
		LookAt(_focus);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		switch (@event)
		{
			case InputEventScreenTouch touch:
				if (touch.Pressed)
					_touches[touch.Index] = touch.Position;
				else
					_touches.Remove(touch.Index);
				_pinchDistance = 0;
				return;
			case InputEventScreenDrag drag:
				OnTouchDrag(drag);
				return;
			case InputEventMagnifyGesture magnify:
				Zoom(1f / magnify.Factor);
				return;
		}

		// Від першої особи миша (захоплена) повертає погляд, а коліщатко нічого не наближає.
		if (IsFirstPerson)
		{
			if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
				Look(motion.Relative * Mathf.DegToRad(MouseLookDegreesPerPixel));
			return;
		}

		if (@event is not InputEventMouseButton { Pressed: true } wheel)
			return;

		// Коліщатко наближає й за воїном під керуванням: там крок дрібніший, бо й відстань мала.
		float step = wheel.ButtonIndex switch
		{
			MouseButton.WheelUp => -1f,
			MouseButton.WheelDown => 1f,
			_ => 0f,
		};
		if (step == 0f)
			return;
		if (IsFollowing)
			FollowDistance = Mathf.Clamp(FollowDistance + step, FollowMinDistance, FollowMaxDistance);
		else
			Distance = Mathf.Clamp(Distance + step * ZoomStep, MinDistance, MaxDistance);
	}

	/// <summary>Множить відстань (щипок, жест трекпада): за воїном — у межах FollowMin/Max.</summary>
	private void Zoom(float factor)
	{
		if (IsFollowing)
			FollowDistance = Mathf.Clamp(FollowDistance * factor, FollowMinDistance, FollowMaxDistance);
		else
			Distance = Mathf.Clamp(Distance * factor, MinDistance, MaxDistance);
	}

	/// <summary>
	/// Один палець тягне карту, два пальці — щипок для зуму. За воїном карта не тягнеться, а щипок працює
	/// двома вільними пальцями: дотики до джойстиків сюди не доходять (їх забирає VirtualJoystick).
	/// </summary>
	private void OnTouchDrag(InputEventScreenDrag drag)
	{
		_touches[drag.Index] = drag.Position;
		if (_touches.Count == 1 && !IsFollowing)
		{
			float yaw = Mathf.DegToRad(YawDegrees);
			var forward = Vector3.Forward.Rotated(Vector3.Up, yaw);
			var right = Vector3.Right.Rotated(Vector3.Up, yaw);
			// Карта «прилипає» до пальця: що далі камера, то більше метрів на піксель.
			float metersPerPixel = Distance * TouchPanFactor;
			Target -= (right * drag.Relative.X - forward * drag.Relative.Y) * metersPerPixel;
		}
		else if (_touches.Count == 2)
		{
			var points = _touches.Values.ToArray();
			float distance = points[0].DistanceTo(points[1]);
			if (_pinchDistance > 0 && distance > 0)
				Zoom(_pinchDistance / distance);
			_pinchDistance = distance;
		}
	}

	public override void _Process(double delta)
	{
		// Камера живе в реальному часі: прискорення гри не повинно прискорювати камеру.
		float dt = (float)(delta / Engine.TimeScale);
		if (!IsFollowing)
			LeaveEyes();
		if (IsFirstPerson)
		{
			ProcessEyes(dt);
			return;
		}
		if (!IsFollowing)
			Pan(dt);

		var (focus, distance, pitch) = IsFollowing
			? (FollowPoint + LookAhead(), FollowDistance * _followScale, FollowPitchDegrees)
			: (Target, Distance, PitchDegrees);

		float t = 1f - Mathf.Exp(-TransitionSpeed * dt);
		_focus = _focus.Lerp(focus, t);
		Position = Position.Lerp(focus + Offset(distance, pitch), t);
		LookAt(_focus);
	}

	/// <summary>
	/// Від першої особи: камера в очах воїна, повернута туди, куди дивиться гравець. Спершу ~0,35 с летить з того місця,
	/// де була, далі — точно в очах (без запізнення, інакше «тіло» відставало б від погляду).
	/// </summary>
	private void ProcessEyes(float dt)
	{
		Look(UI.PlayerControls.ConsumeLook() * Mathf.DegToRad(TouchLookDegreesPerPixel));
		var eyes = new Transform3D(Basis.FromEuler(new Vector3(LookPitch, LookYaw, 0f)), FollowPoint + Vector3.Up * _eyeHeight!.Value);
		if (_eyesBlend < 1f)
		{
			_eyesBlend = Mathf.Min(1f, _eyesBlend + dt / Mathf.Max(EyesTransitionSeconds, 0.01f));
			float t = Mathf.SmoothStep(0f, 1f, _eyesBlend);
			GlobalTransform = _eyesFrom.InterpolateWith(eyes, t);
			Fov = Mathf.Lerp(_strategyFov, FirstPersonFov, t);
		}
		else
			GlobalTransform = eyes;
		_focus = FollowPoint;

		if (_viewModel is null)
			return;
		_viewModel.Visible = _eyesBlend >= 1f;
		_kick = Mathf.Max(0f, _kick - dt * 6f);
		_viewModel.Position = new Vector3(0, 0.02f * _kick, 0.06f * _kick);
		_viewModel.Rotation = new Vector3(0.12f * _kick, 0, 0);
	}

	private void Pan(float dt)
	{
		var input = new Vector2(
			(IsDown(Key.D, Key.Right) ? 1 : 0) - (IsDown(Key.A, Key.Left) ? 1 : 0),
			(IsDown(Key.W, Key.Up) ? 1 : 0) - (IsDown(Key.S, Key.Down) ? 1 : 0));
		if (input == Vector2.Zero)
			return;

		float yaw = Mathf.DegToRad(YawDegrees);
		var forward = Vector3.Forward.Rotated(Vector3.Up, yaw);
		var right = Vector3.Right.Rotated(Vector3.Up, yaw);
		// Чим далі камера, тим швидше вона рухається, щоб на екрані швидкість була однаковою.
		Target += (right * input.X + forward * input.Y).Normalized() * PanSpeed * (Distance / 30f) * dt;
	}

	/// <summary>Де те, за чим іде камера: свій керований воїн мережевої гри — там, де його видно (<see cref="IFollowTarget"/>).</summary>
	private Vector3 FollowPoint => _follow is IFollowTarget target ? target.FollowPosition : _follow!.GlobalPosition;

	/// <summary>Зсув «уперед від камери» по землі.</summary>
	private Vector3 LookAhead() => Vector3.Forward.Rotated(Vector3.Up, Mathf.DegToRad(YawDegrees)) * FollowLookAhead;

	private static bool IsDown(Key a, Key b) => Input.IsKeyPressed(a) || Input.IsKeyPressed(b);

	private Vector3 Offset(float distance, float pitchDegrees) =>
		new Vector3(0, 0, distance)
			.Rotated(Vector3.Right, Mathf.DegToRad(-pitchDegrees))
			.Rotated(Vector3.Up, Mathf.DegToRad(YawDegrees));
}
