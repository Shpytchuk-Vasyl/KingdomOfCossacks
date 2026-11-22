using System.Collections.Generic;
using System.Linq;
using KingdomOfCossacks.Audio;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Military;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Військо з боку міста: резерв кампанії, залоги, воїни з виробництва, настрій від загиблих, утрачена й здобута будівля,
/// відбиті напади.
/// </summary>
public partial class Colony
{
	/// <summary>Козаки кампанії, що вижили минулого разу, приходять до Ратуші.</summary>
	private void SpawnReserve(Building guildHall)
	{
		int reserve = GameSession.Instance.IsCampaignMission ? GameSession.Instance.State!.Reserve : 0;
		for (int i = 0; i < reserve; i++)
			Battlefield.SpawnUnit(Team, UnitIds.Cossack, guildHall);
		if (reserve > 0)
			_hud?.ShowMessage(Text.Tr("До Ратуші підійшли ваші козаки: {0}", reserve), 5f);
	}

	public bool HasGarrisonRoom(Building building) =>
		Battlefield.CountHomed(building) < building.LevelDef.Garrison;

	/// <summary>Чи ще можна вчити цього воїна тут: межа на будівлю (max_per_home, характерник — один на Курінь).</summary>
	public bool HasRoomFor(Building building, ProductionDef production) =>
		production.MaxPerHome <= 0
		|| Battlefield.AllUnits.Count(u => u.Home == building && u.Stats.TypeId == production.Unit) < production.MaxPerHome;

	public void SpawnMilitary(Building home, string unitId) =>
		Battlefield.SpawnUnit(Team, unitId, home);

	/// <summary>
	/// Воїн загинув (killed) чи покинув поле: смерть у бою змінює настрій міста. Свій загинув — гірше; загинув ворог
	/// у бою, де билося це місто (воїнами чи за свою будівлю), — краще.
	/// </summary>
	private void OnUnitDied(Unit unit, bool killed)
	{
		if (!killed)
			return;

		var happiness = Balance.Military.Happiness;
		if (unit.Team == Team)
			ChangeHappiness(unit.Role == UnitRole.Kobzar ? happiness.KobzarDied : happiness.CossackDied, MoodSource.Battle);
		else if (unit.LastFight is { } fight && (fight.All.Any(u => u.Team == Team) || fight.Site is Building { } site && site.Faction == Team))
			ChangeHappiness(happiness.RoyalKilled, MoodSource.Battle);
	}

	/// <summary>Будівлю цього міста захопили (Корона чи суперник): працівники вільні, мешканці безхатні.</summary>
	internal void OnLost(Building site, Team captor)
	{
		LoseBuilding(site);
		// Звук — і коли будівлю втрачає місто суперника: гравець свідомо чує втрати й здобутки суперників.
		AudioManager.Play(Sound.Loss);
		// Цілими фразами: «військо захопило», але «суперник захопив».
		bool royals = captor == Team.Royals;
		string name = site.LevelDef.Name;
		_hud?.ShowMessage(site == GuildHall
			? royals ? Text.Tr("Поразка! Коронне військо захопило Ратушу!") : Text.Tr("Поразка! Суперник захопив Ратушу!")
			: royals ? Text.Tr("Поразка! Коронне військо захопило «{0}»", name) : Text.Tr("Поразка! Суперник захопив «{0}»", name), 5f);
	}

	/// <summary>
	/// Місто здобуло будівлю (уже своя): лічильники, прохідність, житло й працівники, настрій. loot — товари, що лежали
	/// на взятому складі: лишаються на ньому, уже наші (склад не діє — лягають на інші склади, скільки влізе).
	/// </summary>
	internal void OnGained(Building site, bool propaganda, bool royalsWereDefeated, IReadOnlyList<KeyValuePair<ResourceType, int>> loot)
	{
		Captures++;
		if (propaganda)
			PropagandaCaptures++;
		// Фанфари — і для міста суперника: гравець свідомо чує здобутки суперників (як і їхні втрати в OnLost).
		AudioManager.Play(Sound.Fanfare);
		if (site.State == BuildingState.Active)
			HandleCompleted(site);
		if (propaganda)
			ChangeHappiness(Balance.Military.Happiness.PropagandaCapture, MoodSource.Propaganda);
		foreach (var (resource, amount) in loot)
		{
			if (Stock.IsActive(site.Goods))
				site.Goods.AddAll(resource, amount);
			else
				Stock.Add(resource, amount);
		}

		string name = site.LevelDef.Name;
		_hud?.ShowMessage(!royalsWereDefeated && RoyalAi.IsDefeated
			? Text.Tr("Коронні застави впали! Округу звільнено!")
			: loot.Count > 0 ? Text.Tr("Перемога! «{0}» тепер наша — разом з усім, що там лежало", name)
			: propaganda ? Text.Tr("Перемога! «{0}» тепер наша — і без жодного пострілу", name)
			: Text.Tr("Перемога! «{0}» тепер наша", name), 5f);
	}

	/// <summary>Напад відбито: своїм — «відбито», нападникам — «не вдався» (лише те місто, якого це стосується).</summary>
	private void OnAttackRepelled(Building site, Team attackers)
	{
		if (site.Faction == Team)
			_hud?.ShowMessage(Text.Tr("Напад на «{0}» відбито!", site.LevelDef.Name), 4f);
		else if (attackers == Team)
			_hud?.ShowMessage(Text.Tr("Штурм «{0}» не вдався — наш загін поліг", site.LevelDef.Name), 4f);
	}
}
