using System.Linq;
using Godot;
using KingdomOfCossacks.Audio;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Дощ і буря на карті міста (scenes/rain.tscn), коли <see cref="Colony.Weather"/> не сонячна:
/// <list type="bullet">
/// <item>краплі — один <see cref="GpuParticles3D"/> (один виклик малювання, вершини рахує GPU) у коробці між камерою
/// й землею. Коробка йде за камерою, повернута за її поворотом, і масштабується з відстанню до землі, тож дощ на
/// екрані однаковий і на 5 м, і на 30 м. Лише на високій графіці (<see cref="ShowsDrops"/>); на низькій і середній крапель
/// немає;</item>
/// <item>на будь-якій графіці: сонце тьмяніше, тіні блідіші, кольори блякліші, серпанок сіріший і ближчий, шелест дощу (синтезований
/// <see cref="SoundSynth.RainLoop"/>, гучність звуків — з налаштувань).</item>
/// </list>
/// Погода міняється раз на добу, тож вона не вмикається стрибком, а наростає й згасає за кілька секунд.
/// Буря — усі краплі (<see cref="GpuParticles3D.Amount"/>), дощ — частина (<see cref="RainShare"/>).
/// Розміри, швидкість і вигляд крапель — у сцені (матеріал частинок і QuadMesh).
/// </summary>
public partial class Rain : Node3D, ISettingsListener
{
	/// <summary>Відстань від камери до землі, за якої коробка дощу має масштаб 1 (як у сцені).</summary>
	private const float ReferenceDistance = 20f;
	/// <summary>Звук на повну силу бурі, дБ.</summary>
	private const float StormVolumeDb = -12f;

	[Export] public Colony? Colony { get; set; }
	[Export] public DirectionalLight3D? Sun { get; set; }

	/// <summary>Частка крапель у звичайний дощ (буря — 1).</summary>
	[Export(PropertyHint.Range, "0,1")] public float RainShare { get; set; } = 0.55f;
	/// <summary>На скільки тьмяніє сонце в бурю (у дощ — пропорційно менше).</summary>
	[Export(PropertyHint.Range, "0,1")] public float SunDim { get; set; } = 0.5f;
	/// <summary>На скільки блідішають тіні в бурю (хмари — світло розсіяне).</summary>
	[Export(PropertyHint.Range, "0,1")] public float ShadowFade { get; set; } = 0.5f;
	/// <summary>На скільки тьмяніє розсіяне світло неба в бурю.</summary>
	[Export(PropertyHint.Range, "0,1")] public float AmbientDim { get; set; } = 0.3f;
	/// <summary>На скільки блякнуть кольори в бурю (корекція в тональному проході, який і так є).</summary>
	[Export(PropertyHint.Range, "0,1")] public float Desaturate { get; set; } = 0.3f;
	/// <summary>Колір серпанку в бурю.</summary>
	[Export] public Color WetFog { get; set; } = new(0.52f, 0.56f, 0.6f);
	/// <summary>У скільки разів ближче починається серпанок у бурю.</summary>
	[Export(PropertyHint.Range, "0.2,1")] public float WetFogBegin { get; set; } = 0.55f;
	/// <summary>За скільки секунд погода повністю змінюється.</summary>
	[Export] public float FadeSeconds { get; set; } = 3f;

	private GpuParticles3D _drops = null!;
	private AudioStreamPlayer _sound = null!;
	private Environment? _environment;
	private float _sunEnergy;
	private float _shadowOpacity;
	private float _ambient;
	/// <summary>Чи увімкнена корекція кольору й без дощу (колірна гама SceneEnvironment) — тоді дощ її не вимикає.</summary>
	private bool _adjustment;
	private float _saturation = 1f;
	private Color _fog;
	private float _fogBegin;
	/// <summary>Сила дощу зараз: 0 — сухо, 1 — буря.</summary>
	private float _wet;
	private float _appliedWet = -1f;
	private bool _showDrops;

	/// <summary>Краплі — лише на високій графіці: на телефоні за замовчуванням середня, і там їх немає.</summary>
	public static bool ShowsDrops(GraphicsQuality quality) => quality == GraphicsQuality.High;

	/// <summary>Сила дощу для погоди: сухо 0, дощ — частка, буря 1.</summary>
	public float Strength(Weather weather) => weather switch
	{
		Weather.Rain => RainShare,
		Weather.Storm => 1f,
		_ => 0f,
	};

