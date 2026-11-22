using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Вигляд воїна — сцена scenes/units/&lt;тип&gt;.tscn (UnitView: моделі, анімації, кільце вибору, здоров'я),
/// правиться в редакторі. Тут лише лінія прицілу та зв'язок з боєм: перезарядка — дія, смерть — падіння.
/// </summary>
public partial class Unit
{
	private UnitView _view = null!;

	public override void _Ready()
	{
		_view = UnitView.Create(Stats.TypeId);
		AddChild(_view);
		UpdateBar();
		// _Process — лише передбачений вигляд свого керованого воїна в мережевій грі (Unit.Predict.cs).
		SetProcess(false);
	}

	/// <summary>Постріл чи удар: перезарядка й кліп дії, що вкладається в неї (melee — удар шаблею стрільця впритул).</summary>
	private void StartReload(bool melee = false)
	{
		// Ударив чи вистрілив — морок спадає.
		if (IsHidden)
			EndMorok();
		_reload = Stats.ReloadTime;
		if (melee)
			_view.Melee(Stats.ReloadTime);
		else
			_view.Attack(Stats.ReloadTime);
		// Від першої особи — віддача зброї в кадрі.
		if (IsPlayerControlled && _battle.Camera.IsFirstPerson)
			_battle.Camera.Kick();
	}

	private MeshInstance3D? _aimLine;
	private MeshInstance3D? _aimDisc;

	/// <summary>
	/// Приціл, поки гравець тягне правий джойстик: жовта смуга від воїна в бік прицілу на дальність пострілу.
	/// Кобзар замість смуги має коло довкола себе — спів іде на всі боки, як хвиля. Гармаш — тонку смугу
	/// й коло там, куди впаде ядро, завбільшки з вибух: видно, кого зачепить. Напрямок — у світі,
	/// бо кінні й чайка за прицілом не повертаються.
	/// </summary>
	private void ShowAim(bool visible, Vector3 direction, float length)
	{
		if (!visible)
		{
			if (_aimLine is not null)
				_aimLine.Visible = false;
			if (_aimDisc is not null)
				_aimDisc.Visible = false;
			return;
		}

		// Воїн не масштабований і крутиться лише навколо Y, тож світовий напрямок — у його рамку. Приціл — від того місця,
		// де воїна видно (у мережевій грі вигляд іде попереду, Unit.Predict.cs).
		var local = direction.Rotated(Vector3.Up, -Rotation.Y);
		var origin = _view.Position;
		bool kobzar = Role == UnitRole.Kobzar;
		if (!kobzar)
		{
			_aimLine ??= AimMesh(new BoxMesh { Size = new Vector3(Stats.Artillery ? 0.08f : 0.15f, 0.04f, 1f) }, 0.55f);
			_aimLine.Visible = true;
			length = Mathf.Max(length, 1f);
			_aimLine.Rotation = new Vector3(0, Mathf.Atan2(local.X, local.Z), 0);
			_aimLine.Scale = new Vector3(1f, 1f, length);
			_aimLine.Position = origin + Vector3.Up * 0.12f + local * (length / 2f);
		}

		float radius = kobzar ? Stats.Range : Stats.Artillery ? Stats.SplashRadius : 0f;
		if (radius <= 0f)
		{
			if (_aimDisc is not null)
				_aimDisc.Visible = false;
			return;
		}
		_aimDisc ??= AimMesh(new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 0.02f, RadialSegments = 48 }, 0.3f);
		_aimDisc.Visible = true;
		_aimDisc.Scale = new Vector3(radius, 1f, radius);
		_aimDisc.Position = origin + Vector3.Up * 0.1f + (kobzar ? Vector3.Zero : local * length);
	}

	private MeshInstance3D AimMesh(Mesh mesh, float alpha)
	{
		var instance = new MeshInstance3D
		{
			Mesh = mesh,
			MaterialOverride = new StandardMaterial3D
			{
				AlbedoColor = new Color(1f, 0.85f, 0.2f, alpha),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			},
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(instance);
		return instance;
	}

	/// <summary>
	/// Смужка над воїном: здоров'я кольору сторони (Корона — червона, козацькі міста — кольору свого прапора,
	/// щоб у протистоянні було видно, чий загін), а в керованого — ще й перезарядка. Видно лише тоді, коли вона щось
	/// каже: воїн у бою (є ціль), поранений чи під керуванням. Гарнізон у місті — без смужок.
	/// </summary>
	private void UpdateBar() => _view.ShowStatus(Hp, Stats.MaxHp,
		IsPlayerControlled ? UI.UnitBar.Own : Team == Team.Royals ? UI.UnitBar.Enemy : Team == Team.Cossacks ? UI.UnitBar.Ally : Team.Color(),
		IsPlayerControlled && Stats.ReloadTime > 0 ? 1f - ReloadLeft / Stats.ReloadTime : null,
		IsPlayerControlled || Hp < Stats.MaxHp || Target is not null || StructureTarget is not null || Inspired,
		Inspired);
}
