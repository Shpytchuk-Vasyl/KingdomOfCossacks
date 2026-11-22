using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Вигляд воїна — сцена scenes/units/&lt;тип&gt;.tscn (успадкована від unit_view.tscn): моделі, кільце вибору %Ring,
/// смужка здоров'я й перезарядки %Bar (висота — її Height) і по AnimationTree на кожну модель (вершник і кінь — окремо;
/// вершник %Rider сидить у кістці коня Horse/Saddle, тож гойдається в галопі; гине — зіскакує на землю до %RiderFall).
/// Код лише перемикає стан (still / moving / die, у кобзаря ще act) і запускає дію (action); які кліпи за ними стоять,
/// масштаб, сідло, висота смужки — усе в сцені, правиться в редакторі. Розмір усіх воїнів відносно будівель —
/// масштаб кореня unit_view.tscn (0,4: людина ~0,7 м); чайка має свій (0,9).
/// Речі в руках (мушкет, пальник, кобза) і гармата — окреме дерево PropsTree з тим самим графом: пози зброї по станах
/// і кадрах, віддача й дим гармати (бібліотека scenes/units/props/&lt;тип&gt;.tres, генерує tools/art/unit_props.gd).
/// AnimationTree просуває <see cref="Visual.AnimationLod"/>: поза кадром — ні, далеко від камери — рідше.
/// Характерник має ще дві разові дії у своєму дереві: melee (удар шаблею впритул, кліп slash; на цей час у руці %Sabre
/// замість %Pistol) і cast (жест мороку). У кого таких вузлів немає, удар упритул грає звичайну дію.
/// </summary>
public partial class UnitView : Node3D
{
	public const string Still = "still";
	public const string Moving = "moving";
	public const string Dying = "die";

	/// <summary>
	/// Тривала дія замість разової (кобзар співає й грає, поки переконує): стан у переході state, а не OneShot.
	/// Поки дію просять щоперезарядки, стан тримається, тож кліп не смикається на кожному повторі.
	/// </summary>
	public const string Acting = "act";

	private const string BaseScene = "res://scenes/units/unit_view.tscn";
	private const float MoveThreshold = 0.3f;
	private const float StopDelay = 0.15f;
	private const float CorpseSeconds = 4f;
	// Тривала дія (act) тримається ще стільки після останнього запиту — щоб не обірвалась між повторами.
	private const float ActHoldSeconds = 0.6f;

	private static readonly StringName StateRequest = "parameters/state/transition_request";
	private static readonly StringName ActionRequest = "parameters/action/request";
	private static readonly StringName ActionSpeed = "parameters/action_speed/scale";
	private static readonly StringName MeleeRequest = "parameters/melee/request";
	private static readonly StringName MeleeSpeed = "parameters/melee_speed/scale";
	private static readonly StringName CastRequest = "parameters/cast/request";
	/// <summary>Скільки секунд у руці шабля після удару впритул (кліп slash ~1 с).</summary>
	private const float SabreSeconds = 0.9f;

	/// <summary>Вершник гине: скільки секунд ще сидить у сідлі (ride_death відкидається назад), перш ніж зісковзнути.</summary>
	[Export] public float DismountDelay { get; set; } = 0.1f;

	/// <summary>За скільки секунд тіло вершника опускається з сідла на землю до %RiderFall (кінь тим часом падає).</summary>
	[Export] public float DismountSeconds { get; set; } = 0.6f;

	/// <summary>Висота очей над землею, м — звідти дивиться камера від першої особи. Вершники — вище, у сідлі.</summary>
	[Export] public float EyeHeight { get; set; } = 0.62f;

	/// <summary>Шар рендеру, який камера від першої особи не бачить: власне тіло (тінь лишається).</summary>
	public const uint FirstPersonHiddenLayer = 1u << 19;

	/// <summary>
	/// Гравець дивиться очима цього воїна: його моделі переходять на шар, якого не бачить камера (тінь кидають далі),
	/// кільце вибору ховається, смужка здоров'я й перезарядки — внизу екрана, а не над головою.
	/// </summary>
	public bool FirstPerson
	{
		get => _firstPerson;
		set
		{
			if (_firstPerson == value)
				return;
			_firstPerson = value;
			foreach (var mesh in FindChildren("*", nameof(VisualInstance3D), true, false).OfType<VisualInstance3D>())
			{
				if (!VisibleInEyes(mesh))
					mesh.Layers = value ? FirstPersonHiddenLayer : 1u;
			}
			_ring.Visible = !value && _selected;
			_bar.Pinned = value;
		}
	}

