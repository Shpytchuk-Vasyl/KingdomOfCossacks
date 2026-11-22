using System;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Розділи панелі будівлі: робота й рецепти, склад, настрій, місто, наука, покращення, будова, споруда.
/// </summary>
public partial class BuildingPanel
{
	private string WorkSignature() =>
		$"{string.Join(",", _building.Assigned.Select(w => _building.WorkerProduction(w)?.OutputName))}|{_building.Assigned.Count}/{_building.MaxAssigned}|{_building.ChoiceIndex}|{_building.Warning}{_building.WarningDetail}|{_building.Residents.Count}|"
		+ $"{_building.Townettes.Count}|{_colony.Battlefield.CountHomed(_building)}|{_colony.Townies.Count(t => t.IsFree)}";

	private void BuildWork(VBoxContainer body)
	{
		var level = _building.LevelDef;
		if (level.Workers > 0)
		{
			var row = Widgets.Row(8);
			row.MouseFilter = MouseFilterEnum.Pass;
			body.AddChild(row);
			row.AddChild(Icons.Make("townies", 30, WorkerColor));
			row.AddChild(Widgets.Segments(_building.Assigned.Count, level.Workers, WorkerColor));
			var minus = SmallButton("−", () => _colony.RemoveWorker(_building));
			minus.Disabled = _building.Assigned.Count == 0;
			row.AddChild(minus);
			var plus = SmallButton("+", () => _colony.AddWorker(_building));
			plus.Disabled = _building.Assigned.Count >= level.Workers || !_colony.Townies.Any(t => t.IsFree);
			row.AddChild(plus);
			if (level.Productions.Count > 1 && !_building.Def.IsChoice)
				body.AddChild(WhoMakesWhat(level));

			string state = _building.Assigned.Count == 0 ? Text.Tr("Ніхто не працює — додайте працівника (+)")
				: _building.WarningText is { } warning ? Text.Tr("Стоїть: {0}", warning)
				: Text.Tr("Працює");
			if (_building.Assigned.Count < level.Workers && _colony.Townies.All(t => !t.IsFree))
				state += " · " + Text.Tr("Вільних жителів немає — збудуйте хату");
			body.AddChild(Note(state, _building.Assigned.Count == 0 || _building.Warning != BuildingWarning.None));
		}

		var productions = level.Productions;
		if (_building.Def.IsChoice && productions.Count > 1)
		{
			body.AddChild(new Label { Text = Text.Tr("Що робити:") });
			var choices = Widgets.Row(6);
			choices.MouseFilter = MouseFilterEnum.Pass;
			body.AddChild(choices);
			for (int i = 0; i < productions.Count; i++)
			{
				int index = i;
				var production = productions[i];
				string icon = production.IsUnit ? Icons.IdOfUnit(production.Unit!) : Icons.IdOf(production.OutputType);
				var button = Widgets.IconButton(icon, production.OutputName, () => _colony.SetChoice(_building, index));
				if (i == _building.ChoiceIndex % productions.Count)
					button.Modulate = Widgets.Gold;
				else
					button.Modulate = new Color(1, 1, 1, 0.6f);
				choices.AddChild(button);
			}
		}

		if (level.Housing > 0)
		{
			var residents = Widgets.Row(8);
			body.AddChild(residents);
			residents.AddChild(Icons.Make("townies", 30, ResidentColor));
			residents.AddChild(Widgets.Segments(_building.Residents.Count, level.Housing, ResidentColor));
			residents.AddChild(new Label { Text = Text.Tr("мешканців {0} з {1}", _building.Residents.Count, level.Housing) });
			body.AddChild(Note(Text.Tr("Господинь {0}: носять їжу й воду в хату. Хата сама заселяється", _building.Townettes.Count), false));
		}

		if (level.Garrison > 0)
		{
			var garrison = Widgets.Row(8);
			body.AddChild(garrison);
			string unit = productions.FirstOrDefault(p => p.IsUnit)?.Unit ?? UnitIds.Cossack;
			garrison.AddChild(Icons.Make(Icons.IdOfUnit(unit), 30, SoldierColor));
			int homed = _colony.Battlefield.CountHomed(_building);
			garrison.AddChild(Widgets.Segments(homed, level.Garrison, SoldierColor));
			garrison.AddChild(new Label { Text = Text.Tr("залога {0} з {1}", homed, level.Garrison) });
			if (homed >= level.Garrison && productions.Any(p => p.IsUnit))
				body.AddChild(Note(Text.Tr("Залога повна: нових воїнів не навчають, поки хтось не піде в бій"), true));
		}
	}

