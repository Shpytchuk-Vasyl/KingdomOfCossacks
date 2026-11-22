using Godot;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Мініатюра будівлі для меню будівництва: та сама модель, що й на карті,
/// у власному маленькому 3D-світі з камерою під тим самим кутом і сонцем.
/// Малюється один раз (UpdateMode.Once) — і заново лише тоді, коли змінився розмір або модель:
/// після зміни розміру старий кадр недійсний (на телефоні там сміття), а щокадрове малювання
/// десятків мініатюр коштувало б дорого.
/// Згладжування — як у головного вікна (<see cref="Settings.ApplyGlobal"/>): мініатюр десятки, і з MSAA кожна тримає у
/// відеопам'яті ще й буфери зразків, тож на низькій графіці, де вікно без згладжування, обходяться без нього й вони.
/// Модель дає <see cref="BuildPicker"/>, по одній мініатюрі за кадр. Буфери мініатюр звільняються разом із меню.
/// </summary>
public partial class BuildingPreview : SubViewportContainer
{
	/// <summary>Кадр для звичайної будівлі (≤ 2 м заввишки): ортографічна камера й точка, куди вона дивиться.</summary>
	private const float BaseFrame = 3.6f;
	private const float BaseLookHeight = 0.6f;
	private static readonly Vector3 CameraOffset = new(4, 4, 4);

	private SubViewport _viewport = null!;
	private Node3D _stage = null!;
	private Camera3D _camera = null!;
	private Node3D? _model;

	public BuildingPreview()
	{
		Stretch = true;
		CustomMinimumSize = new Vector2(150, 110);
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public override void _Ready()
	{
		_viewport = new SubViewport
		{
			OwnWorld3D = true,
			TransparentBg = true,
			Msaa3D = GetTree().Root.Msaa3D,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
		};
		AddChild(_viewport);

		_stage = new Node3D();
		_viewport.AddChild(_stage);
		_viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, -35, 0), LightEnergy = 1.1f });
		var environment = new Godot.Environment
		{
			AmbientLightSource = Godot.Environment.AmbientSource.Color,
			AmbientLightColor = Colors.White,
			AmbientLightEnergy = 0.5f,
			BackgroundMode = Godot.Environment.BGMode.ClearColor,
		};
		_viewport.AddChild(new WorldEnvironment { Environment = environment });
		_camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = BaseFrame };
		_viewport.AddChild(_camera);
		Frame(0f);
		// Розмір контейнера стає відомим після розкладки (і може змінитися) — кадр треба намалювати під новий розмір.
		Resized += Redraw;
	}

	/// <summary>Модель уже дано (<see cref="Show"/>).</summary>
	public bool HasModel => _model is not null;

	public void Show(BuildingDef def, int level)
	{
		_model?.QueueFree();
		// Та сама модель, що стоятиме на карті: з файлу (models.json), а якщо його немає — з коду.
		_model = ModelLibrary.Building(def.Id, level, out _)
			?? BuildingModels.Build(def.Id, new Color(def.ColorHex));
		_stage.AddChild(_model);
		// Плита трави під будівлею, як клітинка на карті.
		LowPoly.Box(_model, new Vector3(1.8f, 0.08f, 1.8f), new Vector3(0, -0.04f, 0), new Color(0.45f, 0.62f, 0.3f));
		Frame(_model.HasMeta("height") ? (float)_model.GetMeta("height") : 0f);
		Redraw();
	}

	/// <summary>
	/// Кадр під висоту моделі: звичайні будівлі — у сталому кадрі (BaseFrame), високі (церква-школа, вежа) — камера відходить,
	/// щоб баня чи шпиль не обрізались. Кадр залежить лише від моделі, тож між оновленнями не змінюється.
	/// </summary>
	private void Frame(float height)
	{
		float look = Mathf.Max(BaseLookHeight, height * 0.4f);
		_camera.Size = Mathf.Max(BaseFrame, height * 1.75f);
		var target = new Vector3(0, look, 0);
		_camera.LookAtFromPosition(target + CameraOffset, target, Vector3.Up);
	}

	private void Redraw()
	{
		if (_viewport is not null)
			_viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
	}
}
