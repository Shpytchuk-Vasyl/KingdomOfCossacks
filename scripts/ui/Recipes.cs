using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// «Що будівля робить» картками, як у референсі: «2 хліби = 4 борошна + 1 дерево + вода».
/// Для будівель без виробництва — короткі рядки (житло, склад, залога, вежа).
/// </summary>
public static class Recipes
{
	private static readonly Color WaterColor = new(0.3f, 0.55f, 0.95f);
	private static readonly Color UnitColor = new(0.35f, 0.4f, 0.75f);
	public static readonly Color ResearchColor = new(0.55f, 0.45f, 0.8f);

	/// <summary>Рядки рецептів рівня. stock — підсвітити червоним складники, яких на складі менше, ніж треба.</summary>
	public static List<Control> Rows(BuildingDef def, BuildingLevelDef level, MilitaryDef military, Stockpile? stock = null)
	{
		var rows = new List<Control>();
		foreach (var production in level.Productions)
		{
			var row = Widgets.Row();
			row.AddChild(OutputCard(production, military));
			row.AddChild(Widgets.Sign("="));
			bool first = true;
			foreach (var (resource, amount) in production.InputCosts)
			{
				if (!first)
					row.AddChild(Widgets.Sign("+"));
				first = false;
				row.AddChild(Widgets.ResourceCard(resource, amount, stock is not null && stock.Get(resource) < amount));
			}
			if (production.NeedsWater)
			{
				if (!first)
					row.AddChild(Widgets.Sign("+"));
				first = false;
				row.AddChild(Widgets.Card("water", WaterColor, Text.Tr("вода")));
			}
			if (first)
				row.AddChild(Widgets.Sign(SourceText(production)));
			rows.Add(row);
		}

		foreach (string line in UnitFacts(level, military).Concat(Facts(def, level)))
		{
			var label = new Label { Text = line, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(260, 0) };
			label.AddThemeFontSizeOverride("font_size", 16);
			rows.Add(label);
		}
		return rows;
	}

	/// <summary>
	/// Коротко для картки будівництва: «Дає:» і картки результатів, а якщо будівля нічого не виробляє —
	/// перший рядок про неї (житло, склад, вода…). Повні рецепти — у довіднику.
	/// </summary>
	public static Control Summary(BuildingDef def, BuildingLevelDef level, MilitaryDef military, float width)
	{
		if (level.Productions.Count == 0)
		{
			var fact = new Label
			{
				Text = Facts(def, level).FirstOrDefault() ?? "",
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				HorizontalAlignment = HorizontalAlignment.Center,
				CustomMinimumSize = new Vector2(width, 0),
			};
			fact.AddThemeFontSizeOverride("font_size", 15);
			return fact;
		}

		var row = Widgets.Row(4);
		row.Alignment = BoxContainer.AlignmentMode.Center;
		row.AddChild(new Label { Text = Text.Tr("Дає:"), VerticalAlignment = VerticalAlignment.Center });
		foreach (var production in level.Productions)
			row.AddChild(OutputCard(production, military));
		return row;
	}

	private static PanelContainer OutputCard(ProductionDef production, MilitaryDef military)
	{
		if (production.IsUnit)
			return Widgets.Card(Icons.IdOfUnit(production.Unit!), UnitColor, military.Units[production.Unit!].Name);
		if (production.IsResearch)
			return Widgets.Card("research", ResearchColor, Text.Tr("{0} науки", production.Amount));
		return Widgets.ResourceCard(production.OutputType, production.Amount);
	}

	/// <summary>Звідки береться результат, якщо складників немає.</summary>
	private static string SourceText(ProductionDef production) =>
		production.FromForest ? Text.Tr("ліс поруч")
		: production.FromField ? Text.Tr("своє поле")
		: production.FromWild ? Text.Tr("ловля в полі, шанс {0:0} % на день", production.ChancePerDay * 100)
		: Text.Tr("праця");

	/// <summary>Що вміють воїни, яких навчає рівень: кобзар підсилює своїх довкола себе — цифри з economy.json.</summary>
	private static IEnumerable<string> UnitFacts(BuildingLevelDef level, MilitaryDef military)
	{
		if (level.Productions.Any(p => p.Unit == UnitIds.Kobzar) && military.Units.TryGetValue(UnitIds.Kobzar, out var kobzar))
			yield return Text.Tr("Кобзар підсилює своїх воїнів довкола себе (до {0:0} м): +{1:0} % до удару й +{2:0} % до здоров'я",
				kobzar.Range, military.KobzarDamageBonus * 100, military.KobzarHealthBonus * 100);
	}

	/// <summary>Що ще дає рівень, коротко й без цифр, яких гравцеві не треба.</summary>
	public static IEnumerable<string> Facts(BuildingDef def, BuildingLevelDef level)
	{
		if (def.IsWell)
		{
			string users = string.Join(", ", def.WaterUsers.Select(b => b.Name));
			yield return level.Drink > 0
				? Text.Tr("Воду беруть: {0}. Пиття: +{1:0} до настрою", users, level.Drink)
				: Text.Tr("Воду беруть: {0}. Без криниці поруч хат настрій падає", users);
		}
		if (def.IsMarket)
			yield return Text.Tr("Торгувати можна будь-коли, не чекаючи купця");
		if (def.Id == BuildingIds.GuildHall)
			yield return Text.Tr("Серце міста й склад. Вищий рівень — більше будівель");
		if (level.TradeVolume > 1f)
			yield return Text.Tr("Купець привозить і купує в {0:0.#} раза більше", level.TradeVolume);
		if (level.MeadChance > 0f)
			yield return Text.Tr("Повна корчма (усі кобзарі вдома, усі працівники на місці) з шансом {0:0} % на день варить {1} меду", level.MeadChance * 100, level.MeadAmount);
		if (level.Housing > 0)
			yield return Text.TrN("Житло: {0} працівник", "Житло: {0} працівники", level.Housing) + " " + Text.TrN("і {0} господиня, що носить їжу й воду", "і {0} господині, що носять їжу й воду", level.Townettes);
		if (level.Meals.Count > 0)
			yield return Text.Tr("Їдять: ") + string.Join(", ", level.Meals.Select(m => Text.Tr("{0} ({1:+0;-0;0} до настрою)", ResourceInfo.DisplayName(m.FoodType).ToLowerInvariant(), m.Happiness)));
		if (def.KeptResource is { } kept)
			yield return kept == ResourceType.Horse
				? Text.Tr("Місця на {0} коней; інші склади коней не беруть. Щодня кожному коневі — зерно й криниця поруч, інакше кінь може втекти", level.StorageBonus)
				: Text.Tr("Склад лише для одного товару: {0}", level.StorageBonus);
		else if (level.StorageBonus > 0)
			yield return Text.Tr("+{0} до місткості складу", level.StorageBonus);
		if (level.Garrison > 0)
			yield return Text.Tr("Залога: до {0} воїнів", level.Garrison);
		if (level.Tower is { } tower)
			yield return Text.Tr("Сама стріляє по ворогах на {0:0} м", tower.Range);
		if (level.Gate)
			yield return Text.Tr("Пропускає своїх, зупиняє чужих");
		else if (level.Blocking)
			yield return Text.Tr("Перекриває прохід усім");
		if (level.StructureHp > 0)
			yield return Text.Tr("Міцність {0:0}", level.StructureHp);
	}
}
