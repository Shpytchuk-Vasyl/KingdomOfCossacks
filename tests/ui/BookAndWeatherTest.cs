using System;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Economy;
using KingdomOfCossacks.UI;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Книга міста: сцени настрою й складу відкриваються, склад показує кожен товар рівно раз (групи — з
/// economy.json), кожне джерело настрою має назву й значок. Дощ: сцена на місці, краплі — лише на високій графіці.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public partial class BookAndWeatherTest
{
	[TestCase]
	public void StockGroupsCoverEveryGoodOnce()
	{
		var groups = StockPage.Groups(EconomyBalance.Load());
		var shown = groups.SelectMany(g => g.Goods).ToList();
		var expected = Enum.GetValues<ResourceType>().Where(r => r != ResourceType.Gold).ToList();
		AssertThat(shown.Count).IsEqual(shown.Distinct().Count());
		AssertThat(shown.OrderBy(r => r).ToList()).IsEqual(expected.OrderBy(r => r).ToList());
		AssertThat(groups.All(g => g.Goods.Count > 0 && g.Name != "")).IsTrue();
		// Їжу робить їжа: риба — в одній групі з хлібом.
		AssertThat(groups.Single(g => g.Goods.Contains(ResourceType.Fish)).Goods.Contains(ResourceType.Bread)).IsTrue();
	}

	[TestCase]
	public void EveryMoodSourceHasNameAndIcon()
	{
		foreach (var source in Enum.GetValues<MoodSource>())
		{
			AssertThat(HappinessLog.Describe(source)).IsNotEqual(source.ToString());
			AssertThat(ResourceLoader.Exists($"{Icons.Folder}{HappinessLog.IconOf(source)}.svg")).IsTrue();
		}
		AssertThat(MoodNeeds.Change(2)).IsEqual("+2");
		AssertThat(MoodNeeds.Change(-3)).IsEqual("−3");
	}

	[TestCase]
	public void BookScenesLoad()
	{
		var mood = MoodPage.Create();
		AssertThat(mood.GetNodeOrNull<GridContainer>("%Needs")).IsNotNull();
		AssertThat(mood.GetNodeOrNull<ProgressBar>("%Bar")).IsNotNull();
		mood.Free();

		var card = MoodNeedCard.Create();
		card.Show(new MoodNeed("water", "Вода", "Усі хати біля криниці", "відро води +1", 2, NeedStatus.Good));
		AssertThat(card.GetNode<Label>("%Delta").Text).IsEqual("+2");
		card.Free();

		var stock = StockPage.Create();
		AssertThat(stock.GetNodeOrNull<VBoxContainer>("%Groups")).IsNotNull();
		stock.Free();

		var tile = StockTile.Create();
		tile.Show(ResourceType.Wood, 30, 30);
		AssertThat(tile.GetNode<Label>("%Amount").Text).IsEqual("30");
		AssertThat(tile.GetNode<ProgressBar>("%Fill").Value).IsEqual(1.0);
		tile.Free();
	}

	[TestCase]
	public void RainDropsOnlyOnHighGraphics()
	{
		AssertThat(Visual.Rain.ShowsDrops(GraphicsQuality.High)).IsTrue();
		AssertThat(Visual.Rain.ShowsDrops(GraphicsQuality.Medium)).IsFalse();
		AssertThat(Visual.Rain.ShowsDrops(GraphicsQuality.Low)).IsFalse();

		var rain = GD.Load<PackedScene>("res://scenes/rain.tscn").Instantiate<Visual.Rain>();
		var drops = rain.GetNode<GpuParticles3D>("%Drops");
		// Коробка йде за камерою разом із краплями, а не лишає їх позаду.
		AssertThat(drops.LocalCoords).IsTrue();
		AssertThat(drops.Emitting).IsFalse();
		AssertThat(rain.Strength(Weather.Sunny)).IsEqual(0f);
		AssertThat(rain.Strength(Weather.Storm)).IsEqual(1f);
		AssertThat(rain.Strength(Weather.Rain) is > 0f and < 1f).IsTrue();
		rain.Free();

		var loop = Audio.SoundSynth.RainLoop();
		AssertThat(loop.LoopMode).IsEqual(AudioStreamWav.LoopModeEnum.Forward);
		AssertThat(loop.GetLength()).IsGreater(3.0);
	}
}
