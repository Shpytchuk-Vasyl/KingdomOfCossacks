using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Сонце (scenes/sun.tscn). Дальність тіней з .tscn — найбільша; коли камера наближена (до людей, за
/// керованим воїном — 4–12 м), тіні рахуються лише до найдальшої видимої землі. Тоді в карту тіней не
/// потрапляє те, чого не видно (на 8 м це дві третини трикутників тіней), а ближній каскад стає чіткішим.
/// Тіні є лише у високій графіці (<see cref="Settings.Graphics"/>); інші набори їх вимикають — одразу, без перезапуску
/// сцени.
/// </summary>
public partial class Sun : DirectionalLight3D, ISettingsListener
{
	/// <summary>Запас за найдальшою видимою землею: згасання тіней (останні 20 % дальності) — за краєм кадру.</summary>
	private const float Reserve = 1.25f;
	private const float MinDistance = 15f;
	/// <summary>Менші зміни не застосовуються, щоб не перебудовувати каскади від кожного руху камери.</summary>
	private const float Step = 1f;

	private float _maxDistance;

	public override void _Ready()
	{
		_maxDistance = DirectionalShadowMaxDistance;
		AddToGroup(ISettingsListener.Group);
		ApplySettings();
	}

	public void ApplySettings() => ShadowEnabled = Settings.Graphics.Shadows;

	public override void _Process(double delta)
	{
		if (!ShadowEnabled || GetViewport().GetCamera3D() is not { } camera)
			return;
		float distance = Mathf.Clamp(VisibleGroundDepth(camera) * Reserve, MinDistance, _maxDistance);
		if (Mathf.Abs(distance - DirectionalShadowMaxDistance) >= Step || distance == _maxDistance && DirectionalShadowMaxDistance != _maxDistance)
			DirectionalShadowMaxDistance = distance;
	}

	/// <summary>
	/// Глибина (уздовж погляду камери) землі у верхньому краї кадру — найдальшої видимої. Камера без крену,
	/// тож уздовж усього верхнього краю вона однакова. Якщо вгорі небо — без обмеження.
	/// </summary>
	private static float VisibleGroundDepth(Camera3D camera)
	{
		var top = new Vector2(camera.GetViewport().GetVisibleRect().Size.X / 2f, 0f);
		var origin = camera.ProjectRayOrigin(top);
		var ray = camera.ProjectRayNormal(top);
		if (ray.Y > -0.01f)
			return float.MaxValue;
		float along = -origin.Y / ray.Y;
		return along * ray.Dot(-camera.GlobalBasis.Z);
	}
}
