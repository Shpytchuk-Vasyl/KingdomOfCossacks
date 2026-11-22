using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Сенсорне керування воїном (режим Контроль) на екранах різних розмірів: джойстики й кнопки не дрібніші за кнопку
/// інтерфейсу, цілком у безпечній зоні (не під вирізом камери, не на смузі жестів, не в заокругленому куті) і не
/// накладаються одна на одну — і згори, і від першої особи. Розміри — у пікселях інтерфейсу після масштабу
/// ScreenSetup (висота телефона — 535, планшета й ПК — 720).
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class TouchLayoutTest
{
	/// <summary>Екран (ширина × висота інтерфейсу) і його безпечна зона: виріз зліва, смуга жестів знизу, кути.</summary>
	private static readonly (string Name, Vector2I Size, Insets Insets)[] Screens =
	{
		("телефон 5,5\" 16:9", new(951, 535), new(50, 16, 16, 24)),
		("телефон 6,7\" 20:9", new(1189, 535), new(50, 16, 16, 24)),
		("планшет 10\" 16:10", new(1152, 720), new(16, 16, 16, 16)),
		("ПК 1280×720", new(1280, 720), default),
	};

	private bool _touchModeBefore;

	[Before]
	public void Remember() => _touchModeBefore = PlayerControls.TouchMode;

	[After]
	public void Cleanup()
	{
		PlayerControls.TouchMode = _touchModeBefore;
		ScreenSetup.InsetsForTest = null;
		PlayerControls.Reset();
	}

	[TestCase(Timeout = 60000)]
	public async Task ControlsFitEveryScreenInsideTheSafeArea()
	{
		PlayerControls.TouchMode = true;
		var problems = new List<string>();
		foreach (var (name, size, insets) in Screens)
		{
			ScreenSetup.InsetsForTest = insets;
			bool eyes = false;
			var viewport = new SubViewport { Size = size };
			var touch = new TouchControls();
			touch.Setup(() => true, () => { },
				canLand: () => true, land: () => { },
				ability: () => new TouchControls.Ability("morok", "Морок", 3f), useAbility: () => { },
				canUseEyes: () => true, inEyes: () => eyes, toggleEyes: () => { });
			viewport.AddChild(touch);
			using var runner = ISceneRunner.Load(viewport, autoFree: true);
			await runner.SimulateFrames(5);
			problems.AddRange(Check($"{name}, згори", touch, size, insets));
			eyes = true;
			await runner.SimulateFrames(5);
			problems.AddRange(Check($"{name}, очі", touch, size, insets));
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	private static IEnumerable<string> Check(string screen, TouchControls touch, Vector2I size, Insets insets)
	{
		var safe = new Rect2(insets.Left, insets.Top, size.X - insets.Left - insets.Right, size.Y - insets.Top - insets.Bottom);
		var controls = touch.InteractiveControlsForTest().Where(c => c.IsVisibleInTree()).ToList();
		// Згори: два джойстики, хрестик, «Висадка», вміння, «Очі»; від першої особи замість правого джойстика — постріл.
		if (controls.Count < 6)
			yield return $"{screen}: видно лише {controls.Count} елементів ({string.Join(", ", controls.Select(c => c.Name))})";
		foreach (var control in controls)
		{
			var rect = control.GetGlobalRect();
			if (Mathf.Min(rect.Size.X, rect.Size.Y) < Widgets.ButtonSize)
				yield return $"{screen}: {control.Name} замалий для пальця — {rect.Size}";
			if (!safe.Encloses(rect))
				yield return $"{screen}: {control.Name} {rect} виходить за безпечну зону {safe}";
		}
		for (int i = 0; i < controls.Count; i++)
		{
			for (int j = i + 1; j < controls.Count; j++)
			{
				if (controls[i].GetGlobalRect().Intersects(controls[j].GetGlobalRect()))
					yield return $"{screen}: {controls[i].Name} і {controls[j].Name} накладаються";
			}
		}
	}
}
