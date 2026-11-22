using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>Набори графіки (дуже низька · низька · середня · висока), читання старого settings.cfg з окремими пунктами; сцена налаштувань відкривається.</summary>
[TestSuite]
[RequireGodotRuntime]
public partial class SettingsTest
{
	[TestCase]
	public void PresetsAsDocumented()
	{
		var veryLow = GraphicsOptions.For(GraphicsQuality.VeryLow);
		AssertThat(veryLow.Minimal).IsTrue();
		AssertThat(veryLow.Shadows || veryLow.Meadow || veryLow.SmoothAnimation || veryLow.FullResolution || veryLow.Antialiasing).IsFalse();
		var low = GraphicsOptions.For(GraphicsQuality.Low);
		AssertThat(low.Shadows || low.Meadow || low.SmoothAnimation || low.FullResolution || low.Antialiasing || low.Minimal).IsFalse();
		var medium = GraphicsOptions.For(GraphicsQuality.Medium);
		AssertThat(medium.SmoothAnimation && medium.Antialiasing).IsTrue();
		AssertThat(medium.Shadows || medium.Meadow).IsFalse();
		var high = GraphicsOptions.For(GraphicsQuality.High);
		AssertThat(high.Shadows && high.Meadow && high.SmoothAnimation && high.FullResolution && high.Antialiasing).IsTrue();
	}

	[TestCase]
	public void QualityFollowsOptions()
	{
		foreach (var preset in GraphicsOptions.Presets)
			AssertThat(GraphicsOptions.For(preset).Quality).IsEqual(preset);
		// Окремих пунктів у налаштуваннях немає: поєднання зі старого файлу стає найближчим набором.
		AssertThat((GraphicsOptions.For(GraphicsQuality.High) with { Shadows = false }).Quality).IsEqual(GraphicsQuality.High);
		AssertThat((GraphicsOptions.For(GraphicsQuality.High) with { Shadows = false, Meadow = false }).Quality).IsEqual(GraphicsQuality.Medium);
		AssertThat((GraphicsOptions.For(GraphicsQuality.Low) with { FullResolution = true }).Quality).IsEqual(GraphicsQuality.Medium);
	}

	/// <summary>Старий settings.cfg з "custom" і окремими пунктами графіки не ламає налаштувань.</summary>
	[TestCase]
	public void OldSettingsFileStillReads()
	{
		var file = new ConfigFile();
		AssertThat(Settings.QualityFromFile(file, GraphicsQuality.Medium)).IsEqual(GraphicsQuality.Medium);

		file.SetValue("graphics", "quality", "low");
		AssertThat(Settings.QualityFromFile(file, GraphicsQuality.High)).IsEqual(GraphicsQuality.Low);
		// Так набір і пишеться (GraphicsQuality.ToString().ToLowerInvariant()).
		file.SetValue("graphics", "quality", GraphicsQuality.VeryLow.ToString().ToLowerInvariant());
		AssertThat(Settings.QualityFromFile(file, GraphicsQuality.High)).IsEqual(GraphicsQuality.VeryLow);

		file.SetValue("graphics", "quality", "custom");
		file.SetValue("graphics", "shadows", false);
		file.SetValue("graphics", "meadow", true);
		file.SetValue("graphics", "smooth_animation", true);
		file.SetValue("graphics", "full_resolution", true);
		AssertThat(Settings.QualityFromFile(file, GraphicsQuality.Low)).IsEqual(GraphicsQuality.High);

		file.SetValue("graphics", "meadow", false);
		AssertThat(Settings.QualityFromFile(file, GraphicsQuality.High)).IsEqual(GraphicsQuality.Medium);

		file.SetValue("graphics", "quality", "щось не те");
		file.SetValue("graphics", "smooth_animation", false);
		file.SetValue("graphics", "full_resolution", false);
		AssertThat(Settings.QualityFromFile(file, GraphicsQuality.High)).IsEqual(GraphicsQuality.Low);
	}

	[TestCase]
	public void ScreenLoads()
	{
		var screen = UI.SettingsScreen.Create(() => { });
		AssertThat(screen).IsNotNull();
		AssertThat(screen.GetNodeOrNull<Button>("%Back")).IsNotNull();
		// Набір графіки — повзунок, окремих перемикачів графіки немає.
		AssertThat(screen.GetNodeOrNull<HSlider>("%Quality")).IsNotNull();
		AssertThat(screen.GetNodeOrNull("%Shadows")).IsNull();
		screen.Free();
	}
}
