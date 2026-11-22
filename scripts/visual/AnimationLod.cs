using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Анімації лише тим, кого видно. Скелет (65 кісток, кліп і поза) коштує ~35–57 мкс на фігуру за кадр, тож:
/// фігура поза кадром (чи схована) не анімується зовсім, дрібна на екрані (далеко від камери) —
/// раз на 2–4 кадри, зсунуто між фігурами, щоб навантаження не збивалося в один кадр.
/// Як: кожен AnimationPlayer / AnimationTree фігури переходить у ручний режим (callback_mode_process = Manual),
/// а власник (Actor, UnitView) наприкінці свого _Process кличе <see cref="Update"/> — той просуває їх
/// накопиченим часом. Тож кліп нічого не пропускає: повернувшись у кадр, фігура стоїть там, де мала б бути
/// (тіло вже лежить, удар уже завершився). Видимість — сам цей вузол: вбудований VisibleOnScreenNotifier3D
/// з рамкою навколо фігури. Без вікна (--headless) фігур «не видно»: анімації там лише ставлять першу позу.
/// Низька графіка в налаштуваннях (<see cref="Settings.Graphics"/>) — кроки вдвічі довші (<see cref="CoarseSteps"/>);
/// дуже низька — фігура далі за <see cref="FigureVisibleTo"/> не малюється зовсім (рушій сам відкидає її сітки за
/// відстанню; смужка здоров'я — окремий 2D-шар, її видно й далі).
/// </summary>
public partial class AnimationLod : VisibleOnScreenNotifier3D, ISettingsListener
{
	/// <summary>Дуже низька графіка: далі за стільки метрів від камери людей і коней не малюємо (камера телефона — 18 м).</summary>
	private const float FigureVisibleTo = 35f;
	private const float FigureVisibleMargin = 2f;
	/// <summary>Висота фігури на екрані (пікселі) → раз на скільки кадрів оновлювати; дрібніші — <see cref="FarStep"/>.</summary>
	private static readonly (float Pixels, int Step)[] Steps = { (40f, 1), (20f, 2), (10f, 3) };
	private const int FarStep = 4;
	/// <summary>
	/// Низька графіка (Settings: без плавних анімацій) — усі вдвічі рідше: ближні через кадр, далекі — раз на 8.
	/// Рух фігур (позиція) не змінюється, лише поза скелета смикається частіше.
	/// </summary>
	private static readonly (float Pixels, int Step)[] CoarseSteps = { (40f, 2), (20f, 4), (10f, 6) };
	private const int CoarseFarStep = 8;
	private const float DefaultHeight = 0.7f;

	/// <summary>false — усі фігури щокадру, як без цієї оптимізації (для замірів: --perf-off=anim_lod).</summary>
	public static bool Enabled { get; set; } = true;

	// Камера одна на кадр — рахується для першої фігури, решта беруть готове.
	private static ulong _cameraFrame = ulong.MaxValue;
	private static Vector3 _eye;
	private static float _pixelsAtMeter;

	private readonly AnimationMixer[] _mixers = System.Array.Empty<AnimationMixer>();
	/// <summary>Усі сітки фігури (тіло, зброя, кінь): їм дуже низька графіка ставить відстань, далі якої не малювати.</summary>
	private GeometryInstance3D[] _geometry = System.Array.Empty<GeometryInstance3D>();
	private readonly float _height = DefaultHeight;
	private ulong _phase;
	private double _pending;
	private bool _posed;

	public AnimationLod() { }

	private AnimationLod(AnimationMixer[] mixers, Aabb bounds, float height)
	{
		Name = nameof(AnimationLod);
		_mixers = mixers;
		_height = height;
		// Із запасом на пів зросту: лежаче тіло, зброя, тінь біля краю кадру.
		Aabb = bounds.Grow(bounds.Size.Y * 0.5f);
		foreach (var mixer in mixers)
			mixer.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
	}

