using System;
using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Спільна основа для жителів, що ходять картою: рух по шляху, очікування й колбеки.
/// Коли нічого не робить, викликає Think(), де нащадок вирішує, що робити далі.
/// </summary>
public abstract partial class Walker : Node3D, IHasSimId, ITickedNode
{
	/// <summary>Порядковий номер (однаковий у кожному запуску — <see cref="SimIds"/>).</summary>
	public long SimId { get; } = SimIds.Next();

	// Людина ~0,7 м заввишки, тож 1,8 м/с — спокійна хода, як у референсі; швидше на 1× уже схоже на біг.
	private const float Speed = 1.8f;

	protected Colony Colony { get; private set; } = null!;

	private readonly Queue<Vector3> _path = new();
	// Як вийти від будівлі, біля якої стоїть (робоче місце, двері): тим самим шляхом, що й підходив, а не крізь стіни.
	private readonly List<Vector3> _exit = new();
	private Action? _onArrive;
	// Двері будівлі, в якій житель зараз (невидимий): туди ж і вийде.
	private Vector3 _insideDoor;

	/// <summary>Будівля, всередині якої житель (його не видно); null — надворі.</summary>
	protected Building? InsideOf { get; private set; }

	// Скільки секунд носій товарів у складі (кладе чи бере), перш ніж вийти.
	private const float StoreSeconds = 0.8f;
	private float _timer;
	private Action? _onTimer;

	public void Setup(Colony colony) => Colony = colony;

	public bool Removed { get; set; }

	/// <summary>Такт жителя чи господині: кличе світ одним циклом (<see cref="World"/>), а не рушій для кожного окремо.</summary>
	public virtual void Tick(double delta)
	{
		// Мережева гра чекає наказів ходу — цей такт симуляція стоїть.
		if (Sim.Stalled || Removed)
			return;
		float dt = Sim.Delta(delta);
		if (_path.Count > 0)
		{
			MoveAlongPath(dt);
			return;
		}

		if (_onTimer is not null)
		{
			_timer -= dt;
			if (_timer <= 0)
				Invoke(ref _onTimer);
			return;
		}

		Think();
	}

	protected abstract void Think();

	protected void GoTo(Vector3 destination, Action? onArrive)
	{
		var from = LeaveSpot();
		foreach (var point in Colony.Map.FindPath(from, destination, Colony.Team))
			_path.Enqueue(point);
		_onArrive = onArrive;
	}

	/// <summary>
	/// До місця біля будівлі (робоче, двері) — ззовні, з того боку, де воно є: шлях до сусідньої клітинки,
	/// за потреби — за ріг, далі по прямій. На місці стає обличчям, як задано в місці.
	/// </summary>
	protected void GoToSpot(Building building, BuildingSpot spot, Action? onArrive)
	{
		var approach = building.Approach(spot);
		var from = LeaveSpot();
		// Уже біля будівлі (стоїть на сусідньому місці) — шукати шлях до клітинки збоку не треба.
		bool near = Flat(from - building.GlobalPosition).Length() < Flat(approach[0] - building.GlobalPosition).Length() * 0.9f;
		if (!near)
		{
			foreach (var point in Colony.Map.FindPath(from, approach[0], Colony.Team))
				_path.Enqueue(point);
		}
		for (int i = near ? approach.Count - 1 : 1; i < approach.Count && approach.Count > 1; i++)
			_path.Enqueue(approach[i]);
		_path.Enqueue(spot.Position);
		_onArrive = () =>
		{
			Face(spot.Yaw);
			_exit.Clear();
			for (int i = approach.Count - 1; i >= 0; i--)
				_exit.Add(approach[i]);
			onArrive?.Invoke();
		};
	}

	/// <summary>До складу (Ратуші, комори): у двері й усередину, там трохи побути; склад без будівлі — до його точки.</summary>
	protected void GoToStore(Store store, Action? onArrive)
	{
		if (Colony.StorageBuilding(store) is not { } building)
			GoTo(store.Position, onArrive);
		else if (building.IsEnterable)
			GoInto(building, () => Wait(StoreSeconds, onArrive));
		else
			GoToSpot(building, building.Door(this), onArrive);
	}

	/// <summary>
	/// Зайти в будівлю: ззовні до дверей, крізь них на пів кроку всередину й зникнути (onInside — уже всередині).
	/// Вийде тими самими дверима, щойно піде далі. В будівлю, куди не заходять, — лише до дверей.
	/// </summary>
	protected void GoInto(Building building, Action? onInside)
	{
		if (InsideOf == building)
		{
			onInside?.Invoke();
			return;
		}
		var door = building.Door(this);
		GoToSpot(building, door, () =>
		{
			if (!building.IsEnterable)
			{
				onInside?.Invoke();
				return;
			}
			_path.Enqueue(building.Inside(door));
			_onArrive = () =>
			{
				InsideOf = building;
				_insideDoor = door.Position;
				Visible = false;
				_exit.Insert(0, door.Position);
				onInside?.Invoke();
			};
		});
	}

