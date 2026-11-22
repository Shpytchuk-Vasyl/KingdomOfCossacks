using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Battle;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Напад і захист: кого послати на ціль (пішки й чайками), склад десанту чайок.
/// </summary>
public partial class BuildingPanel
{
	private string SendSignature()
	{
		var battlefield = _colony.Battlefield;
		string available = string.Join(",", UnitIds.Ours.Select(id => battlefield.Available(_colony.Team, id).Count()));
		string chaikas = string.Join(",", FreeChaikas().Select(c => $"{c.ShipName}:{c.Passengers.Count}:{c.Passengers.Count(u => u.IsAboard)}:{_keepChaikas.Contains(c)}"));
		string fight = battlefield.FightAt(_building) is { } f ? $"{f.All.Count()}|{Mathf.RoundToInt(f.SiegeProgress * 20)}" : "";
		return $"{available}|{string.Join(",", _send.Values)}|{chaikas}|{fight}";
	}

	/// <summary>Вільні чайки (не в поході й не в бою) за ім'ям — кожна окремим рядком.</summary>
	private List<Unit> FreeChaikas() =>
		_colony.Battlefield.Available(_colony.Team, UnitIds.Chaika)
			.OrderBy(c => c.ShipName, StringComparer.Ordinal)
			.Take(_colony.Balance.Military.MaxPerAttack)
			.ToList();

	private void BuildSend(VBoxContainer body)
	{
		var battlefield = _colony.Battlefield;
		bool enemy = _building.Faction != _colony.Team;
		int maxSend = _colony.MaxPerAttack;

		if (battlefield.FightAt(_building) is { } fight)
		{
			int ours = fight.All.Count(u => u.Team == _colony.Team);
			int theirs = fight.All.Count(u => u.Team != _colony.Team);
			body.AddChild(Note(Text.Tr("Іде бій: наших {0}, коронних {1}", ours, theirs)
				+ (fight.SiegeProgress > 0 ? Text.Tr(" · облога {0}%", Mathf.RoundToInt(fight.SiegeProgress * 100)) : ""), false));
		}
		else if (enemy)
		{
			float radius = _colony.Balance.Military.DefenseRadius;
			int defenders = battlefield.Units.Count(u => u.Team == Team.Royals && u.Fight is null
				&& u.Home is not null && u.Home.GlobalPosition.DistanceTo(_building.GlobalPosition) <= radius);
			// Сполох: порожню будівлю біля застави облогою не взяти — на збройний загін застава наймає воїнів.
			int guards = defenders > 0 ? 0 : _colony.RoyalAi.AlarmGuards(_building);
			body.AddChild(Note(defenders > 0
				? Text.Tr("Захисників поруч: {0}. Без захисників будівлю беруть облогою; кобзарі — словом", defenders)
				: guards > 0
				? Text.Tr("Захисників немає, але застава поруч б'є на сполох: на збройний загін найме воїнів ({0}). Самі кобзарі беруть словом без бою", guards)
				: Text.Tr("Захисників немає — будівлю можна взяти облогою або переконати кобзарями"), false));
		}

		// Воїни — без тих, хто сидить на чайках (вони йдуть разом зі своєю чайкою).
		int total = 0;
		var grid = new GridContainer { Columns = 4 };
		grid.AddThemeConstantOverride("h_separation", 8);
		grid.AddThemeConstantOverride("v_separation", 4);
		body.AddChild(grid);
		foreach (string id in UnitIds.Ours)
		{
			if (id == UnitIds.Chaika)
				continue;
			int free = Math.Min(maxSend, battlefield.Available(_colony.Team, id).Count());
			int count = Math.Clamp(_send.TryGetValue(id, out int chosen) ? chosen : free, 0, free);
			_send[id] = count;
			total += count;
			if (free == 0)
				continue;
			string unit = id;
			grid.AddChild(Icons.Make(Icons.IdOfUnit(id), 30, SoldierColor));
			grid.AddChild(new Label { Text = Text.Tr("{0}: {1} з {2}", _colony.Balance.Military.Units[id].Name, count, free), CustomMinimumSize = new Vector2(170, 0) });
			grid.AddChild(SmallButton("−", () => Adjust(unit, -1)));
			grid.AddChild(SmallButton("+", () => Adjust(unit, 1)));
		}

		// Кожна чайка — свій рядок: «Чайка «Покрова»: 1 з 1» і хто на ній сидить.
		var chaikas = FreeChaikas();
		_keepChaikas.RemoveWhere(c => !chaikas.Contains(c));
		foreach (var chaika in chaikas)
		{
			bool going = !_keepChaikas.Contains(chaika);
			if (going)
				total++;
			var boat = chaika;
			grid.AddChild(Icons.Make(Icons.IdOfUnit(UnitIds.Chaika), 30, SoldierColor));
			var text = new VBoxContainer { CustomMinimumSize = new Vector2(170, 0), MouseFilter = MouseFilterEnum.Ignore };
			text.AddThemeConstantOverride("separation", 0);
			text.AddChild(new Label { Text = Text.Tr("Чайка «{0}»: {1} з 1", Military.Battlefield.ShipTitle(chaika), going ? 1 : 0) });
			var crew = new Label { Text = CrewText(chaika), AutowrapMode = TextServer.AutowrapMode.WordSmart };
			crew.AddThemeFontSizeOverride("font_size", 14);
			crew.AddThemeColorOverride("font_color", Muted);
			text.AddChild(crew);
			grid.AddChild(text);
			var minus = SmallButton("−", () => ToggleChaika(boat, false));
			minus.Disabled = !going;
			grid.AddChild(minus);
			var plus = SmallButton("+", () => ToggleChaika(boat, true));
			plus.Disabled = going;
			grid.AddChild(plus);
		}

		if (total == 0 && UnitIds.Ours.All(id => !battlefield.Available(_colony.Team, id).Any()))
			body.AddChild(Note(Text.Tr("Вільних воїнів немає. Навчіть козаків у Таборі або кобзарів у Корчмі"), true));
		if (chaikas.Count > 0)
			body.AddChild(Note(Text.Tr("Чайка везе тих, хто на ній сидить, і висаджує біля цілі. Посадити — торкніться чайки"), false));

		var send = new Button
		{
			Text = enemy ? Text.Tr("Атакувати") : Text.Tr("Захистити"),
			Disabled = total == 0,
			CustomMinimumSize = new Vector2(0, Widgets.ButtonSize),
			FocusMode = FocusModeEnum.None,
		};
		send.Pressed += () =>
		{
			var counts = _send.Where(kv => kv.Key != UnitIds.Chaika).Select(kv => (kv.Key, kv.Value)).ToList();
			var going = FreeChaikas().Where(c => !_keepChaikas.Contains(c)).ToList();
			if (battlefield.Dispatch(_building, _colony.Team, counts, going))
				_close();
		};
		body.AddChild(send);
	}

