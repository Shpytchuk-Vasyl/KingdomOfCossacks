using System;
using System.Linq;
using Godot;
using KingdomOfCossacks.Campaign;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Сторінка «Вільна гра» перед стартом (scenes/free_play_setup.tscn), у стилі налаштувань: ліворуч карта
/// й ворог (Мала · Середня · Велика, Легка · Звичайна · Важка), праворуч правила — необмежене будівництво,
/// великі бої (лише разом з необмеженим будівництвом), а також протистояння: скільки штучних суперників
/// (0 — звичайна гра) і чи є на карті Корона (без суперників вона є завжди). Шкода своїм у вільній грі завжди ввімкнена.
/// Вибір пам'ятається (<see cref="FreePlayOptions"/>).
/// Розкладка — у сцені, тексти — тут (переклади).
/// </summary>
public partial class FreePlaySetup : PanelContainer
{
	public const string ScenePath = "res://scenes/free_play_setup.tscn";

	private Action _back = () => { };
	private Action<GameRules> _start = _ => { };
	private GameRules _rules = GameRules.FreePlayDefault;

	private Button _small = null!;
	private Button _medium = null!;
	private Button _large = null!;
	private Button _easy = null!;
	private Button _normal = null!;
	private Button _hard = null!;
	private Label _worldInfo = null!;
	private CheckButton _unlimited = null!;
	private CheckButton _bigBattles = null!;
	private CheckButton _royals = null!;
	private Button[] _rivals = Array.Empty<Button>();
	private Label _rulesInfo = null!;

	/// <summary>Нова сторінка; back — «Назад», start — «Почати» з вибраними правилами (уже збереженими).</summary>
	public static FreePlaySetup Create(Action back, Action<GameRules> start)
	{
		var screen = GD.Load<PackedScene>(ScenePath).Instantiate<FreePlaySetup>();
		screen._back = back;
		screen._start = start;
		return screen;
	}

	public override void _Ready()
	{
		_rules = FreePlayOptions.Rules;
		GetNode<Label>("%Title").Text = Text.Tr("Вільна гра");
		GetNode<Label>("%SizeHeading").Text = Text.Tr("Розмір карти");
		GetNode<Label>("%DifficultyHeading").Text = Text.Tr("Складність ворога");
		GetNode<Label>("%RulesHeading").Text = Text.Tr("Правила");
		_worldInfo = GetNode<Label>("%WorldInfo");
		_rulesInfo = GetNode<Label>("%RulesInfo");

		_small = Choice("%Small", Text.Tr("Мала"), () => _rules with { MapSize = MapSize.Small });
		_medium = Choice("%Medium", Text.Tr("Середня"), () => _rules with { MapSize = MapSize.Medium });
		_large = Choice("%Large", Text.Tr("Велика"), () => _rules with { MapSize = MapSize.Large });
		_easy = Choice("%Easy", Text.Tr("Легка"), () => _rules with { Difficulty = Difficulty.Easy });
		_normal = Choice("%Normal", Text.Tr("Звичайна"), () => _rules with { Difficulty = Difficulty.Normal });
		_hard = Choice("%Hard", Text.Tr("Важка"), () => _rules with { Difficulty = Difficulty.Hard });

		GetNode<Label>("%RivalsHeading").Text = Text.Tr("Суперники");
		_rivals = new[]
		{
			Choice("%Rivals0", Text.Tr("Немає"), () => _rules with { AiRivals = 0 }),
			Choice("%Rivals1", "1", () => _rules with { AiRivals = 1 }),
			Choice("%Rivals2", "2", () => _rules with { AiRivals = 2 }),
			Choice("%Rivals3", "3", () => _rules with { AiRivals = 3 }),
		};
		_royals = Check("%Royals", Text.Tr("Корона на карті"), on => _rules with { Royals = on });
		_unlimited = Check("%Unlimited", Text.Tr("Необмежене будівництво"), on => _rules with { UnlimitedBuilding = on });
		_bigBattles = Check("%BigBattles", Text.Tr("Великі бої"), on => _rules with { BigBattles = on });

		var back = GetNode<Button>("%Back");
		back.Text = Text.Tr("Назад");
		back.Pressed += () => _back();
		var start = GetNode<Button>("%Start");
		start.Text = Text.Tr("Почати");
		start.Pressed += () => _start(_rules);
		Refresh();
	}