	private bool _firstPerson;
	private bool _selected;

	/// <summary>Група вузлів сцени воїна, які видно й від першої особи (гармата гармаша — нею ж і цілиться).</summary>
	public const string FirstPersonVisibleGroup = "first_person_visible";

	private bool VisibleInEyes(Node node)
	{
		for (var n = node; n is not null && n != this; n = n.GetParent())
		{
			if (n.IsInGroup(FirstPersonVisibleGroup))
				return true;
		}
		return false;
	}

	/// <summary>
	/// Модель з анімаціями: які стани є в її переході state, скільки триває кліп дії (0 — дії немає) і темп дії
	/// зі сцени (action_speed у дереві: менше 1 — удар повільніший і помітніший, як у кінних).
	/// </summary>
	private sealed record Animated(AnimationTree Tree, string[] States, float AttackLength, float ActionSpeed);

	private readonly List<Animated> _models = new();
	private Visual.AnimationLod? _lod;
	private MeshInstance3D _ring = null!;
	private UI.UnitBar _bar = null!;
	private Vector3 _last;
	private float _moving;
	private string _state = "";
	private string? _forced;
	private bool _dead;
	private float _acting;

	public static string ScenePath(string typeId) => $"res://scenes/units/{typeId}.tscn";

	/// <summary>
	/// Сцени воїнів за типом. Без кешу кожен новий воїн знову читав би сцену й модель з анімаціями з диска: екземпляр
	/// не тримає свою PackedScene, і кеш ресурсів Godot її відпускає.
	/// </summary>
	private static readonly Dictionary<string, PackedScene> Scenes = new();

	/// <summary>Сцени всіх воїнів (UnitIds.All і основа) — екран завантаження вантажить їх наперед у фонових потоках.</summary>
	public static IEnumerable<string> ScenePaths() =>
		UnitIds.All.Select(ScenePath).Append(BaseScene).Where(path => ResourceLoader.Exists(path));

	/// <summary>Вигляд типу воїна; сцени немає — лише кільце й здоров'я (з попередженням).</summary>
	public static UnitView Create(string typeId)
	{
		if (!Scenes.TryGetValue(typeId, out var scene))
		{
			string path = ScenePath(typeId);
			if (!ResourceLoader.Exists(path))
			{
				GD.PushWarning($"Немає сцени воїна: {path}");
				path = BaseScene;
			}
			Scenes[typeId] = scene = GD.Load<PackedScene>(path);
		}
		return scene.Instantiate<UnitView>();
	}

	/// <summary>Кільце вибору під ногами (воїн під керуванням гравця).</summary>
	public bool Selected
	{
		get => _selected;
		set
		{
			_selected = value;
			_ring.Visible = value && !_firstPerson;
		}
	}

	/// <summary>Вітрина: цей стан замість обраного за рухом (null — за рухом). Кожне присвоєння грає кліп спочатку.</summary>
	public string? ForcedState
	{
		get => _forced;
		set
		{
			_forced = value;
			_state = "";
		}
	}

	/// <summary>Стани всіх моделей (still, moving, die, у кобзаря act) — для вітрини.</summary>
	public IEnumerable<string> States => AnimationTrees().SelectMany(StatesOf).Distinct();

	/// <summary>Чи є дія (постріл, удар — action; пісня — стан act) хоч у однієї моделі.</summary>
	public bool HasAction => AnimationTrees().Any(t => Graph(t)?.HasNode("action") == true || StatesOf(t).Contains(Acting));

	public override void _Ready()
	{
		_ring = GetNode<MeshInstance3D>("%Ring");
		_bar = GetNode<UI.UnitBar>("%Bar");
		foreach (var tree in AnimationTrees())
			_models.Add(new Animated(tree, StatesOf(tree).ToArray(), AttackLength(tree), BaseActionSpeed(tree)));
		if (_models.Count > 0)
			_lod = Visual.AnimationLod.Attach(this, _models.Select(m => m.Tree));
		_last = GlobalPosition;
	}

	/// <summary>
	/// Стоїть чи йде — за власним рухом (воїна рухає Unit); коротка затримка, щоб не смикався між кроками.
	/// Потім анімації просуваються (і в тіла, що падає).
	/// </summary>
	public override void _Process(double delta)
	{
		if (!_dead)
		{
			float dt = (float)delta;
			var step = GlobalPosition - _last;
			step.Y = 0;
			_last = GlobalPosition;
			_moving = dt > 0 && step.Length() / dt > MoveThreshold ? StopDelay : _moving - dt;
			_acting -= dt;
			if (_sabre > 0 && (_sabre -= dt) <= 0)
				ShowSabre(false);
			Request(_forced ?? (_moving > 0 ? Moving : _acting > 0 ? Acting : Still));
		}
		_lod?.Update(delta);
	}

