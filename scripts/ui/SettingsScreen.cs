using System;
using Godot;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Налаштування (scenes/settings_screen.tscn), як у звичних іграх: ліворуч звук і гра, праворуч графіка —
/// лише набір «Дуже низька · Низька · Середня · Висока» повзунком з поясненням (окремих перемикачів тіней, трави тощо немає —
/// їх виводить сам набір).
/// Розкладка — у сцені, тексти — тут (переклади).
/// Усе діє й зберігається одразу (<see cref="Settings"/>), кнопки «Застосувати» немає.
/// Відкривається з головного меню й з паузи.
/// </summary>
public partial class SettingsScreen : PanelContainer
{
	public const string ScenePath = "res://scenes/settings_screen.tscn";

	private Action _back = () => { };
	private bool _refreshing;

	private CheckButton _music = null!;
	private HSlider _musicVolume = null!;
	private HSlider _soundVolume = null!;
	private CheckButton _advisor = null!;
	private HSlider _quality = null!;
	private Label _veryLow = null!;
	private Label _low = null!;
	private Label _medium = null!;
	private Label _high = null!;
	private Label _presetInfo = null!;

	/// <summary>Нове вікно налаштувань; back — «Назад» (і «Назад» Android, якщо його передає власник).</summary>
	public static SettingsScreen Create(Action back)
	{
		var screen = GD.Load<PackedScene>(ScenePath).Instantiate<SettingsScreen>();
		screen._back = back;
		return screen;
	}

	public override void _Ready()
	{
		GetNode<Label>("%Title").Text = Text.Tr("Налаштування");
		GetNode<Label>("%SoundHeading").Text = Text.Tr("Звук");
		GetNode<Label>("%GameHeading").Text = Text.Tr("Гра");
		GetNode<Label>("%GraphicsHeading").Text = Text.Tr("Графіка");
		GetNode<Label>("%MusicVolumeLabel").Text = Text.Tr("Гучність музики");
		GetNode<Label>("%SoundVolumeLabel").Text = Text.Tr("Гучність звуків");

		_music = Check("%Music", Text.Tr("Музика"), on => Settings.MusicEnabled = on);
		_advisor = Check("%Advisor", Text.Tr("Порадниця Ганна: підказки й навчання"), on => Settings.AdvisorEnabled = on);
		_musicVolume = GetNode<HSlider>("%MusicVolume");
		_musicVolume.ValueChanged += value => Change(() => Settings.MusicVolume = (float)value);
		_soundVolume = GetNode<HSlider>("%SoundVolume");
		_soundVolume.ValueChanged += value => Change(() => Settings.SoundVolume = (float)value);

		_quality = GetNode<HSlider>("%Quality");
		_quality.ValueChanged += value => Change(() => Settings.Quality = (GraphicsQuality)(int)value);
		_veryLow = GetNode<Label>("%VeryLow");
		_veryLow.Text = Text.Tr("Дуже низька");
		_low = GetNode<Label>("%Low");
		_low.Text = Text.Tr("Низька");
		_medium = GetNode<Label>("%Medium");
		_medium.Text = Text.Tr("Середня");
		_high = GetNode<Label>("%High");
		_high.Text = Text.Tr("Висока");
		_presetInfo = GetNode<Label>("%PresetInfo");

		var back = GetNode<Button>("%Back");
		back.Text = Text.Tr("Назад");
		back.Pressed += () => _back();
		Refresh();
	}

	private CheckButton Check(string path, string text, Action<bool> set)
	{
		var check = GetNode<CheckButton>(path);
		check.Text = text;
		check.Toggled += on => Change(() => set(on));
		return check;
	}

	/// <summary>Зміна від гравця — у налаштування, потім показати, що вийшло.</summary>
	private void Change(Action change)
	{
		if (_refreshing)
			return;
		change();
		Refresh();
	}

	private void Refresh()
	{
		_refreshing = true;
		_music.SetPressedNoSignal(Settings.MusicEnabled);
		_musicVolume.SetValueNoSignal(Settings.MusicVolume);
		_musicVolume.Editable = Settings.MusicEnabled;
		_soundVolume.SetValueNoSignal(Settings.SoundVolume);
		_advisor.SetPressedNoSignal(Settings.AdvisorEnabled);

		var quality = Settings.Quality;
		_quality.SetValueNoSignal((int)quality);
		foreach (var (label, preset) in new[] { (_veryLow, GraphicsQuality.VeryLow), (_low, GraphicsQuality.Low), (_medium, GraphicsQuality.Medium), (_high, GraphicsQuality.High) })
			// Вибраний набір — золотий, як вибрана продукція в панелі будівлі.
			label.Modulate = quality == preset ? Widgets.Gold : Colors.White;
		_presetInfo.Text = Describe(quality);
		_refreshing = false;
	}

	private static string Describe(GraphicsQuality quality)
	{
		string text = quality switch
		{
			GraphicsQuality.VeryLow => Text.Tr("Як низька, а ще: 3D менш чітке, лісу вдвічі менше, далекі ліс, каміння й люди не малюються. Для дуже слабких телефонів: гра на них іде швидше. Ліс рідшає з наступної гри."),
			GraphicsQuality.Low => Text.Tr("Без тіней, трави й квітів, люди рухаються менш плавно, 3D трохи менш чітке. Для слабких телефонів."),
			GraphicsQuality.Medium => Text.Tr("Плавні анімації й гладкі краї, але без тіней, трави й квітів."),
			_ => Text.Tr("Усе: тіні, трава й квіти, плавні анімації, повна чіткість, гладкі краї."),
		};
		string usual = quality == Settings.DefaultQuality ? " " + Text.Tr("Типова для цього пристрою.") : "";
		return text + usual + " " + Text.Tr("Діє одразу.");
	}
}