	// Лісоруб стає за стільки метрів від стовбура.
	private const float TreeReach = 0.4f;

	/// <summary>До дерева в лісовій клітинці: найближчого стовбура, обличчям до нього (а не в центр клітинки, у крону).</summary>
	protected void GoToTree(Vector2I tile, Action? onArrive)
	{
		var map = Colony.Map;
		// Стовбур, найближчий до лісоруба, і бік, з якого він іде.
		var trunk = map.NearestTree(tile, GlobalPosition);
		var side = Flat(GlobalPosition - trunk);
		side = side.LengthSquared() > 0.0001f ? side.Normalized() : Vector3.Back;
		var stand = trunk + side * TreeReach;
		GoTo(stand, () =>
		{
			Face(DetMath.Atan2(-side.X, -side.Z));
			onArrive?.Invoke();
		});
	}

	/// <summary>Стати обличчям у бік yaw (поворот навколо Y, перед — +Z).</summary>
	protected void Face(float yaw) => Rotation = new Vector3(0, yaw, 0);

	/// <summary>Якщо стоїть біля будівлі — спершу вийти тим самим шляхом; повертає, звідки шукати далі.</summary>
	private Vector3 LeaveSpot()
	{
		if (InsideOf is not null)
		{
			InsideOf = null;
			Visible = true;
		}
		if (_exit.Count == 0)
			return GlobalPosition;
		foreach (var point in _exit)
			_path.Enqueue(point);
		var last = _exit[^1];
		_exit.Clear();
		return last;
	}

	private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);

	protected void Wait(float seconds, Action? onDone)
	{
		_timer = seconds;
		_onTimer = onDone ?? (() => { });
	}

	protected void ClearTask()
	{
		if (InsideOf is not null)
		{
			GlobalPosition = _insideDoor;
			Visible = true;
			InsideOf = null;
		}
		_path.Clear();
		_exit.Clear();
		_onArrive = null;
		_onTimer = null;
		_timer = 0;
	}

	/// <summary>Чи стоїть саме на цьому місці (робочому, біля дверей), а не просто поруч.</summary>
	protected bool IsAt(Vector3 point) => Flat(point - GlobalPosition).Length() < AtDistance;

	private const float AtDistance = 0.2f;

	/// <summary>
	/// Вантаж у руках чи значок над головою (scenes/people/carry.tscn, розміщено для людини 0,7 м);
	/// люди, зібрані кодом, вищі — сцену збільшено до їхнього зросту.
	/// </summary>
	protected Visual.CarryProp AddCarry(bool fromFile)
	{
		var carry = Visual.CarryProp.Create();
		if (!fromFile)
			carry.Scale = Vector3.One * CodeBuiltHeight / Visual.ModelLibrary.Def.CharacterHeight;
		AddChild(carry);
		return carry;
	}

	// Зріст людей, зібраних кодом (без моделі з файлу), м.
	private const float CodeBuiltHeight = 1.3f;

	private void MoveAlongPath(float dt)
	{
		var target = _path.Peek();
		var toTarget = target - GlobalPosition;
		toTarget.Y = 0;
		float step = Speed * dt;
		float left = toTarget.Length();
		if (left <= step)
		{
			// Висота — з точки шляху: поміст рибальні трохи над землею.
			GlobalPosition = target;
			_path.Dequeue();
			if (_path.Count == 0)
				Invoke(ref _onArrive);
			return;
		}

		var direction = toTarget.Normalized();
		// По землі, а не по прямій між точками, бо пряма йде крізь горб: висота — з рельєфу під ногами, а підйом
		// точки над землею (поміст рибальні) плавно набирається до точки шляху.
		var map = Colony.Map;
		float lift = Mathf.Lerp(GlobalPosition.Y - map.HeightAt(GlobalPosition), target.Y - map.HeightAt(target), step / left);
		var next = GlobalPosition + direction * step;
		GlobalPosition = next with { Y = map.HeightAt(next) + Mathf.Max(lift, 0f) };
		// Де ходять — там стежка.
		map.Trample(next, step);
		Rotation = new Vector3(0, DetMath.Atan2(direction.X, direction.Z), 0);
	}

	private static void Invoke(ref Action? action)
	{
		var callback = action;
		action = null;
		callback?.Invoke();
	}
}
