using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.Visual;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Позначки будівлі й жителя не висять заздалегідь: риштування — лише поки будівля зводиться чи покращується, підпис —
/// лише з текстом, кільце вибору — з першим вибором, «Бунт!» — лише на час бунту. Тест-карта «Пісочниця».
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class BuildingMarksTest
{
	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	[TestCase(Timeout = 120000)]
	public async Task MarksExistOnlyWhileNeeded()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("sandbox"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);

		// Готові будівлі не тримають ні риштування, ні порожнього підпису.
		AssertThat(colony.Buildings.Where(b => b.State == BuildingState.Active).Any(b => Has<Scaffold>(b))).IsFalse();
		var house = colony.Buildings.First(b => b.Faction == colony.Team && b.State == BuildingState.Active
			&& b.NextLevel is not null && !b.IsStructure);
		AssertThat(Has<Label3D>(house)).IsFalse();
		AssertThat(Has<MeshInstance3D>(house, m => m.Mesh is TorusMesh)).IsFalse();

		// Покращення — риштування й відсоток над дахом; кінець — обидва звільнені.
		house.StartUpgrade();
		await runner.Seconds(0.3);
		AssertThat(Has<Scaffold>(house)).IsTrue();
		AssertThat(Has<Label3D>(house)).IsTrue();
		house.Complete();
		await runner.Seconds(0.3);
		AssertThat(Has<Scaffold>(house)).IsFalse();
		AssertThat(Has<Label3D>(house)).IsFalse();

		house.SetSelected(true);
		AssertThat(Has<MeshInstance3D>(house, m => m.Mesh is TorusMesh && m.Visible)).IsTrue();
		house.SetSelected(false);

		// «Бунт!» — лише поки житель бунтує.
		var townie = colony.Townies[0];
		AssertThat(townie.IsStriking).IsFalse();
		AssertThat(Has<Label3D>(townie)).IsFalse();
		townie.SetStriking(true);
		AssertThat(townie.IsStriking).IsTrue();
		AssertThat(Has<Label3D>(townie)).IsTrue();
		townie.SetStriking(false);
		await runner.AwaitIdleFrame();
		AssertThat(townie.IsStriking).IsFalse();
		AssertThat(Has<Label3D>(townie)).IsFalse();
	}

	/// <summary>Чи є серед прямих дітей вузол типу T (той, що чекає QueueFree, не рахується).</summary>
	private static bool Has<T>(Node node, System.Func<T, bool>? match = null) where T : Node =>
		node.GetChildren().OfType<T>().Any(child => !child.IsQueuedForDeletion() && (match is null || match(child)));
}
