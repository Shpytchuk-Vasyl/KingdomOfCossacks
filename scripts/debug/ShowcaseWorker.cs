using System;
using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Житель у вітрині моделей (розділ «Робота»): по колу обходить усі робочі місця будівлі (spots у models.json) —
/// підходить ззовні, обходячи стіни, стає обличчям до роботи й грає її кліп; у будівлю, куди заходять (enter),
/// заходить крізь двері з вантажем, зникає й виходить порожній. Без економіки: лише як це виглядає.
/// </summary>
public partial class ShowcaseWorker : Node3D
{
	private const float Speed = 1.8f;
	private const float WorkSeconds = 3f;
	private const float InsideSeconds = 1.5f;

	private readonly Queue<Vector3> _path = new();
	private readonly List<Action> _steps = new();
	private Action? _onArrive;
	private float _wait;
	private Action? _onWait;
	private int _step;
	private Actor? _actor;
	private CarryProp _carry = null!;
	private Vector3 _centre;
	private float _radius;

	/// <summary>Житель біля моделі будівлі model (уже в дереві сцени, з маркерами місць); стартує спереду праворуч.</summary>
	public static ShowcaseWorker Create(Node3D model, bool woman)
	{
		var worker = new ShowcaseWorker { Name = "Worker" };
		worker._actor = ModelLibrary.Character(woman ? "townette" : "townie");
		if (worker._actor is not null)
			worker.AddChild(worker._actor);
		worker._carry = CarryProp.Create();
		worker.AddChild(worker._carry);
		worker.Plan(model);
		return worker;
	}

	private void Plan(Node3D model)
	{
		_centre = model.GlobalPosition with { Y = 0 };
		var size = model.HasMeta("size") ? (Vector3)model.GetMeta("size") : new Vector3(1.7f, 1f, 1.7f);
		_radius = BuildingSpots.Outside(size);
		var start = _centre + new Vector3(1, 0, 1).Normalized() * _radius;
		Position = start;

		var (doorMarker, work) = BuildingSpots.Find(model);
		var door = BuildingSpots.Spot(doorMarker, _centre, "idle");
		bool enter = model.HasMeta(ModelLibrary.EnterMeta);
		foreach (var marker in work)
		{
			var spot = BuildingSpots.Spot(marker, _centre);
			_steps.Add(() => Walk(spot.Position, () =>
			{
				Rotation = new Vector3(0, spot.Yaw, 0);
				Pose(spot.Clip);
				Wait(WorkSeconds, () => Pose("idle"));
			}));
		}
		if (enter)
		{
			// З вантажем — у двері, на пів кроку всередину, зникає; за мить виходить тими ж дверима порожній.
			_steps.Add(() =>
			{
				Load("wood");
				Walk(door.Position, () =>
				{
					_path.Enqueue(BuildingSpots.Inside(_centre, door));
					_onArrive = () =>
					{
						Visible = false;
						Load(null);
						Wait(InsideSeconds, () =>
						{
							Visible = true;
							_path.Enqueue(door.Position);
						});
					};
				});
			});
		}
		else if (work.Count == 0)
			_steps.Add(() => Walk(door.Position, () => { Rotation = new Vector3(0, door.Yaw, 0); Wait(WorkSeconds, () => { }); }));
		_steps.Add(() => Walk(start, () => Wait(1f, () => { })));
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		if (_path.Count > 0)
		{
			var target = _path.Peek();
			var to = (target - Position) with { Y = 0 };
			float step = Speed * dt;
			if (to.Length() <= step)
			{
				Position = target;
				_path.Dequeue();
				if (_path.Count == 0 && _onArrive is { } arrive)
				{
					_onArrive = null;
					arrive();
				}
				return;
			}
			var direction = to.Normalized();
			Position = (Position + direction * step) with { Y = Mathf.Lerp(Position.Y, target.Y, step / to.Length()) };
			Rotation = new Vector3(0, Mathf.Atan2(direction.X, direction.Z), 0);
			return;
		}
		if (_onWait is not null)
		{
			_wait -= dt;
			if (_wait <= 0)
			{
				var done = _onWait;
				_onWait = null;
				done();
			}
			return;
		}
		// Нічого не робить — наступний крок по колу.
		if (_onArrive is null && _steps.Count > 0)
			_steps[_step++ % _steps.Count]();
	}

	/// <summary>Від поточного місця до цілі довкола будівлі: назовні, по колу, до цілі (як у грі — не крізь стіни).</summary>
	private void Walk(Vector3 to, Action onArrive)
	{
		var from = Position;
		var outFrom = _centre + Out(from) * _radius;
		var outTo = _centre + Out(to) * _radius;
		if (from.DistanceTo(outFrom) > 0.05f)
			_path.Enqueue(outFrom);
		foreach (var point in BuildingSpots.Around(_centre, _radius, outFrom, outTo))
			_path.Enqueue(point);
		_path.Enqueue(outTo);
		_path.Enqueue(to);
		_onArrive = onArrive;
	}

	private Vector3 Out(Vector3 point)
	{
		var direction = (point - _centre) with { Y = 0 };
		return direction.LengthSquared() > 0.0001f ? direction.Normalized() : Vector3.Back;
	}

	private void Wait(float seconds, Action done)
	{
		_wait = seconds;
		_onWait = done;
	}

	private void Pose(string clip)
	{
		if (_actor is not null)
			_actor.Still = clip;
	}

	private void Load(string? id)
	{
		_carry.Carry(id);
		if (_actor is not null)
			_actor.Moving = id is null ? "walk" : "carry";
	}
}