	/// <summary>
	/// Дія один раз. Кліп дії — короткий (зріз імпорту чи кліп ~1 с), що вміщується в перезарядку й грає в темпі
	/// зі сцени (action_speed); довший за seconds пришвидшується, щоб устигнути. Моделі зі станом act (кобзар) натомість тримають
	/// цей стан ще seconds (і трохи понад) — пісня йде без перерв, поки її просять.
	/// </summary>
	public void Attack(float seconds)
	{
		if (_dead)
			return;
		if (_models.Any(m => m.States.Contains(Acting)))
			_acting = seconds + ActHoldSeconds;
		foreach (var model in _models.Where(m => m.AttackLength > 0))
		{
			model.Tree.Set(ActionSpeed, Mathf.Max(model.ActionSpeed, model.AttackLength / Mathf.Max(seconds, 0.1f)));
			model.Tree.Set(ActionRequest, (int)AnimationNodeOneShot.OneShotRequest.Fire);
		}
	}

	/// <summary>
	/// Удар упритул (характерник рубає шаблею замість пострілу): кліп slash з вузла melee, а на час удару в руці шабля
	/// (%Sabre) замість пістоля (%Pistol). Немає вузла melee — звичайна дія (<see cref="Attack"/>).
	/// </summary>
	public void Melee(float seconds)
	{
		if (_dead)
			return;
		var withMelee = _models.Where(m => Graph(m.Tree)?.HasNode("melee") == true).ToList();
		if (withMelee.Count == 0)
		{
			Attack(seconds);
			return;
		}
		foreach (var model in withMelee)
		{
			model.Tree.Set(MeleeSpeed, Mathf.Max(1f, SabreSeconds / Mathf.Max(seconds, 0.1f)));
			model.Tree.Set(MeleeRequest, (int)AnimationNodeOneShot.OneShotRequest.Fire);
		}
		ShowSabre(true);
		_sabre = Mathf.Min(SabreSeconds, seconds);
	}

	/// <summary>Жест мороку (кліп cast), якщо він є в сцені воїна.</summary>
	public void Cast()
	{
		if (_dead)
			return;
		foreach (var model in _models.Where(m => Graph(m.Tree)?.HasNode("cast") == true))
			model.Tree.Set(CastRequest, (int)AnimationNodeOneShot.OneShotRequest.Fire);
	}

	private float _sabre;

	private void ShowSabre(bool sabre)
	{
		if (GetNodeOrNull<Node3D>("%Sabre") is { } blade)
			blade.Visible = sabre;
		if (GetNodeOrNull<Node3D>("%Pistol") is { } pistol)
			pistol.Visible = !sabre;
	}

	/// <summary>Наскільки прозорий воїн під мороком (характерник): 0 — як завжди, 1 — не видно.</summary>
	private const float GhostTransparency = 0.7f;

