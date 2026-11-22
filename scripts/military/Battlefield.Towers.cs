using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Military;

/// <summary>Вежі стріляють по найближчому ворогу в межах дальності.</summary>
public partial class Battlefield
{
	private const float TowerMuzzleHeight = 3f;
	private const float TowerSpreadDegrees = 4f;
	private const float TowerBulletSpeed = 30f;

	private readonly Dictionary<Building, float> _towerReload = new();
	private readonly List<Building> _goneTowers = new();

	/// <summary>Кожна вежа стріляє по найближчому ворогу в межах дальності.</summary>
	private void FireTowers(float dt)
	{
		// Постріл вежі будівель не додає й не прибирає, тож список можна обходити напряму.
		foreach (var tower in _colony.Buildings)
		{
			if (!tower.IsStanding || tower.LevelDef.Tower is not { } def)
				continue;
			float reload = _towerReload.GetValueOrDefault(tower) - dt;
			_towerReload[tower] = reload;
			if (reload > 0)
				continue;

			Unit? target = null;
			float nearest = def.Range;
			foreach (var unit in _units)
			{
				// Під мороком характерника вежа не бачить.
				if (unit.Team == tower.Faction || !unit.IsAlive || unit.IsHidden)
					continue;
				float distance = DistanceTo(unit, tower);
				if (distance <= nearest && (target is null || distance < nearest))
				{
					target = unit;
					nearest = distance;
				}
			}
			if (target is null)
				continue;

			_towerReload[tower] = def.ReloadTime;
			var muzzle = tower.GlobalPosition + Vector3.Up * TowerMuzzleHeight;
			Audio.AudioManager.Play(Audio.Sound.Musket, muzzle);
			var direction = new Vector3(target.GlobalPosition.X - muzzle.X, 0, target.GlobalPosition.Z - muzzle.Z).Normalized();
			float spread = (float)GD.RandRange(-TowerSpreadDegrees, TowerSpreadDegrees);
			direction = DetMath.RotatedY(direction, Mathf.DegToRad(spread));

			var bullet = new Bullet();
			bullet.Setup(this, tower.Faction, def.Damage, direction * TowerBulletSpeed, def.Range);
			AddChild(bullet);
			bullet.GlobalPosition = muzzle with { Y = tower.GlobalPosition.Y + 1.2f };
		}

		_goneTowers.Clear();
		foreach (var tower in _towerReload.Keys)
		{
			if (!IsInstanceValid(tower) || !tower.IsStanding)
				_goneTowers.Add(tower);
		}
		foreach (var gone in _goneTowers)
			_towerReload.Remove(gone);
	}
}
