using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Небо, розсіяне світло й тонування — спільні для всіх 3D-сцен. Вигляд налаштовано за відео Coding Quests
/// «Why 3D Games Look Bad in Godot» (__docs/architecture/rendering.md, «Світло й середовище»): тепле нижче сонце (scenes/sun.tscn),
/// небо підсвічує тіні синім, AgX замість Filmic, легка колірна гама, серпанок кольору неба й низький туман біля землі.
/// Усе це — у тональному проході й тумані, які й так є, тож майже не коштує ні на ПК, ні на телефоні (рендерер Mobile).
/// </summary>
public static class SceneEnvironment
{
	/// <summary>
	/// Сонце з тінями під стратегічну камеру — scenes/sun.tscn: 2 каскади замість 4, тіні до 50 м
	/// (камера — 30 м на ПК, 18 м на телефоні), ближній каскад — половина дальності. Наближена камера
	/// зменшує дальність до видимої землі (<see cref="Visual.Sun"/>).
	/// Атлас тіней на телефоні 1024 (project.godot, size.mobile). Тіні кидають дерева, будівлі й люди;
	/// трава, квіти, кущі, каміння й пеньки — ні (WorldMap). Сцени карти й полігону ставлять сонце
	/// вузлом у .tscn, сцени з коду — через <see cref="Sun"/>.
	/// </summary>
	public const string SunScene = "res://scenes/sun.tscn";

	/// <summary>
	/// Розсіяне світло неба: тіні й неосвітлені боки беруть синяву неба, а освітлені лишаються теплими від сонця —
	/// саме це прибирає «пласкість»: при 0,4 її ще видно.
	/// </summary>
	public const float AmbientEnergy = 0.6f;

	public static DirectionalLight3D Sun() => GD.Load<PackedScene>(SunScene).Instantiate<DirectionalLight3D>();

	public static void AddTo(Node parent)
	{
		var sky = new ProceduralSkyMaterial
		{
			SkyTopColor = new Color(0.32f, 0.55f, 0.85f),
			SkyHorizonColor = new Color(0.75f, 0.85f, 0.95f),
			GroundBottomColor = new Color(0.3f, 0.36f, 0.25f),
			GroundHorizonColor = new Color(0.68f, 0.75f, 0.7f),
		};

		parent.AddChild(new WorldEnvironment
		{
			Environment = new Godot.Environment
			{
				BackgroundMode = Godot.Environment.BGMode.Sky,
				Sky = new Sky { SkyMaterial = sky },
				AmbientLightSource = Godot.Environment.AmbientSource.Sky,
				AmbientLightEnergy = AmbientEnergy,
				// AgX м'якше стискає яскраве (тепле сонце не вигорає в біле) і темніше тримає тіні, ніж Filmic.
				TonemapMode = Godot.Environment.ToneMapper.Agx,
				TonemapExposure = 1.12f,
				TonemapAgxContrast = 1.32f,
				// Колірна гама таблицею (LUT) у тому самому тональному проході: тіні трохи сині, світле трохи тепле.
				AdjustmentEnabled = true,
				AdjustmentColorCorrection = ColorGrade(),
				// AgX знебарвлює яскраве — для мультяшного low-poly повертаємо соковитість трави й дахів.
				AdjustmentSaturation = Saturation,
				// Серпанок далеко за картою: ліс за краєм тане в небі, а не обривається. Колір — з неба (повітряна
				// перспектива): угорі синіше, біля обрію світліше.
				FogEnabled = true,
				FogMode = Godot.Environment.FogModeEnum.Depth,
				FogLightColor = sky.SkyHorizonColor,
				FogDensity = Haze,
				FogAerialPerspective = 0.5f,
				FogDepthBegin = 60f,
				FogDepthEnd = 130f,
				// Низький туман: трохи над водою й у долинах, ноги людей у ньому, а дахи й крони — ні.
				FogHeight = MistTop,
				FogHeightDensity = MistDensity,
			},
		});
	}

	/// <summary>Насиченість після AgX (1 — як дає AgX; дощ знебарвлює від цього значення, Rain).</summary>
	public const float Saturation = 1.2f;

	/// <summary>Наскільки густий далекий серпанок (у режимі Depth — найбільша сила; за замовчуванням Godot лише 0,01).</summary>
	public const float Haze = 0.6f;

	/// <summary>Висота над рівнем води, звідки починається низький туман, м.</summary>
	public const float MistTop = 0.15f;

	/// <summary>Як швидко туман густішає донизу: на рівні води ~6 %, у долині на 0,5 м нижче — ~23 %.</summary>
	public const float MistDensity = 0.4f;

	/// <summary>
	/// Таблиця кольорів по каналах (GradientTexture1D: кожен канал шукається окремо): у темному синій трохи вищий,
	/// червоний нижчий, у світлому — навпаки. Зсуви по 1–3 %, щоб гама була відчутна, але не помітна сама по собі.
	/// </summary>
	private static GradientTexture1D ColorGrade() => new()
	{
		Width = 256,
		Gradient = new Gradient
		{
			Offsets = new[] { 0f, 0.2f, 0.5f, 0.8f, 1f },
			Colors = new[]
			{
				new Color(0f, 0f, 0.025f),
				new Color(0.19f, 0.2f, 0.225f),
				new Color(0.505f, 0.5f, 0.49f),
				new Color(0.815f, 0.8f, 0.775f),
				new Color(1f, 0.995f, 0.97f),
			},
		},
	};
}
