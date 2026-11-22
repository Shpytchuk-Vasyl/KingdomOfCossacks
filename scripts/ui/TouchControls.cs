using System;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Сенсорне керування воїном у режимі Контроль двома джойстиками: лівий — рух,
/// правий — приціл (потягни й відпусти — постріл; короткий дотик — автоприціл), хрестик — вийти з керування.
/// Джойстики й хрестик — лише в сенсорному режимі. Кнопка особливої дії — і на ПК, на тому самому місці над правим
/// джойстиком: «Висадка» з чайки з десантом (на ПК ще клавіша E) або вміння воїна — морок характерника
/// (клавіша Q), з лічильником перезарядки. «Очі» (клавіша V: перша особа ↔ згори) — ліворуч, над лівим
/// джойстиком (на ПК — у лівому нижньому куті). Морок і «Очі» — самі значки, без підпису: на ПК під значком
/// лише клавіша, назва — у підказці під мишею.
/// Від першої особи на телефоні правого джойстика немає: права половина екрана — погляд пальцем (<see cref="LookPad"/>),
/// а на місці джойстика — кнопка пострілу; посередині — хрестик. Шар показується лише поки гравець керує воїном.
/// </summary>
public partial class TouchControls : CanvasLayer
{
	private const float EdgeMargin = 24f;
	private const float ExitSize = 64f;
	private const float ActionSize = 72f;
	private const float FireSize = 120f;
	private const float LookPadTop = 90f;

	private Func<bool> _isControlling = () => false;
	private Action _release = () => { };
	private Func<bool> _canLand = () => false;
	private Action _land = () => { };
	private Func<Ability?> _ability = () => null;
	private Action _useAbility = () => { };
	private Func<bool> _canUseEyes = () => false;
	private Func<bool> _inEyes = () => false;
	private Action _toggleEyes = () => { };
	private VirtualJoystick _move = null!;
	private VirtualJoystick _aim = null!;
	private Control _root = null!;
	private LookPad _lookPad = null!;
	private Crosshair _crosshair = null!;
	private Button _exit = null!;
	private Button _landButton = null!;
	private Button _abilityButton = null!;
	private Button _eyesButton = null!;
	private Button _fireButton = null!;
	private string _abilityIcon = "";

	/// <summary>Вміння керованого воїна: значок, підпис і скільки секунд до готовності (0 — готове).</summary>
	public readonly record struct Ability(string Icon, string Caption, float Cooldown);

	public VirtualJoystick MoveStick => _move;
	public VirtualJoystick AimStick => _aim;

	/// <summary>Усе, чого гравець торкається пальцем, — для перевірки розкладки на екранах різних розмірів.</summary>
	internal Control[] InteractiveControlsForTest() => new Control[] { _move, _aim, _fireButton, _exit, _landButton, _abilityButton, _eyesButton };

	/// <summary>
	/// canLand / land — кнопка «Висадка», ability / useAbility — кнопка вміння, canUseEyes / inEyes / toggleEyes — «Очі»
	/// (поле бою міста); у прототипі бою їх немає.
	/// </summary>
	public void Setup(Func<bool> isControlling, Action release, Func<bool>? canLand = null, Action? land = null,
		Func<Ability?>? ability = null, Action? useAbility = null,
		Func<bool>? canUseEyes = null, Func<bool>? inEyes = null, Action? toggleEyes = null)
	{
		_isControlling = isControlling;
		_release = release;
		_canLand = canLand ?? (() => false);
		_land = land ?? (() => { });
		_ability = ability ?? (() => null);
		_useAbility = useAbility ?? (() => { });
		_canUseEyes = canUseEyes ?? (() => false);
		_inEyes = inEyes ?? (() => false);
		_toggleEyes = toggleEyes ?? (() => { });
	}

	public override void _Ready()
	{
		Layer = 3;
		_root = new SafeAreaRoot();
		AddChild(_root);

		// Перша в дереві — під усіма кнопками: дотик до кнопки сюди не доходить.
		_lookPad = new LookPad();
		_root.AddChild(_lookPad);
		_crosshair = new Crosshair();
		_root.AddChild(_crosshair);

		_move = new VirtualJoystick { Name = "Move" };
		_root.AddChild(_move);
		_move.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);

		_aim = new VirtualJoystick { Name = "Aim" };
		_root.AddChild(_aim);
		_aim.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
		_aim.Released += PlayerControls.RequestFire;

		// Постріл від першої особи (телефон): куди дивишся, з легкою доводкою на ворога біля хрестика.
		_fireButton = Widgets.IconButton("battle", "", () => { }, FireSize);
		_fireButton.Name = "Fire";
		_fireButton.ButtonDown += () => PlayerControls.RequestFire(Vector2.Zero);
		_root.AddChild(_fireButton);

		// Хрестик над правим джойстиком: великий палець дістає, а текст на вузькому екрані не влазив.
		_exit = Widgets.IconButton("close", "", () => _release(), ExitSize);
		_exit.Name = "Exit";
		_root.AddChild(_exit);