	/// <summary>
	/// Як у референсі на фермі: картка на кожне робоче місце — що робить саме цей працівник
	/// (зерно чи м'ясо); порожні місця тьмяні. Нові працівники беруть те, де людей менше.
	/// </summary>
	private HBoxContainer WhoMakesWhat(BuildingLevelDef level)
	{
		var row = Widgets.Row(4);
		row.AddChild(new Label { Text = Text.Tr("Хто що робить:"), VerticalAlignment = VerticalAlignment.Center });
		foreach (var worker in _building.Assigned)
		{
			var production = _building.WorkerProduction(worker);
			row.AddChild(production is null
				? Widgets.Card("townies", WorkerColor, "…")
				: Widgets.Card(Icons.IdOf(production.OutputType), ResourceInfo.DisplayColor(production.OutputType), production.OutputName));
		}
		for (int i = _building.Assigned.Count; i < level.Workers; i++)
		{
			var empty = Widgets.Card("townies", new Color(0.4f, 0.4f, 0.4f), Text.Tr("вільно"));
			empty.Modulate = new Color(1, 1, 1, 0.45f);
			row.AddChild(empty);
		}
		return row;
	}

	private string RecipeSignature() =>
		string.Join(",", _building.LevelDef.Productions.SelectMany(p => p.InputCosts).Select(kv => _colony.Stock.Get(kv.Key) >= kv.Value ? "1" : "0"));

	private void BuildRecipe(VBoxContainer body)
	{
		foreach (var row in Recipes.Rows(_building.Def, _building.LevelDef, _colony.Balance.Military, _colony.Stock))
			body.AddChild(row);
		if (_building.LevelDef.Productions.Any(p => p.InputCosts.Any(kv => _colony.Stock.Get(kv.Key) < kv.Value)))
			body.AddChild(Note(Text.Tr("Червоне — цього на складі менше, ніж треба на один раз"), true));
	}

	private string StorageSignature() => StockView.Signature(_colony.Stock);

	/// <summary>Склад — та сама сторінка, що в книзі міста; панель і так прокручується, тож без власної прокрутки.</summary>
	private void BuildStorage(VBoxContainer body)
	{
		var page = StockPage.Create();
		body.AddChild(page);
		page.Show(_colony.Stock, _colony.Balance, scroll: false);
	}

	private string KeptSignature() =>
		$"{_building.Goods.Get(_building.Def.KeptResource!.Value)}|{_building.Goods.Cap}|{_colony.HorseFeedDays()}|{_colony.HasWaterFor(_building)}";

	/// <summary>Стайня: скільки коней з місткості, чи є криниця поруч і на скільки днів зерна.</summary>
	private void BuildKept(VBoxContainer body)
	{
		var kept = _building.Def.KeptResource!.Value;
		int have = _building.Goods.Get(kept), cap = _building.Goods.Cap;
		var row = Widgets.Row(8);
		body.AddChild(row);
		var color = ResourceInfo.DisplayColor(kept).Lightened(0.3f);
		row.AddChild(Icons.Make(Icons.IdOf(kept), 30, color));
		row.AddChild(Widgets.Segments(have, cap, color));
		row.AddChild(new Label { Text = Text.Tr("коней {0} з {1}", have, cap) });
		bool water = _colony.HasWaterFor(_building);
		int days = _colony.HorseFeedDays();
		body.AddChild(Note(water ? Text.Tr("Криниця поруч є") : Text.Tr("Немає криниці поруч — коні без води тікають"), !water));
		if (have > 0)
			body.AddChild(Note(days == 0 ? Text.Tr("Зерна немає — голодні коні тікають")
				: days > 99 ? Text.Tr("Зерна досить") : Text.TrN("Зерна на {0} день", "Зерна на {0} дні", days), days == 0));
		body.AddChild(Note(Text.Tr("Конюхи ловлять диких коней у полі; коня можна й купити в купця"), false));
	}

	/// <summary>Настрій у Ратуші — та сама сторінка, що в книзі міста.</summary>
	private void BuildMood(VBoxContainer body)
	{
		var page = MoodPage.Create();
		body.AddChild(page);
		page.Show(_colony);
	}

