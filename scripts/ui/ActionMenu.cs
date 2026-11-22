using System;
using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>Одна дія хреста: значок, підпис і чи доступна зараз (якщо ні — чому).</summary>
public sealed record MenuAction(string Icon, string Caption, Action Run, string? Unavailable = null);

/// <summary>
/// Меню дій, як у референсі: хрест із чотирьох кнопок просто під пальцем (угору, праворуч, униз, ліворуч)
/// і хрестик закриття посередині.
/// </summary>
public partial class ActionMenu : Control
{
	public const float Reach = 82f;
	private const float Size2 = Reach * 2 + 90;

	private readonly IReadOnlyList<MenuAction> _actions;
	private readonly Action _close;
	private readonly Action<string> _explain;

	/// <summary>Чип під хрестом, як у референсі: що в цій клітинці («13 дерева», «риба»).</summary>
	public (string Icon, string Text)? Info { get; init; }

	/// <summary>Хрест дій навколо точки.</summary>
	/// <param name="actions">Рівно чотири: угору, праворуч, униз, ліворуч.</param>
	/// <param name="close">Хрестик посередині.</param>
	/// <param name="explain">Показати, чому дія недоступна (у смужці-підказці).</param>
	public ActionMenu(IReadOnlyList<MenuAction> actions, Action close, Action<string> explain)
	{
		_actions = actions;
		_close = close;
		_explain = explain;
		CustomMinimumSize = new Vector2(Size2, Size2);
		Size = CustomMinimumSize;
		MouseFilter = MouseFilterEnum.Ignore;
	}

	public ActionMenu() : this(Array.Empty<MenuAction>(), () => { }, _ => { })
	{
	}

	public override void _Ready()
	{
		var center = Size / 2;
		var directions = new[] { new Vector2(0, -1), new Vector2(1, 0), new Vector2(0, 1), new Vector2(-1, 0) };
		for (int i = 0; i < _actions.Count && i < directions.Length; i++)
		{
			var action = _actions[i];
			var button = Widgets.IconButton(action.Icon, action.Caption, () =>
			{
				if (action.Unavailable is { } why)
					_explain(why);
				else
					action.Run();
			});
			if (action.Unavailable is not null)
				button.Modulate = new Color(1, 1, 1, 0.45f);
			AddChild(button);
			button.Size = button.GetCombinedMinimumSize();
			button.Position = center + directions[i] * Reach - button.Size / 2;
		}

		var close = Widgets.IconButton("close", "", _close, 44);
		AddChild(close);
		close.Size = close.GetCombinedMinimumSize();
		close.Position = center - close.Size / 2;

		if (Info is { } info)
		{
			// У вільному куті хреста (між «Торгівлею» і «Книгою»), не налазячи на кнопки.
			var chip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
			var row = Widgets.Row(4);
			chip.AddChild(row);
			row.AddChild(Icons.Make(info.Icon, 22, Widgets.Gold));
			var label = new Label { Text = info.Text };
			label.AddThemeFontSizeOverride("font_size", 14);
			row.AddChild(label);
			AddChild(chip);
			chip.Size = chip.GetCombinedMinimumSize();
			chip.Position = center + new Vector2(Reach * 0.62f, Reach * 0.62f) + new Vector2(-chip.Size.X * 0.2f, 0);
		}
	}

	public override void _Draw() =>
		DrawCircle(Size / 2, Reach + 12, new Color(0.1f, 0.06f, 0.03f, 0.35f));
}
