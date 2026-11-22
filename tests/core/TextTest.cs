using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Переклади: українські форми множини, і кожен ключ з коду (Text.Tr / Text.TrN) та з даних
/// (назви, брифінги, порадниця) є в locale/uk.po. Оновлює файли tools/locale/update_po.py.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public partial class TextTest
{
	/// <summary>По числу на кожну українську форму: 1 день, 2 дні, 5 днів.</summary>
	private static readonly int[] PluralSamples = { 1, 2, 5 };

	[TestCase]
	public void UkrainianPluralForms()
	{
		var cases = new Dictionary<int, string>
		{
			[1] = "день",
			[2] = "дні",
			[4] = "дні",
			[5] = "днів",
			[11] = "днів",
			[12] = "днів",
			[21] = "день",
			[22] = "дні",
			[25] = "днів",
			[111] = "днів",
		};
		var wrong = cases
			.Select(c => (c.Key, Expected: $"Протриматися {c.Key} {c.Value}", Actual: Text.TrN("Протриматися {0} день", "Протриматися {0} дні", c.Key)))
			.Where(c => c.Actual != c.Expected)
			.Select(c => $"{c.Key}: «{c.Actual}» замість «{c.Expected}»");
		AssertThat(string.Join("; ", wrong)).IsEmpty();
	}

	/// <summary>
	/// Кожен Text.Tr з коду є в uk.po, а кожен Text.TrN — з усіма трьома формами
	/// (без третьої Godot узяв би англійське правило: «5 дні» замість «5 днів»).
	/// </summary>
	[TestCase]
	public void EveryKeyInCodeIsInUkrainianPo()
	{
		var uk = Ukrainian();
		var missing = new List<string>();
		foreach (string path in SourceFiles("res://scripts"))
		{
			// Шукаємо по всьому файлу без рядків-коментарів, а не по рядку: аргументи довгого виклику бувають на наступному рядку.
			string code = string.Join('\n', FileAccess.GetFileAsString(path).Split('\n').Where(l => !l.TrimStart().StartsWith("//", System.StringComparison.Ordinal)));
			foreach (Match call in PluralCall().Matches(code))
			{
				string one = Unescape(call.Groups[1].Value), few = Unescape(call.Groups[2].Value);
				if (PluralSamples.Any(n => uk.GetPluralMessage(one, few, n).ToString() == ""))
					missing.Add($"{path}: множина «{one}»");
			}
			foreach (Match call in SingleCall().Matches(code))
			{
				string key = Unescape(call.Groups[1].Value);
				if (uk.GetMessage(key).ToString() == "")
					missing.Add($"{path}: «{key}»");
			}
		}
		AssertThat(string.Join("\n", missing.Distinct())).IsEmpty();
	}

	/// <summary>Тексти з даних (назви будівель, воїнів, регіонів, брифінги, порадниця, імена чайок) теж є в uk.po.</summary>
	[TestCase]
	public void EveryDataTextIsInUkrainianPo()
	{
		var uk = Ukrainian();
		var balance = EconomyBalance.Load();
		var campaign = CampaignDef.Load();
		var advisor = UI.AdvisorDef.Load();
		var texts = balance.Buildings.SelectMany(b => b.Levels).Select(l => l.Name)
			.Concat(balance.Military.Units.Values.Select(u => u.Name))
			.Concat(balance.Categories.Select(c => c.Name))
			.Concat(balance.Military.ChaikaNames)
			.Concat(campaign.Regions.SelectMany(r => new[] { r.Name, r.Year, r.Briefing, r.Outro, r.Defeat }))
			.Concat(new[] { campaign.Epilogue.Heading, campaign.Epilogue.Text, campaign.Epilogue.Farewell })
			.Concat(advisor.Missions.Values.SelectMany(steps => steps).Select(s => s.Text))
			.Concat(advisor.Tips.Select(t => t.Text))
			.Append(advisor.Name);
		var missing = texts.Where(t => t != "" && uk.GetMessage(t).ToString() == "").Distinct();
		AssertThat(string.Join("\n", missing)).IsEmpty();
	}

	/// <summary>
	/// Ім'я чайки в стані гри — українське, а показується мовою гравця: англійською — транслітерація, номер після
	/// імені («Покрова II») лишається як є.
	/// </summary>
	[TestCase]
	public void ChaikaNameIsShownInPlayersLanguage()
	{
		string was = TranslationServer.GetLocale();
		try
		{
			TranslationServer.SetLocale("en");
			AssertThat(Military.Battlefield.ShipTitle("Святий Миколай")).IsEqual("Sviatyi Mykolai");
			AssertThat(Military.Battlefield.ShipTitle("Покрова II")).IsEqual("Pokrova II");
			TranslationServer.SetLocale("uk");
			AssertThat(Military.Battlefield.ShipTitle("Покрова II")).IsEqual("Покрова II");
		}
		finally
		{
			TranslationServer.SetLocale(was);
		}
	}

	/// <summary>
	/// Кожен ключ має англійський переклад з тими самими підстановками ({0}, {1:0}…): мова гри — як у системі,
	/// а хто не українською, бачить англійську. Новий рядок без перекладу показався б англомовному гравцеві українською.
	/// </summary>
	[TestCase]
	public void EveryKeyHasEnglishTranslation()
	{
		var uk = Ukrainian();
		var en = TranslationServer.FindTranslations("en", true).FirstOrDefault()
			?? throw new System.InvalidOperationException("Немає перекладу en (locale/en.po у project.godot)");
		var problems = new List<string>();
		foreach (string key in uk.GetMessageList().Where(k => k != ""))
		{
			string english = en.GetMessage(key).ToString();
			if (english == "")
				problems.Add($"немає англійською: {key}");
			else if (!Placeholders(key).SetEquals(Placeholders(english)))
				problems.Add($"інші підстановки: {key} → {english}");
		}
		AssertThat(string.Join("\n", problems.Take(20))).IsEmpty();
	}

	private static HashSet<string> Placeholders(string text) => Placeholder().Matches(text).Select(m => m.Value).ToHashSet();

	[GeneratedRegex(@"\{\d+(?::[^}]*)?\}")]
	private static partial Regex Placeholder();

	private static Translation Ukrainian() =>
		TranslationServer.FindTranslations("uk", true).FirstOrDefault() ?? throw new System.InvalidOperationException("Немає перекладу uk (locale/uk.po у project.godot)");

	private static string Unescape(string literal) =>
		Regex.Replace(literal, @"\\(.)", m => m.Groups[1].Value switch { "n" => "\n", "t" => "\t", var c => c });

	private static IEnumerable<string> SourceFiles(string folder)
	{
		using var dir = DirAccess.Open(folder);
		foreach (string file in dir.GetFiles().Where(f => f.EndsWith(".cs", System.StringComparison.Ordinal)))
			yield return $"{folder}/{file}";
		foreach (string sub in dir.GetDirectories())
		{
			foreach (string file in SourceFiles($"{folder}/{sub}"))
				yield return file;
		}
	}

	[GeneratedRegex(@"\bText\.TrN\(\s*""((?:[^""\\]|\\.)*)""\s*,\s*""((?:[^""\\]|\\.)*)""")]
	private static partial Regex PluralCall();

	[GeneratedRegex(@"\bText\.Tr\(\s*""((?:[^""\\]|\\.)*)""")]
	private static partial Regex SingleCall();
}
