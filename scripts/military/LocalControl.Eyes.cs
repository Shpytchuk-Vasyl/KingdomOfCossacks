using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Military;

/// <summary>
/// Керування від першої особи: узятий під керування воїн — його очима (налаштування «Очі», перемикається в бою
/// кнопкою чи клавішею V і запам'ятовується). Чайці цього режиму немає — вона лишається з виглядом згори.
/// Зброя в кадрі — сцена scenes/units/first_person/&lt;тип&gt;.tscn (правиться в редакторі; немає — без зброї в кадрі).
/// На ПК курсор захоплено: миша повертає погляд, ЛКМ — постріл, Esc чи ПКМ — вийти з керування.
/// </summary>
public partial class LocalControl
{
	private const string ViewModelFolder = "res://scenes/units/first_person/";

	/// <summary>Чи можна дивитися очима керованого воїна (усі, крім чайки).</summary>
	public bool CanUseEyes => Controlled is { IsNaval: false };

	/// <summary>Камера зараз в очах керованого воїна.</summary>
	public bool InEyes => Camera.IsFirstPerson;

	/// <summary>Камера за щойно взятим воїном: очима (якщо так обрано) або згори.</summary>
	private void FollowControlled(Unit unit)
	{
		if (Settings.FirstPersonView && !unit.IsNaval)
			EnterEyes(unit);
		else
			// Чайка довша за людину вдесятеро — камера за нею вища, щоб човен уміщався в кадр.
			Camera.Follow(unit, unit.IsNaval ? NavalFollowScale : 1f);
	}

	private void EnterEyes(Unit unit)
	{
		unit.SetFirstPerson(true);
		Camera.FollowEyes(unit, unit.EyeHeight, unit.Facing, ViewModel(unit.Stats.TypeId));
		if (!PlayerControls.TouchMode)
			Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	/// <summary>Сцени зброї в кадрі за типом воїна (null — сцени немає).</summary>
	private readonly Dictionary<string, PackedScene?> _viewModels = new();

	/// <summary>
	/// Сцени зброї в кадрі вантажаться у фоні ще на старті поля бою: інакше перший вхід в очі читав би сцену з диска
	/// посеред такту (у мережевій грі — посеред виконання наказу), і гра на мить ставала. Де фонове завантаження
	/// зависає (<see cref="LoadingScreen.CanLoadInThreads"/>), сцена читається з диска при першому вході в очі.
	/// </summary>
	private void PreloadViewModels()
	{
		if (!LoadingScreen.CanLoadInThreads)
			return;
		foreach (string typeId in _colony.Balance.Military.Units.Keys)
		{
			string path = $"{ViewModelFolder}{typeId}.tscn";
			if (ResourceLoader.Exists(path))
				ResourceLoader.LoadThreadedRequest(path);
		}
	}

	private PackedScene? ViewModel(string typeId)
	{
		if (_viewModels.TryGetValue(typeId, out var cached))
			return cached;
		string path = $"{ViewModelFolder}{typeId}.tscn";
		var scene = !ResourceLoader.Exists(path) ? null
			: ResourceLoader.LoadThreadedGetStatus(path) != ResourceLoader.ThreadLoadStatus.InvalidResource
				? ResourceLoader.LoadThreadedGet(path) as PackedScene
				: GD.Load<PackedScene>(path);
		_viewModels[typeId] = scene;
		return scene;
	}

	/// <summary>З очей воїна — назад (тіло знову видно, курсор вільний). Камера далі йде за ним, якщо він ще під керуванням.</summary>
	private void LeaveEyes(Unit? unit)
	{
		if (unit is not null && IsInstanceValid(unit))
			unit.SetFirstPerson(false);
		Camera.LeaveEyes();
		if (Input.MouseMode == Input.MouseModeEnum.Captured)
			Input.MouseMode = Input.MouseModeEnum.Visible;
	}

	/// <summary>Для знімків і автоперевірок (--screenshot-control): узяти воїна під керування, очима чи згори.</summary>
	public void TakeControlForTest(Unit unit, bool eyes)
	{
		Settings.FirstPersonView = eyes;
		TakeControl(unit);
	}

	/// <summary>Кнопка «Очі» чи клавіша V: перша особа ↔ згори. Вибір запам'ятовується для наступних разів.</summary>
	public void ToggleEyes()
	{
		if (Controlled is not { IsNaval: false } unit)
			return;
		bool eyes = !Camera.IsFirstPerson;
		Settings.FirstPersonView = eyes;
		if (eyes)
			EnterEyes(unit);
		else
		{
			LeaveEyes(unit);
			Camera.Follow(unit);
		}
	}
}
