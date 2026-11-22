using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Debug;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Меню будівництва береже відеопам'ять: мініатюри згладжуються так само, як головне вікно, моделі отримують по одній
/// за кадр, а закрите меню звільняє свої SubViewport-и разом з їхніми буферами. Тест-карта «Пісочниця»: уся наука
/// відкрита, тож у смузі багато будівель.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class BuildPickerTest
{
	[After]
	public void Cleanup() => GameSession.Instance.EndMission();

	[TestCase(Timeout = 120000)]
	public async Task PreviewsFollowWindowMsaaComeOneByOneAndAreFreedOnClose()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("sandbox"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var window = runner.Scene().GetTree().Root;
		var msaa = window.Msaa3D;
		// Не типове значення й не те, що мініатюри мали б самі по собі: видно, що їх бере саме з вікна.
		window.Msaa3D = Viewport.Msaa.Msaa2X;
		try
		{
			colony.Hud!.OpenBuildPicker(null);
			await runner.AwaitIdleFrame();
			var previews = window.FindChildren("*", nameof(SubViewportContainer), recursive: true, owned: false).OfType<BuildingPreview>().ToList();
			AssertThat(previews.Count).IsGreater(5);
			AssertThat(previews.Select(p => p.GetChild<SubViewport>(0).Msaa3D).Distinct().ToList()).ContainsExactly(Viewport.Msaa.Msaa2X);

			// Не всі моделі за один кадр, але скоро — усі.
			AssertThat(previews.Count(p => p.HasModel)).IsLess(previews.Count);
			AssertThat(await runner.Until(() => previews.All(p => p.HasModel), 5)).IsTrue();

			colony.Hud.ClosePopups();
			await runner.AwaitIdleFrame();
			AssertThat(previews.Any(GodotObject.IsInstanceValid)).IsFalse();
		}
		finally
		{
			window.Msaa3D = msaa;
		}
	}
}
