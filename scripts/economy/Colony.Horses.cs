using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Коні в стайні: щодня кожен кінь їсть зерно (horses.grain_per_horse) і п'є з криниці поруч зі стайнею.
/// Голодний чи без води кінь тікає з шансом horses.runaway_chance. Коні, що чекають першої стайні, не тікають.
/// </summary>
public partial class Colony
{
	/// <summary>Чи є криниця на відстані well_reach від стайні — без неї коні не напоєні.</summary>
	public bool HasWaterFor(Building stable) =>
		NearestWell(stable.GlobalPosition, Balance.WellReach * Map.TileSize) is not null;

	/// <summary>Скільки днів коням стайні вистачить зерна, що є в місті (на всі стайні разом).</summary>
	public int HorseFeedDays()
	{
		int horses = Own.Where(b => b.IsOperational && b.Def.KeptResource is not null).Sum(b => b.Goods.Get(b.Def.KeptResource!.Value));
		int perDay = horses * Balance.Horses.GrainPerHorse;
		return perDay == 0 ? int.MaxValue : Stock.Get(ResourceType.Grain) / perDay;
	}

	internal void TendHorses()
	{
		int fled = 0;
		bool thirsty = false;
		foreach (var stable in Own.Where(b => b.IsOperational && b.Def.KeptResource is not null).ToList())
		{
			var kept = stable.Def.KeptResource!.Value;
			int horses = stable.Goods.Get(kept);
			if (horses == 0)
				continue;
			bool water = HasWaterFor(stable);
			thirsty |= !water;
			int fed = water ? Stock.TakeUpTo(ResourceType.Grain, horses * Balance.Horses.GrainPerHorse) / Mathf.Max(1, Balance.Horses.GrainPerHorse) : 0;
			int run = 0;
			for (int i = fed; i < horses; i++)
			{
				if (GD.Randf() < Balance.Horses.RunawayChance)
					run++;
			}
			fled += stable.Goods.Take(kept, run);
		}
		if (fled == 0)
			return;
		string why = thirsty ? Text.Tr("біля стайні немає криниці") : Text.Tr("бракує зерна");
		GD.Print($"[стайня] утекло коней: {fled} ({why})");
		_hud?.ShowMessage(Text.TrN("Утік {0} кінь — {1}", "Утекли {0} коні — {1}", fled, why), 5f);
	}
}
