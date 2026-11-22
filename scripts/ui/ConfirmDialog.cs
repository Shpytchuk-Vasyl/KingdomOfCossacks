using System;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Підтвердження незворотної дії («Нова кампанія», «Заново»…) у стилі гри: картуш із гербом-попередженням
/// над затемненим екраном, заголовок, пояснення й дві великі кнопки — «Скасувати» і червона кнопка дії.
/// Вигляд — у scenes/confirm_dialog.tscn (а не сірий вбудований ConfirmationDialog — той випадає зі стилю гри).
/// Торкання поза картушем чи «Назад» — те саме, що «Скасувати».
/// </summary>
public partial class ConfirmDialog : Control
{
	public const string ScenePath = "res://scenes/confirm_dialog.tscn";

	private Action? _confirm;
	private Label _title = null!;
	private Label _message = null!;
	private Button _ok = null!;

	public static ConfirmDialog Create() => GD.Load<PackedScene>(ScenePath).Instantiate<ConfirmDialog>();

	public override void _Ready()
	{
		_title = GetNode<Label>("%Title");
		_message = GetNode<Label>("%Message");
		_ok = GetNode<Button>("%Ok");
		var cancel = GetNode<Button>("%Cancel");
		cancel.Text = Text.Tr("Скасувати");
		cancel.Pressed += Close;
		_ok.Pressed += () =>
		{
			var confirm = _confirm;
			Close();
			confirm?.Invoke();
		};
		GetNode<Control>("%Dim").GuiInput += input =>
		{
			if (input is InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true })
				Close();
		};
	}

	/// <summary>Показати питання; confirm — що робити після кнопки дії (okText).</summary>
	public void Ask(string title, string message, string okText, Action confirm)
	{
		_title.Text = title;
		_message.Text = message;
		_ok.Text = okText;
		_confirm = confirm;
		Show();
	}

	public void Close()
	{
		_confirm = null;
		Hide();
	}
}