	public override void _Ready()
	{
		_drops = GetNode<GpuParticles3D>("%Drops");
		_sound = GetNode<AudioStreamPlayer>("%Sound");
		if (Sun is not null)
		{
			_sunEnergy = Sun.LightEnergy;
			_shadowOpacity = Sun.ShadowOpacity;
		}
		AddToGroup(ISettingsListener.Group);
		ApplySettings();
		// Серпанок ставить Colony (SceneEnvironment) — після нас, тож беремо його кадром пізніше.
		Callable.From(FindEnvironment).CallDeferred();
		// Збережена місія чи --weather: дощ уже йде — без наростання (погоду зі збереження місто ставить наприкінці
		// завантаження).
		UI.LoadingScreen.AfterLoad(() =>
		{
			if (Colony is not null && IsInstanceValid(this))
				_wet = Strength(Colony.Weather);
		});
	}

	public void ApplySettings()
	{
		_showDrops = ShowsDrops(Settings.Graphics.Quality);
		_appliedWet = -1f;
	}

	private void FindEnvironment()
	{
		var world = GetTree().CurrentScene ?? GetParent();
		if (world?.FindChildren("*", nameof(WorldEnvironment), true, false).OfType<WorldEnvironment>().FirstOrDefault() is not { Environment: { } environment })
			return;
		_environment = environment;
		_ambient = environment.AmbientLightEnergy;
		_adjustment = environment.AdjustmentEnabled;
		_saturation = environment.AdjustmentSaturation;
		_fog = environment.FogLightColor;
		_fogBegin = environment.FogDepthBegin;
		_appliedWet = -1f;
	}

	public override void _Process(double delta)
	{
		if (Colony is null)
			return;
		// Справжній час, а не ігровий: на швидкості ×3 дощ не падає втричі швидше.
		float real = RealTimer.Seconds(delta);
		_wet = Mathf.MoveToward(_wet, Strength(Colony.Weather), real / Mathf.Max(FadeSeconds, 0.01f));
		_drops.SpeedScale = 1f / Mathf.Max(Engine.TimeScale, 0.01f);
		if (Mathf.Abs(_wet - _appliedWet) > 0.001f)
			Apply(_wet);
		if (_drops.Emitting)
			Follow();
	}

	/// <summary>Краплі, світло, серпанок і звук під силу дощу.</summary>
	private void Apply(float wet)
	{
		_appliedWet = wet;
		bool drops = _showDrops && wet > 0.01f;
		if (_drops.Emitting != drops)
			_drops.Emitting = drops;
		_drops.Visible = drops;
		_drops.AmountRatio = Mathf.Clamp(wet, 0.05f, 1f);

		if (Sun is not null)
		{
			Sun.LightEnergy = _sunEnergy * (1f - SunDim * wet);
			Sun.ShadowOpacity = _shadowOpacity * (1f - ShadowFade * wet);
		}
		if (_environment is not null)
		{
			_environment.AmbientLightEnergy = _ambient * (1f - AmbientDim * wet);
			_environment.AdjustmentEnabled = _adjustment || wet > 0.01f;
			_environment.AdjustmentSaturation = _saturation * (1f - Desaturate * wet);
			_environment.FogLightColor = _fog.Lerp(WetFog, wet);
			_environment.FogDepthBegin = _fogBegin * Mathf.Lerp(1f, WetFogBegin, wet);
		}

		float volume = wet * Settings.SoundVolume;
		if (volume <= 0.01f)
		{
			_sound.Stop();
			return;
		}
		_sound.VolumeDb = StormVolumeDb + Mathf.LinearToDb(volume);
		if (!_sound.Playing)
		{
			_sound.Stream ??= SoundSynth.RainLoop();
			_sound.Play();
		}
	}

	/// <summary>
	/// Коробка крапель — посередині між камерою й землею під центром кадру, повернута за камерою навколо
	/// вертикалі (краплі падають прямо вниз), розміром під відстань до землі.
	/// </summary>
	private void Follow()
	{
		if (GetViewport().GetCamera3D() is not { } camera)
			return;
		var origin = camera.GlobalPosition;
		var forward = -camera.GlobalBasis.Z;
		float distance = forward.Y < -0.05f ? origin.Y / -forward.Y : ReferenceDistance;
		float scale = Mathf.Clamp(distance / ReferenceDistance, 0.3f, 2.5f);
		float yaw = Mathf.Atan2(-forward.X, -forward.Z);
		GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * scale), origin + forward * (distance * 0.5f));
	}
}
