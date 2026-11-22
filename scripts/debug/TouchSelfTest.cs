using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Самоперевірка сенсорного керування без телефона. Запуск:
/// godot --headless res://scenes/battle_prototype.tscn -- --touch --touch-test
/// Бере козака під керування, «торкається» лівого джойстика (рух) і правого (приціл → постріл)
/// подіями ScreenTouch/ScreenDrag і друкує, чи воїн зрушив і чи вистрілив.
/// </summary>
public partial class TouchSelfTest : Node
{
	private BattleManager _battle = null!;
	private TouchControls _touch = null!;
	private Unit? _unit;
	private Vector3 _start;
	private float _time;
	private float _releasedAt;
	private int _step;

	public void Setup(BattleManager battle, TouchControls touch)
	{
		_battle = battle;
		_touch = touch;
	}

	public override void _Process(double delta)
	{
		_time += (float)delta;
		switch (_step)
		{
			case 0 when _time > 0.3f:
				_unit = _battle.Units.First(u => u.Team == Team.Cossacks);
				_battle.TakeControl(_unit);
				_step++;
				break;
			case 1 when _time > 0.6f:
				// Лівий джойстик: палець у центр і вправо до краю — воїн має йти праворуч по екрану.
				_start = _unit!.GlobalPosition;
				var move = _touch.MoveStick.GetGlobalRect().GetCenter();
				Send(new InputEventScreenTouch { Index = 0, Position = move, Pressed = true });
				Send(new InputEventScreenDrag { Index = 0, Position = move + new Vector2(90, 0), Relative = new Vector2(90, 0) });
				_step++;
				break;
			case 2 when _time > 1.6f:
				float moved = _unit!.GlobalPosition.DistanceTo(_start);
				var screenRight = _battle.Camera.GlobalBasis.X with { Y = 0 };
				float alongRight = (_unit.GlobalPosition - _start).Dot(screenRight.Normalized());
				GD.Print($"[touch] рух: зрушив на {moved:0.0} м, з них праворуч по екрану {alongRight:0.0} м — {(alongRight > 2 ? "OK" : "ПОМИЛКА")}");
				Send(new InputEventScreenTouch { Index = 0, Position = _touch.MoveStick.GetGlobalRect().GetCenter(), Pressed = false });

				// Правий джойстик: тягнемо вгору (приціл уперед) і відпускаємо — має бути постріл.
				var aim = _touch.AimStick.GetGlobalRect().GetCenter();
				Send(new InputEventScreenTouch { Index = 1, Position = aim, Pressed = true });
				Send(new InputEventScreenDrag { Index = 1, Position = aim + new Vector2(0, -90), Relative = new Vector2(0, -90) });
				_step++;
				break;
			// Відпускаємо, лише коли воїн перезарядився: до взяття під керування він міг стріляти сам.
			case 3 when _time > 2.1f && _unit!.ReloadLeft <= 0:
				GD.Print($"[touch] приціл: джойстик активний = {_touch.AimStick.Active}, значення {_touch.AimStick.Value}");
				Send(new InputEventScreenTouch { Index = 1, Position = _touch.AimStick.GetGlobalRect().GetCenter() + new Vector2(0, -90), Pressed = false });
				_releasedAt = _time;
				_step++;
				break;
			case 4 when _time > _releasedAt + 0.2f:
				bool fired = _unit!.ReloadLeft > 0.5f;
				GD.Print($"[touch] постріл після відпускання: {(fired ? "OK" : "ПОМИЛКА")} (перезарядка {_unit.ReloadLeft:0.0} с)");
				GetTree().Quit();
				_step++;
				break;
		}
	}

	/// <summary>
	/// Події дотику йдуть у координатах вікна, а розмітка — в координатах інтерфейсу
	/// (масштабованих під екран), тож переводимо, як це зробив би справжній палець.
	/// </summary>
	private void Send(InputEvent @event)
	{
		var toWindow = GetViewport().GetFinalTransform();
		switch (@event)
		{
			case InputEventScreenTouch touch:
				touch.Position = toWindow * touch.Position;
				break;
			case InputEventScreenDrag drag:
				drag.Position = toWindow * drag.Position;
				drag.Relative = toWindow.BasisXform(drag.Relative);
				break;
		}
		Input.ParseInputEvent(@event);
	}
}
