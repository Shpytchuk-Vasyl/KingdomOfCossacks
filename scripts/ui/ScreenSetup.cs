using System.Linq;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>Відступи від країв екрана в координатах інтерфейсу.</summary>
public readonly record struct Insets(float Left, float Top, float Right, float Bottom)
{
	public Insets Scaled(float factor) => new(Left * factor, Top * factor, Right * factor, Bottom * factor);
}

/// <summary>
/// Екран (автозавантаження). Робить три речі:
/// 1. Масштаб інтерфейсу за щільністю пікселів: на телефоні кнопки мають бути не дрібніші за ~48 dp,
///    тож висота інтерфейсу там менша за базові 720 (до 480), а все більше.
/// 2. Безпечна зона: виріз камери й смуга жестів (з Android), плюс відступ від заокруглених кутів,
///    про які система не повідомляє.
/// 3. Прапорець --phone: на ПК імітує телефон 2400×1080 (420 dpi) у вікні вдвічі меншому — з тим самим
///    масштабом, вирізом зліва, жестами знизу й чорними заокругленими кутами поверх гри (видно на знімках).
/// </summary>
public partial class ScreenSetup : CanvasLayer
{
	public const float BaseHeight = 720f;
	private const float MinHeight = 480f;
	/// <summary>Скільки пікселів інтерфейсу на 1 dp висоти екрана: 1,3 — кнопка 56 px ≈ 43 dp.</summary>
	private const float PixelsPerDp = 1.3f;
	private const float CornerMarginDp = 12f;

	private const float PhoneDensity = 2.625f;
	private static readonly Vector2I PhoneScreen = new(2400, 1080);
	private const int PhoneWindowDivisor = 2;
	// У фізичних пікселях телефона.
	private const float PhoneCutout = 100f;
	private const float PhoneGestureBar = 48f;
	private const float PhoneCornerRadius = 110f;

	private static ScreenSetup? _instance;

	/// <summary>Фізичних пікселів вікна на 1 dp; 0 — ПК, масштаб не чіпаємо.</summary>
	private float _density;
	private bool _phone;

	public static bool EmulatingPhone => _instance?._phone ?? false;

	/// <summary>Безпечна зона, задана тестом (у пікселях інтерфейсу) замість справжньої.</summary>
	internal static Insets? InsetsForTest { get; set; }

	/// <summary>Безпечна зона в координатах інтерфейсу цього вікна.</summary>
	public static Insets SafeInsets(Viewport viewport)
	{
		if (InsetsForTest is { } forced)
			return forced;
		if (_instance is null)
			return default;
		var window = DisplayServer.WindowGetSize();
		float toCanvas = viewport.GetVisibleRect().Size.Y / Mathf.Max(window.Y, 1);
		var px = _instance.WindowInsets();
		float corner = _instance._density * CornerMarginDp;
		return new Insets(
			Mathf.Max(px.Left, corner), Mathf.Max(px.Top, corner),
			Mathf.Max(px.Right, corner), Mathf.Max(px.Bottom, corner)).Scaled(toCanvas);
	}

	public override void _Ready()
	{
		_instance = this;
		Layer = 128;
		_phone = CommandLine.Has("--phone");
		if (_phone)
		{
			if (!System.Linq.Enumerable.Contains(OS.GetCmdlineArgs(), "--resolution"))
				DisplayServer.WindowSetSize(PhoneScreen / PhoneWindowDivisor);
			_density = PhoneDensity / PhoneWindowDivisor;
			AddChild(new DeviceFrame());
		}
		else if (OS.HasFeature("mobile"))
		{
			_density = DisplayServer.ScreenGetDpi() / 160f;
		}

		GetTree().Root.SizeChanged += ApplyScale;
		ApplyScale();
		// Налаштування графіки, яких ніхто інший не читає (чіткість 3D головного вікна), — до першої сцени.
		Settings.ApplyGlobal(GetTree());

		if (CommandLine.Value("--snap") is { } path)
			Snap(path);
		if (Debug.PerfMonitor.IsRequested())
			AddChild(new Debug.PerfMonitor());
	}