	private string TownSignature()
	{
		var townies = _colony.Townies;
		return $"{townies.Count}|{townies.Count(t => t.IsFree)}|{townies.Count(t => t.Home is null)}|{townies.Count(t => t.IsStriking)}|"
			+ $"{Mathf.RoundToInt(_colony.Happiness)}|{_colony.Battlefield.Units.Count}|{_colony.Captures}";
	}

	/// <summary>Люди міста плитками, як товари на складі: жителі, господині, без роботи й хати, бунт, військо.</summary>
	private void BuildTown(VBoxContainer body)
	{
		var townies = _colony.Townies;
		// Разом із десантом на борту чайок.
		var units = _colony.Battlefield.AllUnits.Where(u => u.Team == _colony.Team).ToList();
		var tiles = new HFlowContainer();
		tiles.AddThemeConstantOverride("h_separation", 6);
		tiles.AddThemeConstantOverride("v_separation", 6);
		body.AddChild(tiles);
		void Tile(string name, string icon, Color color, int amount, bool warning = false)
		{
			var tile = StockTile.Create();
			tiles.AddChild(tile);
			tile.ShowCount(name, icon, color, amount, warning);
		}
		Tile(Text.Tr("жителі"), "townies", ResidentColor, townies.Count);
		Tile(Text.Tr("господині"), "house", ResidentColor, _colony.Townettes.Count);
		Tile(Text.Tr("без роботи"), "sleep", WorkerColor, townies.Count(t => t.IsFree));
		int homeless = townies.Count(t => t.Home is null);
		Tile(Text.Tr("без хати"), "house", Muted, homeless, homeless > 0);
		int striking = townies.Count(t => t.IsStriking);
		Tile(Text.Tr("бунтують"), "strike", Muted, striking, striking > 0);
		// Чайка — транспорт, а не воїн: лічиться окремо.
		Tile(Text.Tr("воїни"), "battle", SoldierColor, units.Count(u => u.IsWarrior));
		Tile(Text.Tr("кобзарі"), "kobzar", SoldierColor, units.Count(u => u.Role == UnitRole.Kobzar));
		Tile(Text.Tr("чайки"), Icons.IdOfUnit(UnitIds.Chaika), SoldierColor, units.Count(u => u.IsNaval));
		Tile(Text.Tr("захоплено"), "crown", Widgets.Gold, _colony.Captures);
	}

	/// <summary>
	/// Як у референсі в школі: рівень науки, смужка до наступного (очки / скільки треба) і що він відкриє.
	/// Рівень n коштує n × research_points_per_level очок, з research_cost_max_level — не дорожче (EconomyBalance.ResearchCost);
	/// межа — max_research_level
	/// і межа кампанії (Colony.ResearchCap).
	/// </summary>
	private void BuildResearch(VBoxContainer body)
	{
		int level = _colony.ResearchLevel;
		bool capped = level >= _colony.ResearchCap;
		body.AddChild(new Label
		{
			Text = capped ? Text.Tr("Рівень науки {0}", level) : Text.Tr("Рівень науки {0} → {1}", level, level + 1),
			HorizontalAlignment = HorizontalAlignment.Center,
		});
		var row = Widgets.Row(8);
		body.AddChild(row);
		row.AddChild(Icons.Make("research", 30, Recipes.ResearchColor));
		if (capped)
		{
			row.AddChild(Widgets.Bar(1f, Recipes.ResearchColor, 240, 18));
			body.AddChild(Note(level >= _colony.Balance.MaxResearchLevel
				? Text.Tr("Наука на найвищому рівні — відкрито все")
				: Text.Tr("Більше науки в цій місії не відкрити: межа — рівень {0}. Вона росте з кожним звільненим регіоном", level), false));
			return;
		}

		int points = _colony.ResearchPoints, need = _colony.PointsForNextLevel;
		row.AddChild(Widgets.Bar(need > 0 ? (float)points / need : 0f, Recipes.ResearchColor, 240, 18));
		row.AddChild(new Label { Text = $"{points} / {need}" });
		var unlocks = _colony.Balance.Buildings
			.SelectMany(b => b.Levels)
			.Where(l => l.Research == level + 1)
			.Select(l => l.Name)
			.ToList();
		if (unlocks.Count > 0)
			body.AddChild(Note(Text.Tr("Рівень {0} відкриє: {1}", level + 1, string.Join(", ", unlocks)), false));
	}

	/// <summary>Покращити не можна (наука, остання ступінь, будова триває); матеріалів може й бракувати — донесуть потім.</summary>
	private bool UpgradeBlocked(out string reason)
	{
		reason = "";
		return _building.NextLevel is null || !_colony.CanUpgrade(_building, out reason);
	}