	private Button Choice(string path, string text, Func<GameRules> change)
	{
		var button = GetNode<Button>(path);
		button.Text = text;
		button.Pressed += () => Change(change());
		return button;
	}

	private CheckButton Check(string path, string text, Func<bool, GameRules> change)
	{
		var check = GetNode<CheckButton>(path);
		check.Text = text;
		check.Toggled += on => Change(change(on));
		return check;
	}

	/// <summary>Вибір гравця — одразу у файл (як налаштування), потім показати, що вийшло.</summary>
	private void Change(GameRules rules)
	{
		_rules = rules;
		FreePlayOptions.Rules = rules;
		Refresh();
	}

	private void Refresh()
	{
		Select(_small, _rules.MapSize == MapSize.Small);
		Select(_medium, _rules.MapSize == MapSize.Medium);
		Select(_large, _rules.MapSize == MapSize.Large);
		Select(_easy, _rules.Difficulty == Difficulty.Easy);
		Select(_normal, _rules.Difficulty == Difficulty.Normal);
		Select(_hard, _rules.Difficulty == Difficulty.Hard);

		for (int i = 0; i < _rivals.Length; i++)
			Select(_rivals[i], _rules.AiRivals == i);
		// Без суперників Корона є завжди — інакше нема з ким воювати.
		_royals.Disabled = !_rules.IsVersus;
		_royals.SetPressedNoSignal(_rules.Royals || !_rules.IsVersus);
		_unlimited.SetPressedNoSignal(_rules.UnlimitedBuilding);
		// Великі бої — лише коли будувати можна без лімітів: інакше гравцеві нічим відповісти на велику Корону.
		_bigBattles.Disabled = !_rules.UnlimitedBuilding;
		_bigBattles.SetPressedNoSignal(_rules.HasBigBattles);

		int tiles = FreePlayDef.Loaded.MapTiles(_rules.MapSize);
		string size = Text.Tr("Карта {0} × {0} клітинок.", tiles);
		string enemy = _rules.Difficulty switch
		{
			Difficulty.Easy => Text.Tr("Корона нападає рідше й меншими загонами."),
			Difficulty.Hard => Text.Tr("Корона нападає раніше, частіше й більшими загонами."),
			_ => Text.Tr("Корона — як у кампанії."),
		};
		string rivals = _rules.IsVersus
			? Text.TrN("Протистояння: {0} штучний суперник — своє козацьке місто на тій самій карті. Візьміть його Ратушу.",
				"Протистояння: {0} штучні суперники — кожен своє козацьке місто на тій самій карті. Візьміть їхні Ратуші.", _rules.AiRivals)
			: "";
		_worldInfo.Text = string.Join(" ", new[] { size, enemy, rivals }.Where(t => t != ""));

		string building = _rules.UnlimitedBuilding
			? Text.Tr("Будівель кожного виду — скільки завгодно (Ратуша одна).")
			: Text.Tr("Скільки будівель можна мати, залежить від рівня Ратуші.");
		_rulesInfo.Text = building + " " + Text.Tr("Вибух і куля не розбирають, хто свій.");
	}

	/// <summary>Вибрана кнопка — натиснута й золота, як набір графіки в налаштуваннях.</summary>
	private static void Select(Button button, bool selected)
	{
		button.SetPressedNoSignal(selected);
		button.Modulate = selected ? Widgets.Gold : Colors.White;
	}
}
