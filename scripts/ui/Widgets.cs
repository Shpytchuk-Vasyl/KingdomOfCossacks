using System;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Дрібні спільні елементи інтерфейсу в дусі референсу: кольорова картка ресурсу зі значком і числом,
/// кнопка-значок, зірки рівня, рядок «складники → результат».
/// </summary>
public static class Widgets
{
	public const float CardSize = 44f;
	public const float ButtonSize = 56f;
	public static readonly Color Lacking = new(0.95f, 0.3f, 0.25f);
	public static readonly Color Gold = new(0.98f, 0.8f, 0.3f);

	/// <summary>Картка ресурсу: значок на кольоровому тлі групи, число внизу. lacking — червона рамка.</summary>
	public static PanelContainer ResourceCard(ResourceType resource, int amount, bool lacking = false) =>
		Card(Icons.IdOf(resource), ResourceInfo.DisplayColor(resource), amount.ToString(System.Globalization.CultureInfo.CurrentCulture), lacking);

	/// <summary>
	/// Картка ціни: вистачає — просто «6», бракує — «1/6» червоним (скільки є / скільки треба).
	/// Так видно, чого й скільки бракує, без окремого напису «Бракує: …».
	/// </summary>
	public static PanelContainer CostCard(ResourceType resource, int need, int have)
	{
		var culture = System.Globalization.CultureInfo.CurrentCulture;
		bool lacking = have < need;
		string caption = lacking ? $"{Math.Max(0, have).ToString(culture)}/{need.ToString(culture)}" : need.ToString(culture);
		return Card(Icons.IdOf(resource), ResourceInfo.DisplayColor(resource), caption, lacking);
	}

	/// <summary>Картка з будь-яким значком (вода, воїн, науки): колір тла й підпис.</summary>
	public static PanelContainer Card(string icon, Color color, string caption, bool lacking = false)
	{
		var style = new StyleBoxFlat
		{
			BgColor = color.Darkened(0.55f),
			BorderColor = lacking ? Lacking : color.Lightened(0.15f),
			ContentMarginLeft = 3,
			ContentMarginRight = 3,
			ContentMarginTop = 3,
			ContentMarginBottom = 1,
		};
		style.SetBorderWidthAll(lacking ? 3 : 2);
		style.SetCornerRadiusAll(6);

		var card = new PanelContainer { CustomMinimumSize = new Vector2(CardSize, CardSize + 14), MouseFilter = Control.MouseFilterEnum.Ignore };
		card.AddThemeStyleboxOverride("panel", style);
		var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		box.AddThemeConstantOverride("separation", 0);
		card.AddChild(box);
		var image = Icons.Make(icon, CardSize - 12, Colors.White);
		image.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
		box.AddChild(image);
		var label = new Label { Text = caption, HorizontalAlignment = HorizontalAlignment.Center };
		label.AddThemeFontSizeOverride("font_size", 15);
		if (lacking)
			label.AddThemeColorOverride("font_color", Lacking.Lightened(0.3f));
		box.AddChild(label);
		return card;
	}

	/// <summary>Квадратна кнопка зі значком і (за бажанням) підписом під ним.</summary>
	public static Button IconButton(string icon, string caption, Action onPressed, float size = ButtonSize)
	{
		var button = new Button
		{
			Icon = Icons.Get(icon),
			ExpandIcon = true,
			IconAlignment = HorizontalAlignment.Center,
			VerticalIconAlignment = caption == "" ? VerticalAlignment.Center : VerticalAlignment.Top,
			Text = caption,
			CustomMinimumSize = new Vector2(size, size),
			FocusMode = Control.FocusModeEnum.None,
		};
		if (caption != "")
		{
			button.CustomMinimumSize = new Vector2(Math.Max(size, 72), size + 18);
			button.AddThemeFontSizeOverride("font_size", 14);
		}
		button.AddThemeConstantOverride("icon_max_width", (int)(size * 0.62f));
		button.Pressed += onPressed;
		return button;
	}

	/// <summary>Зірки рівня: золоті — досягнутий рівень, тьмяні — ще можна покращити.</summary>
	public static HBoxContainer Stars(int level, int maxLevel)
	{
		var row = Row(1);
		for (int i = 0; i < maxLevel; i++)
			row.AddChild(Icons.Make("star", 18, i < level ? Gold : new Color(1, 1, 1, 0.25f)));
		return row;
	}

	/// <summary>Знак між картками рецепта, як у референсі: «=» і «+».</summary>
	public static Label Sign(string text)
	{
		var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
		label.AddThemeFontSizeOverride("font_size", 20);
		return label;
	}

	/// <summary>Смужка з поділками, як у референсі: одна поділка — одне місце (працівник, воїн, мешканець).</summary>
	public static HBoxContainer Segments(int filled, int total, Color color, float width = 170)
	{
		var row = Row(2);
		float segment = total > 0 ? (width - 2 * (total - 1)) / total : width;
		for (int i = 0; i < total; i++)
		{
			row.AddChild(new ColorRect
			{
				Color = i < filled ? color : new Color(1, 1, 1, 0.15f),
				CustomMinimumSize = new Vector2(segment, 18),
				MouseFilter = Control.MouseFilterEnum.Ignore,
			});
		}
		return row;
	}

	/// <summary>Суцільна смужка заповнення (склад, міцність, будівництво), 0–1.</summary>
	public static Control Bar(float fraction, Color color, float width = 170, float height = 14)
	{
		var back = new ColorRect { Color = new Color(1, 1, 1, 0.15f), CustomMinimumSize = new Vector2(width, height), MouseFilter = Control.MouseFilterEnum.Ignore };
		back.AddChild(new ColorRect
		{
			Color = color,
			Size = new Vector2(width * Mathf.Clamp(fraction, 0f, 1f), height),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		});
		return back;
	}

	/// <summary>Рядок карток, що не перехоплює натиски.</summary>
	public static HBoxContainer Row(int separation = 4)
	{
		var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		row.AddThemeConstantOverride("separation", separation);
		return row;
	}
}
