using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Debug;

/// <summary>Замість гравця посилає вільних воїнів на найближчу королівську будівлю (автотести).</summary>
public static class AutoCommander
{
	private static readonly (string TypeId, int Count)[] EveryoneAvailable = UnitIds.Ours.Select(id => (id, 5)).ToArray();

	/// <summary>
	/// Атакує, якщо наших атак зараз немає і вільних воїнів щонайменше minSquad (або стільки ж кобзарів — тоді це
	/// захоплення словом). Чайки, що допливуть до цілі, спершу саджають десант, як гравець на панелі чайки
	/// (козаки, кобзарі, гармаші — скільки влізе), і напад рушає, коли всі посаджені сіли.
	/// </summary>
	public static void TryAttack(Colony colony, int minSquad = 2)
	{
		var battlefield = colony.Battlefield;
		if (colony.GuildHall is null || battlefield.Fights.Any(f => f.AttackerTeam == Team.Cossacks))
			return;

		var center = colony.GuildHall.GlobalPosition;
		var target = colony.Buildings
			.Where(b => b.Faction == Team.Royals && !b.IsStructure)
			.MinBy(b => b.GlobalPosition.DistanceSquaredTo(center));
		if (target is null)
			return;

		var chaikas = battlefield.Available(Team.Cossacks).Where(u => u.IsNaval && battlefield.CanLandNear(u, target)).ToList();
		foreach (var chaika in chaikas)
			battlefield.FillChaika(chaika);
		if (chaikas.Any(battlefield.IsSeating))
			return;

		// Чайка — транспорт: сама по собі не загін; її десант — загін.
		var squad = battlefield.Available(Team.Cossacks).ToList();
		var crews = squad.Where(u => u.IsNaval).SelectMany(u => u.Passengers).ToList();
		int warriors = squad.Count(u => u.IsWarrior) + crews.Count(u => u.IsWarrior);
		int kobzars = squad.Count(u => u.Role == UnitRole.Kobzar) + crews.Count(u => u.Role == UnitRole.Kobzar);
		if (warriors < minSquad && kobzars < minSquad)
			return;

		if (battlefield.Dispatch(target, Team.Cossacks, EveryoneAvailable))
		{
			var names = squad.Concat(crews).GroupBy(u => u.Stats.Name).Select(g => $"{g.Key} ×{g.Count()}");
			GD.Print($"[autotest] атака на «{target.LevelDef.Name}»: {string.Join(", ", names)}");
		}
	}
}
