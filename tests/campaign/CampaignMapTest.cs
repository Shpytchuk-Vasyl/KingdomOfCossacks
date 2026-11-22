using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>Карта України: сцена з кнопкою «Грати» і її меню, підтвердження в стилі гри, перемикач «усе відкрито».</summary>
[TestSuite]
[RequireGodotRuntime]
public partial class CampaignMapTest
{
	[TestCase]
	public void SceneHasPlayMenuAndConfirmation()
	{
		var map = GD.Load<PackedScene>(Campaign.GameSession.CampaignMapScene).Instantiate();
		foreach (string node in new[] { "%Back", "%Play", "%Continue", "%Restart", "%NewCampaign" })
			AssertThat(map.GetNodeOrNull<Button>(node)).OverrideFailureMessage($"немає кнопки {node}").IsNotNull();
		AssertThat(map.GetNodeOrNull<UI.ConfirmDialog>("%Confirm")).IsNotNull();
		AssertThat(map.GetNodeOrNull<Control>("%PlayMenuLayer")!.Visible).IsFalse();
		map.Free();
	}

	[TestCase]
	public void ConfirmDialogRunsActionOnlyOnConfirm()
	{
		var dialog = UI.ConfirmDialog.Create();
		((SceneTree)Engine.GetMainLoop()).Root.AddChild(dialog);
		AssertThat(dialog.Visible).IsFalse();

		int confirmed = 0;
		dialog.Ask("Нова кампанія?", "Усе пропаде.", "Почати спочатку", () => confirmed++);
		AssertThat(dialog.Visible).IsTrue();
		AssertThat(dialog.GetNode<Button>("%Ok").Text).IsEqual("Почати спочатку");
		dialog.GetNode<Button>("%Cancel").EmitSignal(BaseButton.SignalName.Pressed);
		AssertThat(dialog.Visible).IsFalse();
		AssertThat(confirmed).IsEqual(0);

		dialog.Ask("Почати заново?", "Поступ пропаде.", "Заново", () => confirmed++);
		dialog.GetNode<Button>("%Ok").EmitSignal(BaseButton.SignalName.Pressed);
		AssertThat(dialog.Visible).IsFalse();
		AssertThat(confirmed).IsEqual(1);
		dialog.Free();
	}

	/// <summary>Перемикач «усе відкрито» — у project.godot, а не в коді; сам прогрес кампанії він не змінює.</summary>
	[TestCase]
	public void UnlockAllIsAProjectSetting()
	{
		AssertThat(ProjectSettings.HasSetting(Campaign.CampaignDef.UnlockAllSetting)).IsTrue();
		var campaign = Campaign.CampaignDef.Load();
		var state = new Campaign.CampaignState { Persistent = false };
		var locked = campaign.Regions.Find(r => !r.Start)!;
		AssertThat(state.IsAvailable(locked, campaign)).IsFalse();
		AssertThat(state.Conquered).IsEmpty();
	}

	/// <summary>
	/// Закритих регіонів на карті не видно (ні кільця, ні назви): на початку — лише Січ, а звільнив регіон — з'являються
	/// його сусіди, але не ті, що далі.
	/// </summary>
	[TestCase]
	public void LockedRegionsStayHidden()
	{
		if (Campaign.CampaignDef.UnlockAll)
			return;
		var campaign = Campaign.CampaignDef.Load();
		var state = new Campaign.CampaignState { Persistent = false };
		var start = campaign.Regions.Find(r => r.Start)!;
		var shown = campaign.Regions.FindAll(r => Campaign.CampaignMap.IsOpen(r, state, campaign));
		AssertThat(shown).ContainsExactly(start);

		state.Conquered.Add(start.Id);
		foreach (var region in campaign.Regions)
		{
			bool expected = region == start || campaign.AreNeighbors(start, region);
			AssertThat(Campaign.CampaignMap.IsOpen(region, state, campaign)).OverrideFailureMessage($"{region.Id}").IsEqual(expected);
		}
		AssertThat(campaign.Regions.Exists(r => !Campaign.CampaignMap.IsOpen(r, state, campaign))).IsTrue();
	}
}