	/// <summary>Хто на чайці: «на борту: Козак 2, Гармаш 1», «сідають: 1» або «порожня — лише стріляє».</summary>
	private string CrewText(Unit chaika)
	{
		if (chaika.Passengers.Count == 0)
			return Text.Tr("порожня — лише стріляє");
		var units = _colony.Balance.Military.Units;
		string aboard = string.Join(", ", chaika.Passengers.Where(u => u.IsAboard).GroupBy(u => u.Stats.TypeId)
			.Select(g => $"{units[g.Key].Name} {g.Count()}"));
		int walking = chaika.Passengers.Count(u => !u.IsAboard);
		string text = aboard == "" ? "" : Text.Tr("на борту: {0}", aboard);
		if (walking > 0)
			text += (text == "" ? "" : "; ") + Text.Tr("ще йдуть сідати: {0} (підуть пішки)", walking);
		return text;
	}

	private void ToggleChaika(Unit chaika, bool going)
	{
		if (going)
			_keepChaikas.Remove(chaika);
		else
			_keepChaikas.Add(chaika);
		Callable.From(() => Rebuild()).CallDeferred();
	}

	private void Adjust(string unit, int step)
	{
		_send[unit] = Math.Max(0, _send.GetValueOrDefault(unit) + step);
		// Не посеред обробки натиску: кнопка, що його надіслала, зараз зникне разом зі сторінкою.
		Callable.From(() => Rebuild()).CallDeferred();
	}
}