	/// <summary>
	/// --snap=шлях.png [--snap-after=секунди] [--snap-press=Текст кнопки]: знімок будь-якої сцени (з вікном) і вихід.
	/// --snap-press спершу натискає кнопку з таким текстом — щоб зняти підменю.
	/// </summary>
	private async void Snap(string path)
	{
		float after = CommandLine.Value("--snap-after") is { } value
			? float.Parse(value, System.Globalization.CultureInfo.InvariantCulture)
			: 2f;
		await ToSignal(GetTree().CreateTimer(after, processAlways: true, processInPhysics: false, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
		if (CommandLine.Value("--snap-tap") is { } tap)
		{
			// Частки ширини й висоти екрана: "0.5,0.6". Клік мишею в координатах вікна, як справжній тап.
			var parts = tap.Split(',');
			var fraction = new Vector2(
				float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
				float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
			var position = (Vector2)DisplayServer.WindowGetSize() * fraction;
			foreach (bool pressed in new[] { true, false })
				Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = position, GlobalPosition = position });
			GD.Print($"[snap] тап у {position}");
			await ToSignal(GetTree().CreateTimer(0.5, processAlways: true, processInPhysics: false, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
		}
		// Кілька кнопок поспіль через «|»: --snap-press=Будувати|›
		foreach (string text in (CommandLine.Value("--snap-press") ?? "").Split('|', System.StringSplitOptions.RemoveEmptyEntries))
		{
			var button = System.Linq.Enumerable.FirstOrDefault(
				GetTree().Root.FindChildren("*", nameof(Button), recursive: true, owned: false).OfType<Button>(),
				b => b.Text == text && b.IsVisibleInTree());
			button?.EmitSignal(BaseButton.SignalName.Pressed);
			GD.Print($"[snap] натиснуто «{text}»: {(button is null ? "не знайдено" : "так")}");
			await ToSignal(GetTree().CreateTimer(0.5, processAlways: true, processInPhysics: false, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
		}
		await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
		var error = GetViewport().GetTexture().GetImage().SavePng(path);
		GD.Print($"[snap] {path}: {error}");
		GetTree().Quit();
	}

	/// <summary>«Назад» Android (quit_on_go_back вимкнено в project.godot) — екрану, що вміє його обробити.</summary>
	public override void _Notification(int what)
	{
		// Під екраном завантаження сцена ще будується — «Назад» нікуди вести.
		if (what != NotificationWMGoBackRequest || LoadingScreen.IsLoading)
			return;
		var handler = GetTree().GetNodesInGroup(IBackHandler.Group).OfType<IBackHandler>().FirstOrDefault();
		if (handler is not null)
			handler.GoBack();
		else
			GetTree().Quit();
	}

	/// <summary>Вирізи й жести у пікселях вікна.</summary>
	internal Insets WindowInsets()
	{
		if (_phone)
			return new Insets(PhoneCutout, 0, 0, PhoneGestureBar).Scaled(1f / PhoneWindowDivisor);
		if (!OS.HasFeature("mobile"))
			return default;

		var safe = DisplayServer.GetDisplaySafeArea();
		var position = DisplayServer.WindowGetPosition();
		var size = DisplayServer.WindowGetSize();
		return new Insets(
			Mathf.Max(0, safe.Position.X - position.X),
			Mathf.Max(0, safe.Position.Y - position.Y),
			Mathf.Max(0, position.X + size.X - safe.End.X),
			Mathf.Max(0, position.Y + size.Y - safe.End.Y));
	}

	internal static float PhoneCornerRadiusInWindow => PhoneCornerRadius / PhoneWindowDivisor;

	private void ApplyScale()
	{
		if (_density <= 0)
			return;
		float dpHeight = DisplayServer.WindowGetSize().Y / _density;
		float height = Mathf.Clamp(dpHeight * PixelsPerDp, MinHeight, BaseHeight);
		GetTree().Root.ContentScaleFactor = BaseHeight / height;
	}
}