	private string UpgradeSignature()
	{
		_colony.CanUpgrade(_building, out string reason);
		// Лише поки бракує: «1/6» міняється, а «6» стоїть, хоч на складі й прибуває.
		var costs = _building.NextLevel?.Costs.Select(kv => Math.Min(_colony.Stock.Get(kv.Key), kv.Value)) ?? Enumerable.Empty<int>();
		return $"{reason}|{string.Join(",", costs)}";
	}

	private void BuildUpgrade(VBoxContainer body)
	{
		var next = _building.NextLevel!;
		var heading = Widgets.Row(8);
		body.AddChild(heading);
		heading.AddChild(new Label { Text = Text.Tr("Наступний рівень: {0}", next.Name) });
		heading.AddChild(Widgets.Stars(_building.Level + 1, _building.Def.Levels.Count));
		foreach (var row in Recipes.Rows(_building.Def, next, _colony.Balance.Military))
			body.AddChild(row);

		var cost = Widgets.Row(4);
		body.AddChild(cost);
		cost.AddChild(new Label { Text = Text.Tr("Ціна:"), VerticalAlignment = VerticalAlignment.Center });
		foreach (var (resource, amount) in next.Costs)
			cost.AddChild(Widgets.CostCard(resource, amount, _colony.Stock.Get(resource)));

		// Чого бракує, видно на картках ціни («1/6» червоним) — окремо пишемо лише інші причини (наука).
		// Матеріали не заважають: як у референсі, їх донесуть під час будівництва.
		bool blocked = UpgradeBlocked(out string reason);
		if (blocked)
			body.AddChild(Note(reason, true));
		var button = new Button { Text = Text.Tr("Покращити до «{0}»", next.Name), Disabled = blocked, CustomMinimumSize = new Vector2(0, Widgets.ButtonSize), FocusMode = FocusModeEnum.None };
		button.Pressed += () => _colony.Upgrade(_building);
		body.AddChild(button);
		body.AddChild(Note(Text.Tr("Покращення — це знову будівництво: працівники на цей час звільняються"), false));
	}

	private void BuildConstruction(VBoxContainer body)
	{
		var row = Widgets.Row(8);
		body.AddChild(row);
		row.AddChild(Icons.Make("build", 30, Widgets.Gold));
		row.AddChild(Widgets.Bar(_building.Progress, WorkerColor, 250, 18));
		row.AddChild(new Label { Text = $"{Mathf.RoundToInt(_building.Progress * 100)}%" });
		if (_building.TotalMaterials > 0)
			body.AddChild(new Label { Text = Text.Tr("Матеріали на майданчику: {0} з {1}", _building.DeliveredMaterials, _building.TotalMaterials) });

		var builders = Widgets.Row(8);
		builders.MouseFilter = MouseFilterEnum.Pass;
		body.AddChild(builders);
		builders.AddChild(Icons.Make("townies", 30, WorkerColor));
		builders.AddChild(Widgets.Segments(_building.Assigned.Count, _building.MaxAssigned, WorkerColor));
		builders.AddChild(SmallButton("−", () => _colony.RemoveWorker(_building)));
		builders.AddChild(SmallButton("+", () => _colony.AddWorker(_building)));
		if (_building.Assigned.Count == 0)
			body.AddChild(Note(Text.Tr("Будівельників немає: усі жителі зайняті. Зніміть когось із іншої роботи"), true));
		else
			body.AddChild(Note(Text.Tr("Будівельники носять матеріали зі складу, потім будують"), false));
	}

	private void BuildStructure(VBoxContainer body)
	{
		var level = _building.LevelDef;
		var row = Widgets.Row(8);
		body.AddChild(row);
		row.AddChild(Icons.Make("fortification", 30));
		row.AddChild(Widgets.Bar(_building.StructureHp / Math.Max(1f, level.StructureHp), WorkerColor, 220, 18));
		row.AddChild(new Label { Text = Text.Tr("{0} з {1:0}", Mathf.CeilToInt(_building.StructureHp), level.StructureHp) });
		foreach (string fact in Recipes.Facts(_building.Def, level))
			body.AddChild(Note(fact, false));
		if (_building.Faction != _colony.Team)
			body.AddChild(Note(Text.Tr("Коронна споруда. Її руйнують гармаші: пошліть загін на будівлю за нею"), false));
	}
}
