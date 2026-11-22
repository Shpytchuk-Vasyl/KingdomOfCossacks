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
/// Від першої особи: узятий воїн — його очима (камера на висоті очей, власне тіло на прихованому шарі, гармата гармаша
/// видна, у кадрі — зброя), «Очі» перемикає назад згори, вихід з керування все повертає. Чайці очей немає.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class FirstPersonTest
{
	[After]
	public void Cleanup()
	{
		Settings.FirstPersonView = false;
		GameSession.Instance.EndMission();
	}

	[TestCase(Timeout = 120000)]
	public async Task EyesFollowHideBodyAndToggle()
	{
		GameSession.Instance.StartTestMap(TestMapsDef.Load().Get("transport"));
		using var runner = ISceneRunner.Load(GameSession.GameScene, autoFree: true);
		var colony = runner.Scene().GetNode<Colony>("Colony");
		colony.AutosaveEnabled = false;
		await runner.Seconds(0.5);
		var battlefield = colony.Battlefield;
		var camera = battlefield.Camera;
		var gunner = battlefield.Units.First(u => u.Team == Team.Cossacks && u.Stats.TypeId == UnitIds.Gunner);

		battlefield.LocalControl.TakeControlForTest(gunner, eyes: true);
		await runner.Seconds(1);
		AssertThat(camera.IsFirstPerson).IsTrue();
		// Камера — в очах: над воїном на висоті очей (прольот уже скінчився).
		var eyes = gunner.GlobalPosition + Vector3.Up * gunner.EyeHeight;
		AssertThat(camera.GlobalPosition.DistanceTo(eyes)).IsLess(0.05f);
		// Власне тіло камера не бачить, гармату — бачить; у кадрі — зброя (сцена first_person/gunner).
		var layers = gunner.FindChildren("*", nameof(VisualInstance3D), true, false).OfType<VisualInstance3D>().ToList();
		AssertThat(layers.Any(v => v.Layers == UnitView.FirstPersonHiddenLayer)).IsTrue();
		AssertThat(layers.Any(v => v.Layers == 1u)).IsTrue();
		AssertThat(camera.CullMask & UnitView.FirstPersonHiddenLayer).IsEqual(0u);
		AssertThat(camera.GetChildCount()).IsGreater(0);

		// «Очі» — назад згори, тіло знову видно; вибір запам'ятовано.
		battlefield.LocalControl.ToggleEyes();
		AssertThat(camera.IsFirstPerson).IsFalse();
		AssertThat(Settings.FirstPersonView).IsFalse();
		AssertThat(layers.All(v => v.Layers == 1u)).IsTrue();

		battlefield.LocalControl.ToggleEyes();
		AssertThat(camera.IsFirstPerson).IsTrue();
		battlefield.LocalControl.ReleaseControl();
		AssertThat(camera.IsFirstPerson).IsFalse();
		AssertThat(camera.CullMask & UnitView.FirstPersonHiddenLayer).IsNotEqual(0u);
		AssertThat(layers.All(v => v.Layers == 1u)).IsTrue();
		AssertThat(Input.MouseMode).IsNotEqual(Input.MouseModeEnum.Captured);

		// Чайці очей немає: навіть з налаштуванням «Очі» — згори.
		var chaika = battlefield.Units.First(u => u.Team == Team.Cossacks && u.IsNaval);
		battlefield.LocalControl.TakeControlForTest(chaika, eyes: true);
		AssertThat(battlefield.LocalControl.CanUseEyes).IsFalse();
		AssertThat(camera.IsFirstPerson).IsFalse();
		battlefield.LocalControl.ReleaseControl();
	}
}