		// Особлива дія — ліворуч від хрестика: «Висадка» (гравець сам вирішує, коли десанту сходити) чи вміння.
		_landButton = Widgets.IconButton("flag", Text.Tr("Висадка") + KeyHint("E"), () => _land(), ActionSize);
		_landButton.Name = "Land";
		_root.AddChild(_landButton);
		_abilityButton = Widgets.IconButton("morok", KeyHint("Q"), () => _useAbility(), ActionSize);
		_abilityButton.Name = "Ability";
		// Секунди перезарядки — поверх значка, тож з обведенням, щоб читались на будь-якому тлі.
		_abilityButton.AddThemeConstantOverride("outline_size", 6);
		_abilityButton.AddThemeColorOverride("font_outline_color", Colors.Black);
		if (PlayerControls.TouchMode)
			_abilityButton.AddThemeFontSizeOverride("font_size", 26);
		_root.AddChild(_abilityButton);
		_eyesButton = Widgets.IconButton("eyes", KeyHint("V"), () => _toggleEyes(), ActionSize);
		_eyesButton.Name = "Eyes";
		_eyesButton.TooltipText = Text.Tr("Очі") + " (V)";
		_root.AddChild(_eyesButton);

		Visible = false;
	}

	public override void _Process(double delta)
	{
		bool controlling = _isControlling();
		bool touch = PlayerControls.TouchMode && controlling;
		if (controlling != Visible)
		{
			Visible = controlling;
			PlayerControls.Reset();
		}
		if (!controlling)
			return;

		bool eyes = _inEyes();
		_move.Visible = touch;
		_aim.Visible = touch && !eyes;
		_lookPad.Visible = touch && eyes;
		_fireButton.Visible = touch && eyes;
		_crosshair.Visible = eyes;
		_exit.Visible = touch;
		_landButton.Visible = _canLand();
		_eyesButton.Visible = _canUseEyes();
		_eyesButton.Modulate = eyes ? Widgets.Gold : Colors.White;
		ShowAbility(_ability());

		// Джойстики тримаються нижніх кутів за будь-якого розміру екрана.
		var screen = _root.Size;
		_move.Position = new Vector2(EdgeMargin, screen.Y - _move.Size.Y - EdgeMargin);
		_aim.Position = new Vector2(screen.X - _aim.Size.X - EdgeMargin, screen.Y - _aim.Size.Y - EdgeMargin);
		_fireButton.Position = _aim.Position + (_aim.Size - _fireButton.Size) / 2f;
		_exit.Position = new Vector2(screen.X - ExitSize - EdgeMargin, _aim.Position.Y - ExitSize - EdgeMargin);
		// Верхня смуга (настрій, меню) лишається доступною — панель огляду нижче за неї.
		_lookPad.Position = new Vector2(screen.X / 2f, LookPadTop);
		_lookPad.Size = new Vector2(screen.X / 2f, screen.Y - LookPadTop);
		_crosshair.Position = (screen - _crosshair.Size) / 2f;

		// Особлива дія — у ряд справа наліво: на телефоні від хрестика над джойстиком, на ПК — від правого нижнього кута.
		float right = touch ? _exit.Position.X - EdgeMargin : screen.X - EdgeMargin;
		foreach (var button in new[] { _landButton, _abilityButton })
		{
			if (!button.Visible)
				continue;
			var size = button.Size;
			float y = touch ? _aim.Position.Y - size.Y - EdgeMargin : screen.Y - size.Y - EdgeMargin;
			button.Position = new Vector2(right - size.X, y);
			right -= size.X + EdgeMargin / 2f;
		}
		// «Очі» — ліворуч: на телефоні над лівим джойстиком, на ПК — у лівому нижньому куті.
		_eyesButton.Position = new Vector2(EdgeMargin,
			(touch ? _move.Position.Y : screen.Y) - _eyesButton.Size.Y - EdgeMargin);

		if (!touch)
			return;
		PlayerControls.Move = _move.Value;
		PlayerControls.Aim = eyes ? Vector2.Zero : _aim.Value;
		PlayerControls.Aiming = !eyes && _aim.Active;
	}

	/// <summary>На ПК — клавіша під значком: від першої особи курсор захоплено, і кнопку мишею не натиснеш.</summary>
	private static string KeyHint(string key) => PlayerControls.TouchMode ? "" : key;

	/// <summary>Кнопка вміння: готове — сам значок (на ПК ще клавіша), ні — секунди до готовності поверх значка (кнопка тьмяна).</summary>
	private void ShowAbility(Ability? ability)
	{
		_abilityButton.Visible = ability is not null;
		if (ability is not { } a)
			return;
		if (a.Icon != _abilityIcon)
		{
			_abilityIcon = a.Icon;
			_abilityButton.Icon = Icons.Get(a.Icon);
			_abilityButton.TooltipText = a.Caption + " (Q)";
		}
		bool ready = a.Cooldown <= 0f;
		_abilityButton.Disabled = !ready;
		_abilityButton.Text = ready ? KeyHint("Q") : Mathf.CeilToInt(a.Cooldown).ToString(System.Globalization.CultureInfo.InvariantCulture);
		_abilityButton.Modulate = ready ? Colors.White : new Color(1f, 1f, 1f, 0.6f);
	}
}
