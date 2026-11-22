using Godot;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Керування від першої особи: гравець дивиться очима воїна. Пішій повертається туди, куди дивиться камера
/// (гармаш — повільно, гармату крутять), кінь — за рухом. Постріл чи удар — у бік погляду: ЛКМ на ПК (курсор захоплено),
/// кнопка пострілу на телефоні — там ще й легка доводка на ворога біля хрестика, бо пальцем точно не навести.
/// Гармаш кидає ядро туди, куди дивиться на землі (не далі дальності й у межах дуги гармати).
/// </summary>
public partial class Unit
{
	/// <summary>Доводка на телефоні: ворог не далі за стільки градусів від хрестика.</summary>
	private const float AimAssistDegrees = 7f;

	/// <summary>Від першої особи (камера в очах): дивиться за поглядом (пішій — тримає приціл), постріл — у бік погляду.</summary>
	private ControlIntent EyesAim(Camera.StrategyCamera camera)
	{
		var look = camera.LookFlat;
		float distance = Stats.Range;
		if (Stats.Artillery)
		{
			// Ядро падає там, куди дивишся на землі; у небо чи далі дальності — на дальність.
			var ground = _battle.RayToGround(camera.GlobalPosition, -camera.GlobalBasis.Z);
			distance = ground is { } point ? Mathf.Min(FlatDistance(point), Stats.Range) : Stats.Range;
		}
		// Видно лише те, чого немає в погляді: коло слова кобзаря й коло, куди впаде ядро.
		bool showAim = Role == UnitRole.Kobzar || Stats.Artillery;
		ShowAim(showAim, ClampToArc(look), distance);

		bool fire = PlayerControls.TouchMode
			? PlayerControls.ConsumeFire(out _)
			: Input.MouseMode == Input.MouseModeEnum.Captured && Input.IsMouseButtonPressed(MouseButton.Left);
		var direction = fire && PlayerControls.TouchMode ? AimAssist(look) : look;
		return new ControlIntent(Vector3.Zero, direction, distance, FaceMode.Hold, fire);
	}

	/// <summary>Телефон: ворог біля хрестика (у межах дальності) — постріл точно в нього, інакше — куди дивишся.</summary>
	private Vector3 AimAssist(Vector3 look)
	{
		float reach = (Stats.Melee ? Stats.Range + 0.8f : Stats.Range) * 1.1f;
		float best = Mathf.DegToRad(AimAssistDegrees);
		var direction = look;
		var units = _battle.Units;
		for (int i = 0; i < units.Count; i++)
		{
			var enemy = units[i];
			if (enemy.Team == Team || !enemy.IsAlive || enemy.IsHidden)
				continue;
			var to = Flat(enemy.GlobalPosition - GlobalPosition);
			float distance = to.Length();
			if (distance < 0.01f || distance > reach)
				continue;
			float angle = look.AngleTo(to / distance);
			if (angle < best)
			{
				best = angle;
				direction = to / distance;
			}
		}
		return direction;
	}

	/// <summary>Камера від першої особи — в очах цього воїна (власне тіло не малюється, смужка — внизу екрана).</summary>
	public void SetFirstPerson(bool value) => _view.FirstPerson = value;

	/// <summary>Висота очей цього воїна над землею, м (зі сцени воїна).</summary>
	public float EyeHeight => _view.EyeHeight;
}
