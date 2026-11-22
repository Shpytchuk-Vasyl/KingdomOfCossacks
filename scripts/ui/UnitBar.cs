using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Смужка над воїном: зверху число здоров'я, під ним смужка здоров'я кольору сторони (свій під
/// керуванням — зелений, Корона — червона, козацькі міста — кольору свого прапора), а в керованого ще й помаранчева
/// смужка перезарядки, що наповнюється до пострілу. Малюється на екрані поверх 3D, тож однакова на будь-якій відстані.
/// Кладеться дитиною вузла, над яким висить (у сцені воїна — %Bar; Target тоді — батько), і щокадру стає над ним.
/// </summary>
public partial class UnitBar : Control
{
	public static readonly Color Own = new(0.36f, 0.85f, 0.3f);
	public static readonly Color Ally = new(0.3f, 0.62f, 1f);
	public static readonly Color Enemy = new(0.95f, 0.27f, 0.25f);
	private static readonly Color ReloadColor = new(1f, 0.62f, 0.12f);
	private static readonly Color Back = new(0.08f, 0.08f, 0.1f, 0.85f);

	private const float BarWidth = 72f;
	private const float HealthHeight = 11f;
	private const float ReloadHeight = 7f;
	private const float Gap = 3f;
	private const int FontSize = 18;
	private const float InspiredIcon = 18f;

	/// <summary>Над чим висить смужка (без цього — над батьківським 3D-вузлом) і на якій висоті над ним (у його координатах).</summary>
	public Node3D? Target { get; set; }
	[Export] public float Height { get; set; } = 2.3f;

	// Значення перемальовують смужку лише тоді, коли змінились: воїн виставляє їх щотику, а малювання
	// (з рядком числа здоров'я) щокадру для сотні смужок у великому бою смітило б пам'ять і час.
	public int Health { get => _health; set => Change(ref _health, value); }
	public int MaxHealth { get => _maxHealth; set => Change(ref _maxHealth, value); }
	public Color Fill { get => _fill; set => Change(ref _fill, value); }
	/// <summary>Наповнення перезарядки 0–1; null — смужки немає (не керований гравцем).</summary>
	public float? Reload { get => _reload; set => Change(ref _reload, value); }
	/// <summary>Чи показувати взагалі (гарнізон, що просто стоїть, — без смужки).</summary>
	public bool Shown { get; set; } = true;
	/// <summary>Підпис замість числа здоров'я (смужка облоги над будівлею — «Облога 40%»); null — число.</summary>
	public string? Caption { get => _caption; set => Change(ref _caption, value); }
	/// <summary>Від першої особи: смужка свого воїна — унизу посередині екрана, а не над головою (голови в кадрі немає).</summary>
	public bool Pinned { get; set; }
	/// <summary>Воїн у колі пісні свого кобзаря: ліворуч від числа здоров'я — золотий значок кобзаря.</summary>
	public bool Inspired { get => _inspired; set => Change(ref _inspired, value); }

	/// <summary>Наскільки вище за низ екрана стоїть приколота смужка (над рядком повідомлень).</summary>
	private const float PinnedMargin = 64f;

	private string? _caption;
	private bool _inspired;
	private int _health;
	private int _maxHealth = 1;
	private Color _fill = Ally;
	private float? _reload;
	private readonly StyleBoxFlat _back = Rounded(Back);
	// Окремі стилі: команди малювання посилаються на стиль, тож один спільний перефарбував би обидві смужки.
	private readonly StyleBoxFlat _healthFill = Rounded(Colors.White);
	private readonly StyleBoxFlat _reloadFill = Rounded(Colors.White);

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		// Смужка — частина вигляду: висить над воїном і на паузі, і у вітрині, де логіку воїна вимкнено.
		ProcessMode = ProcessModeEnum.Always;
		Target ??= GetParent() as Node3D;
		Size = new Vector2(BarWidth, FontSize + Gap + HealthHeight + Gap + ReloadHeight);
	}

	public override void _Process(double delta)
	{
		var camera = GetViewport().GetCamera3D();
		if (Target is null || camera is null)
			return;
		if (Pinned)
		{
			Visible = Shown;
			var screen = GetViewportRect().Size;
			Position = new Vector2((screen.X - BarWidth) / 2f, screen.Y - Size.Y - PinnedMargin);
			return;
		}
		// Height — у координатах Target: смужка масштабується разом із воїном.
		var spot = Target.ToGlobal(Vector3.Up * Height);
		Visible = Shown && !camera.IsPositionBehind(spot);
		if (!Visible)
			return;
		// Низ смужки здоров'я — над головою, по центру. Зсув не перемальовує: малюнок їде разом із вузлом.
		Position = camera.UnprojectPosition(spot) - new Vector2(BarWidth / 2f, FontSize + Gap + HealthHeight);
	}

	private void Change<T>(ref T field, T value)
	{
		if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value))
			return;
		field = value;
		QueueRedraw();
	}

	public override void _Draw()
	{
		var font = GetThemeDefaultFont();
		string text = Caption ?? Health.ToString();
		var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, FontSize);
		var textAt = new Vector2((BarWidth - textSize.X) / 2f, FontSize - 2f);
		DrawStringOutline(font, textAt, text, HorizontalAlignment.Left, -1, FontSize, 5, Back);
		DrawString(font, textAt, text, HorizontalAlignment.Left, -1, FontSize, Colors.White);

		if (Inspired)
		{
			// Значок — у темному кружечку, як число в обводці: видно і на траві, і на снігу. Звичайне 2D — і в Compatibility.
			var center = new Vector2(InspiredIcon / 2f, FontSize / 2f - 1f);
			DrawCircle(center, InspiredIcon / 2f + 2f, Back);
			DrawTextureRect(Icons.Get("kobzar"), new Rect2(center - Vector2.One * (InspiredIcon / 2f), Vector2.One * InspiredIcon), false, Widgets.Gold);
		}

		float top = FontSize + Gap;
		Bar(new Rect2(0, top, BarWidth, HealthHeight), (float)Health / Mathf.Max(MaxHealth, 1), _healthFill, Fill);
		if (Reload is { } reload)
			Bar(new Rect2(0, top + HealthHeight + Gap, BarWidth, ReloadHeight), reload, _reloadFill, reload >= 1f ? ReloadColor : ReloadColor.Darkened(0.35f));
	}

	private void Bar(Rect2 rect, float fraction, StyleBoxFlat fill, Color color)
	{
		DrawStyleBox(_back, rect.Grow(1.5f));
		fraction = Mathf.Clamp(fraction, 0f, 1f);
		if (fraction <= 0f)
			return;
		fill.BgColor = color;
		DrawStyleBox(fill, new Rect2(rect.Position, new Vector2(rect.Size.X * fraction, rect.Size.Y)));
	}

	private static StyleBoxFlat Rounded(Color color)
	{
		var box = new StyleBoxFlat { BgColor = color };
		box.SetCornerRadiusAll(4);
		return box;
	}
}
