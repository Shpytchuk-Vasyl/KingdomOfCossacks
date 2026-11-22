using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Коронна застава: рівні задає місія, захоплену не покращують; сполох — збройний загін іде
/// на коронну будівлю без захисників, і застава поруч наймає воїнів. Кобзарі самі сполоху не здіймають, а кого вбили
/// вже в цьому бою, того не замінюють.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class RoyalOutpostTest
{
	[After]
	public void Cleanup()
	{
		Engine.TimeScale = 1;
		GameSession.Instance.EndMission();
	}

	[TestCase]
	public void OutpostLevelsGoInCampOrder()
	{
		var royal = new RoyalDef { OutpostLevels = new() { 3, 2 } };
		AssertThat(royal.OutpostLevel(0)).IsEqual(3);
		AssertThat(royal.OutpostLevel(1)).IsEqual(2);
		AssertThat(royal.OutpostLevel(5)).IsEqual(2);
		AssertThat(new RoyalDef { OutpostLevels = new() }.OutpostLevel(0)).IsEqual(1);

		// Важка складність вільної гри — застави щонайменше 2-го рівня; звичайна — як у балансі.
		var def = FreePlayDef.Load();
		var balance = EconomyBalance.Load().Royal;
		var hard = def.Apply(balance, GameRules.Classic with { Difficulty = Difficulty.Hard });
		AssertThat(hard.OutpostLevels.All(level => level >= 2)).IsTrue();
		AssertThat((object)hard.Recruit).IsSame(balance.Recruit);
		AssertThat(def.Apply(balance, GameRules.Classic).OutpostLevels).IsEqual(balance.OutpostLevels);
	}

	[TestCase(Timeout = 120000)]
	public async Task EmptyOutpostHiresDefendersOncePerFight()
	{
		var (runner, colony) = await Load();
		using var _ = runner;
		var battlefield = colony.Battlefield;
		var outpost = Outpost(colony);
		AssertThat(outpost.Level).IsEqual(2);
		AssertThat(outpost.LevelDef.Garrison).IsEqual(5);
		AssertThat(Royals(colony)).IsEqual(0);
		// Панель нападу попереджає, скільки найме сполох; за свою будівлю Корона не наймає.
		AssertThat(colony.RoyalAi.AlarmGuards(outpost)).IsEqual(2);
		AssertThat(colony.RoyalAi.AlarmGuards(colony.GuildHall!)).IsEqual(0);

		battlefield.Attack(outpost, colony.Team, Ours(colony, warriors: true));
		await runner.Seconds(0.2);
		var fight = battlefield.FightAt(outpost)!;
		AssertThat(fight.Alarmed).IsTrue();
		var hired = battlefield.Units.Where(u => u.Team == Team.Royals).ToList();
		AssertThat(hired.Count).IsEqual(outpost.LevelDef.Emergency);
		AssertThat(hired.Count).IsEqual(2);
		// Найняті — приписані до шанця, стоять у бою на захисті й сильніші, як і вся його залога (125 %).
		float baseHp = colony.Balance.Military.Units[UnitIds.Royal].MaxHp;
		foreach (var unit in hired)
		{
			AssertThat(unit.Home).IsEqual(outpost);
			AssertThat(fight.Defenders.Contains(unit)).IsTrue();
			AssertThat(unit.Stats.MaxHp).IsEqualApprox(baseHp * 1.25f, 0.01f);
		}

		// Полягли в цьому ж бою — нових не наймають: далі звичайна облога.
		foreach (var unit in hired)
			unit.LoseHp(unit.Hp);
		await runner.Seconds(0.3);
		AssertThat(Royals(colony)).IsEqual(0);
	}

	[TestCase(Timeout = 120000)]
	public async Task KobzarsRaiseNoAlarmButArmedReinforcementsDo()
	{
		var (runner, colony) = await Load();
		using var _ = runner;
		var battlefield = colony.Battlefield;
		var outpost = Outpost(colony);
		var hut = colony.Buildings.First(b => b.Faction == Team.Royals && b.Def.Id == "settlement");

		// Самі кобзарі на коронну хату: тривоги немає, слово бере порожні будівлі (Біла Церква).
		battlefield.Attack(hut, colony.Team, Ours(colony, warriors: false));
		await runner.Seconds(0.2);
		AssertThat(battlefield.FightAt(hut)!.Alarmed).IsFalse();
		AssertThat(Royals(colony)).IsEqual(0);

		// Підійшли козаки — хата біля застави, тож застава наймає захисників і для неї.
		battlefield.Attack(hut, colony.Team, Ours(colony, warriors: true));
		await runner.Seconds(0.2);
		var defenders = battlefield.FightAt(hut)!.Defenders;
		AssertThat(defenders.Count).IsEqual(2);
		AssertThat(defenders.All(u => u.Home == outpost)).IsTrue();
	}

	[TestCase(Timeout = 120000)]
	public async Task CapturedOutpostIsNotUpgraded()
	{
		var (runner, colony) = await Load();
		using var _ = runner;
		var outpost = Outpost(colony);
		colony.World.OnSiteCaptured(outpost, colony.Team, propaganda: false);
		AssertThat(outpost.Faction).IsEqual(colony.Team);
		AssertThat(outpost.NextLevel).IsNotNull();
		AssertThat(colony.CanUpgrade(outpost, out string reason)).IsFalse();
		AssertThat(reason).IsNotEmpty();
	}

	/// <summary>Тест-карта «Сполох»: шанець без залоги, у нас 4 козаки й кобзар.</summary>
	private static async Task<(ISceneRunner Runner, Colony Colony)> Load()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("alarm"));
		var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		return (runner, colony);
	}

	private static Building Outpost(Colony colony) =>
		colony.Buildings.First(b => b.Faction == Team.Royals && b.Def.Id == BuildingIds.RoyalBarracks);

	private static int Royals(Colony colony) => colony.Battlefield.Units.Count(u => u.Team == Team.Royals);

	private static System.Collections.Generic.List<Unit> Ours(Colony colony, bool warriors) =>
		colony.Battlefield.Available(colony.Team).Where(u => warriors ? u.IsWarrior : u.Role == UnitRole.Kobzar).ToList();
}