	/// <summary>
	/// Перевести анімації фігури на ручне просування й додати їй цей вузол. Власник уже в дереві сцени
	/// (виклик з _Ready): з його сіток рахується рамка видимості й висота на екрані.
	/// </summary>
	public static AnimationLod Attach(Node3D owner, IEnumerable<AnimationMixer> mixers)
	{
		var bounds = Bounds(owner, out float height);
		var lod = new AnimationLod(mixers.ToArray(), bounds, height);
		lod._geometry = owner.FindChildren("*", nameof(GeometryInstance3D), recursive: true, owned: false).OfType<GeometryInstance3D>().ToArray();
		owner.AddChild(lod);
		lod._phase = lod.GetInstanceId() % 12;
		lod.AddToGroup(ISettingsListener.Group);
		lod.ApplySettings();
		return lod;
	}

	/// <summary>Дуже низька графіка — далеких фігур не малювати; інакше — без обмеження.</summary>
	public void ApplySettings()
	{
		float far = Settings.Graphics.Minimal ? FigureVisibleTo : 0f;
		foreach (var geometry in _geometry)
		{
			if (!IsInstanceValid(geometry))
				continue;
			geometry.VisibilityRangeEnd = far;
			geometry.VisibilityRangeEndMargin = far > 0f ? FigureVisibleMargin : 0f;
		}
	}

	/// <summary>Щокадру з _Process власника, після того як він виставив стан (кліп, перехід, дію).</summary>
	public void Update(double delta)
	{
		_pending += delta;
		// Першу позу — завжди, навіть поза кадром: інакше фігура з'явилася б у кадрі в T-позі.
		if (Enabled && _posed && !IsOnScreen())
			return;
		int step = Enabled ? Step() : 1;
		if (_posed && step > 1 && (Engine.GetProcessFrames() + _phase) % (ulong)step != 0)
			return;
		foreach (var mixer in _mixers)
		{
			if (mixer.Active)
				mixer.Advance(_pending);
		}
		_pending = 0;
		_posed = true;
	}

	private int Step()
	{
		RefreshCamera(GetViewport());
		if (_pixelsAtMeter <= 0)
			return 1;
		float pixels = _pixelsAtMeter * _height / Mathf.Max(_eye.DistanceTo(GlobalPosition), 0.1f);
		bool smooth = Settings.Graphics.SmoothAnimation;
		foreach (var (min, step) in smooth ? Steps : CoarseSteps)
		{
			if (pixels >= min)
				return step;
		}
		return smooth ? FarStep : CoarseFarStep;
	}

	private static void RefreshCamera(Viewport viewport)
	{
		ulong frame = Engine.GetProcessFrames();
		if (frame == _cameraFrame)
			return;
		_cameraFrame = frame;
		var camera = viewport.GetCamera3D();
		if (camera is null || camera.Projection != Camera3D.ProjectionType.Perspective)
		{
			_pixelsAtMeter = 0;
			return;
		}
		_eye = camera.GlobalPosition;
		_pixelsAtMeter = viewport.GetVisibleRect().Size.Y / (2f * Mathf.Tan(Mathf.DegToRad(camera.Fov) * 0.5f));
	}

	/// <summary>Рамка фігури (сітки зі скелетом, інакше всі сітки) у просторі власника й висота у світі.</summary>
	private static Aabb Bounds(Node3D owner, out float worldHeight)
	{
		var meshes = owner.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).OfType<MeshInstance3D>()
			.Where(m => m.Mesh is not null).ToList();
		if (meshes.Any(m => m.Skin is not null))
			meshes.RemoveAll(m => m.Skin is null);
		if (meshes.Count == 0)
		{
			worldHeight = DefaultHeight;
			float local = DefaultHeight / Mathf.Max(owner.GlobalBasis.Scale.Y, 0.01f);
			return new Aabb(new Vector3(-local / 2f, 0, -local / 2f), new Vector3(local, local, local));
		}

		var toLocal = owner.GlobalTransform.AffineInverse();
		Aabb localBounds = default, worldBounds = default;
		for (int i = 0; i < meshes.Count; i++)
		{
			var world = meshes[i].GlobalTransform * meshes[i].GetAabb();
			localBounds = i == 0 ? toLocal * world : localBounds.Merge(toLocal * world);
			worldBounds = i == 0 ? world : worldBounds.Merge(world);
		}
		worldHeight = Mathf.Max(worldBounds.Size.Y, 0.1f);
		return localBounds;
	}
}