	/// <summary>
	/// Морок: моделі напівпрозорі — свій бачить, де його характерник, а вороги його не помічають (це вже в бою).
	/// Кільце вибору й смужка лишаються як є.
	/// </summary>
	public bool Ghost
	{
		get => _ghost;
		set
		{
			if (_ghost == value)
				return;
			_ghost = value;
			foreach (var mesh in FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
			{
				if (mesh != _ring)
					mesh.Transparency = value ? GhostTransparency : 0f;
			}
		}
	}

	private bool _ghost;

	/// <summary>
	/// Здоров'я кольору сторони; reload — наповнення перезарядки 0–1 (null — смужки немає); shown — чи показувати взагалі;
	/// inspired — біля смужки значок кобзаря (воїн у колі пісні свого кобзаря).
	/// </summary>
	public void ShowStatus(float hp, float maxHp, Color fill, float? reload, bool shown, bool inspired = false)
	{
		_bar.Shown = shown;
		_bar.Inspired = inspired;
		_bar.Health = Mathf.CeilToInt(Mathf.Max(hp, 0));
		_bar.MaxHealth = Mathf.CeilToInt(maxHp);
		_bar.Fill = fill;
		_bar.Reload = reload;
	}

	/// <summary>Тіло лишається на полі (воїна вже прибирають): падіння, а за кілька секунд зникає.</summary>
	public void Die()
	{
		if (_dead)
			return;
		if (GetParent()?.GetParent() is { } field)
			Reparent(field);
		Fall();
		GetTree().CreateTimer(CorpseSeconds).Timeout += QueueFree;
	}

	/// <summary>
	/// Саме падіння, як у грі (без перенесення в поле й зникнення): кліпи смерті, вершник зіскакує з коня.
	/// Вітрина зве його на свіжому вигляді щоразу, коли повторює смерть.
	/// </summary>
	public void Fall()
	{
		if (_dead)
			return;
		_dead = true;
		_acting = 0;
		_ring.Visible = false;
		_bar.QueueFree();
		foreach (var model in _models.Where(m => m.AttackLength > 0))
			model.Tree.Set(ActionRequest, (int)AnimationNodeOneShot.OneShotRequest.Abort);
		Dismount();
		_forced = null;
		Request(Dying);
		RenewLod();
	}

	/// <summary>
	/// Сповіщувач видимості, що перейшов разом з тілом у поле (Reparent), лишається «поза кадром» назавжди:
	/// рушій не повідомляє його вдруге, і тіло застигло б у стійці. Новий рахує видимість заново
	/// (і рамку — з вершником, що зіскочив).
	/// </summary>
	private void RenewLod()
	{
		if (_lod is null)
			return;
		RemoveChild(_lod);
		_lod.QueueFree();
		_lod = Visual.AnimationLod.Attach(this, _models.Select(m => m.Tree));
	}

	/// <summary>
	/// Вершник покидає коня, що падає: інакше падіння коня (death) і вершника (ride_death) складаються,
	/// і тіло зависає в повітрі чи провалюється в коня. Вершник переходить з кістки сідла до кореня вигляду
	/// (на тому ж місці), а потім за <see cref="DismountSeconds"/> опускається на землю до маркера %RiderFall
	/// (місце й поворот — у сцені, збоку від коня, що лягає). Його AnimationTree лишається той самий —
	/// <see cref="Visual.AnimationLod"/> просуває його й далі.
	/// </summary>
	private void Dismount()
	{
		if (GetNodeOrNull<Node3D>("%Rider") is not { } rider || GetNodeOrNull<Node3D>("%RiderFall") is not { } fall)
			return;
		rider.Reparent(this);
		var target = new Transform3D(fall.Basis.Orthonormalized().Scaled(rider.Basis.Scale), fall.Position);
		CreateTween().TweenProperty(rider, "transform", target, DismountSeconds)
			.SetDelay(DismountDelay)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.In);
	}

	/// <summary>Модель без такого стану (act у моделі без пісні) лишається в першому своєму (still).</summary>
	private void Request(string state)
	{
		if (state == _state)
			return;
		_state = state;
		foreach (var model in _models.Where(m => m.States.Length > 0))
			model.Tree.Set(StateRequest, model.States.Contains(state) ? state : model.States[0]);
	}

	private IEnumerable<AnimationTree> AnimationTrees() =>
		FindChildren("*", nameof(AnimationTree), recursive: true, owned: false).OfType<AnimationTree>();

	private static AnimationNodeBlendTree? Graph(AnimationTree tree) => tree.TreeRoot as AnimationNodeBlendTree;

	private static IEnumerable<string> StatesOf(AnimationTree tree) =>
		Graph(tree) is { } graph && graph.HasNode("state") && graph.GetNode("state") is AnimationNodeTransition state
			? Enumerable.Range(0, state.InputCount).Select(i => state.GetInputName(i))
			: Enumerable.Empty<string>();

	/// <summary>Тривалість кліпу вузла attack (який саме — вирішує сцена).</summary>
	private static float AttackLength(AnimationTree tree) =>
		Graph(tree) is { } graph && graph.HasNode("attack") && graph.GetNode("attack") is AnimationNodeAnimation attack
			&& tree.GetNodeOrNull<AnimationPlayer>(tree.AnimPlayer) is { } player && player.HasAnimation(attack.Animation)
			? (float)player.GetAnimation(attack.Animation).Length
			: 0f;

	/// <summary>Темп дії, як його поставлено в сцені (parameters/action_speed/scale); немає вузла — 1.</summary>
	private static float BaseActionSpeed(AnimationTree tree) =>
		Graph(tree)?.HasNode("action_speed") == true && tree.Get(ActionSpeed).VariantType == Variant.Type.Float
			? Mathf.Max(0.1f, (float)tree.Get(ActionSpeed))
			: 1f;
}
