using System.Linq;
using Godot;
using KingdomOfCossacks.Audio;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Повна корчма варить мед: коли всі кобзарі вдома (залога повна й ніхто не в поході) і всі працівники на місці,
/// корчма щодня з шансом <see cref="BuildingLevelDef.MeadChance"/> дає <see cref="BuildingLevelDef.MeadAmount"/> питного меду —
/// єдине джерело меду, крім купця. Чим вища корчма, тим шанс і міра більші.
/// </summary>
public partial class Colony
{
	/// <summary>Чи корчма зараз повна: усі працівники й усі кобзарі (вдома, не в бою й не в поході).</summary>
	public bool IsTavernFull(Building tavern)
	{
		var level = tavern.LevelDef;
		if (level.MeadChance <= 0f || level.Garrison <= 0 || !tavern.IsOperational)
			return false;
		int home = Battlefield.Available(Team).Count(u => u.Home == tavern);
		return tavern.Assigned.Count >= level.Workers && home >= level.Garrison;
	}

	private void BrewMead()
	{
		int brewed = 0;
		foreach (var tavern in Own.Where(IsTavernFull).ToList())
		{
			if (GD.Randf() >= tavern.LevelDef.MeadChance)
				continue;
			Stock.Add(ResourceType.Mead, tavern.LevelDef.MeadAmount);
			brewed += tavern.LevelDef.MeadAmount;
		}
		if (brewed == 0)
			return;
		GD.Print($"[корчма] наварено меду: {brewed}");
		AudioManager.Play(Sound.Chime);
		_hud?.ShowMessage(Text.TrN("Повна корчма наварила {0} глек меду", "Повна корчма наварила {0} глеки меду", brewed), 5f);
	}
}
