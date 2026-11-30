using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Visual;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Що не йде в збірку (exclude_filter у export_presets.cfg): сцени й дані для розробки та файли моделей, яких гра не бере.
/// Фільтр не має зачепити жодного файлу, потрібного грі: інакше на телефоні модель чи сцена мовчки зникне.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class ExportTest
{
	private const string PresetsPath = "res://export_presets.cfg";

	/// <summary>
	/// Сцени й дані лише для розробки (кнопки меню з game/debug/menu_tools), схеми JSON і плагіни редактора — у збірку
	/// не йдуть.
	/// </summary>
	private static readonly string[] DebugOnly =
	{
		"res://scenes/battle_prototype.tscn",
		"res://scenes/units/target.tscn",
		"res://scenes/model_showcase.tscn",
		"res://scenes/model_gallery.tscn",
		Debug.TestMapsDef.DefaultPath,
		"res://data/balance/economy.schema.json",
		"res://.vscode/settings.json",
		"res://addons/android_export/manifest_export.gd",
	};

	[TestCase]
	public void DebugContentIsExcludedButGameContentIsNot()
	{
		var presets = new ConfigFile();
		AssertThat(presets.Load(PresetsPath)).IsEqual(Error.Ok);
		var sections = presets.GetSections().Where(s => s.StartsWith("preset.", System.StringComparison.Ordinal) && !s.EndsWith(".options", System.StringComparison.Ordinal)).ToList();
		AssertThat(sections).IsNotEmpty();

		var needed = GameFiles();
		// Дані гри: фільтр схем (*.schema.json) не має зачепити самих даних.
		needed.UnionWith(Net.NetBuild.DataFiles());
		var problems = new List<string>();
		foreach (string section in sections)
		{
			string preset = presets.GetValue(section, "name").AsString();
			var filters = presets.GetValue(section, "exclude_filter").AsString().Split(',').Select(f => f.Trim()).Where(f => f.Length > 0).ToList();
			// Як у Godot: фільтр порівнюється зі шляхом і з res:// і без нього.
			bool IsExcluded(string path) => filters.Any(f => path.MatchN(f) || path.TrimPrefix("res://").MatchN(f));
			problems.AddRange(DebugOnly.Where(p => !IsExcluded(p)).Select(p => $"{preset}: {p} іде в збірку, а він лише для розробки"));
			problems.AddRange(needed.Where(IsExcluded).Select(p => $"{preset}: {p} потрібен грі, але виключений з експорту"));
		}
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>
	/// Одна версія для всіх платформ. Android: version/name кожного пресету дорівнює application/config/version з
	/// project.godot, а version/code у всіх один і той самий (його піднімають на кожну збірку для гравців).
	/// Windows: file_version і product_version порожні — тоді Godot сам бере application/config/version.
	/// </summary>
	[TestCase]
	public void PresetsCarryTheProjectVersion()
	{
		var presets = new ConfigFile();
		AssertThat(presets.Load(PresetsPath)).IsEqual(Error.Ok);
		string version = ProjectSettings.GetSetting("application/config/version").AsString();
		AssertThat(version).IsNotEmpty();
		var problems = new List<string>();
		var codes = new HashSet<int>();
		foreach (string section in presets.GetSections().Where(s => s.EndsWith(".options", System.StringComparison.Ordinal)))
		{
			string head = section.TrimSuffix(".options");
			string preset = presets.GetValue(head, "name").AsString();
			if (presets.GetValue(head, "platform").AsString() != "Android")
			{
				foreach (string key in new[] { "application/file_version", "application/product_version" })
				{
					string value = presets.GetValue(section, key, "").AsString();
					if (value.Length > 0)
						problems.Add($"{preset}: {key} «{value}» — лиши порожнім, і Godot візьме версію з project.godot");
				}
				continue;
			}
			string name = presets.GetValue(section, "version/name", "").AsString();
			if (name != version)
				problems.Add($"{preset}: version/name «{name}», а в project.godot «{version}»");
			codes.Add(presets.GetValue(section, "version/code", 0).AsInt32());
		}
		if (codes.Count != 1 || codes.First() < 1)
			problems.Add($"version/code має бути один для всіх пресетів і не менший за 1: {string.Join(", ", codes)}");
		AssertThat(string.Join("\n", problems)).IsEmpty();
	}

	/// <summary>
	/// Wi-Fi не обов'язковий для Google Play: рядок маніфесту дописує плагін експорту, тож плагін мусить бути ввімкнений
	/// (редактор вимикає плагін, що не завантажився, і рядок мовчки зник би), а пресет «Android» — з Gradle-збіркою:
	/// без неї Godot плагінів про маніфест не питає.
	/// </summary>
	[TestCase]
	public void AndroidManifestMakesWifiOptional()
	{
		AssertThat(ProjectSettings.GetSetting("editor_plugins/enabled").AsStringArray()).Contains("res://addons/android_export/plugin.cfg");
		AssertThat(FileAccess.GetFileAsString("res://addons/android_export/manifest_export.gd"))
			.Contains("android:name=\"android.hardware.wifi\" android:required=\"false\"");
		var presets = new ConfigFile();
		AssertThat(presets.Load(PresetsPath)).IsEqual(Error.Ok);
		string? android = presets.GetSections().FirstOrDefault(s => presets.GetValue(s, "name", "").AsString() == "Android");
		AssertThat(android).IsNotNull();
		AssertThat(presets.GetValue($"{android}.options", "gradle_build/use_gradle_build", false).AsBool()).IsTrue();
	}

	/// <summary>
	/// Назву гри з project.godot Godot ставить у заголовок вікна на ПК і перекладає за мовою системи (en.po).
	/// Тека збережень на ПК задана окремо від назви, щоб перейменування гри не губило збережень гравців.
	/// </summary>
	[TestCase]
	public void WindowTitleIsTheGameNameAndSavesKeepTheirFolder()
	{
		string name = ProjectSettings.GetSetting("application/config/name").AsString();
		AssertThat(name).IsEqual("Держава Козаків");
		var en = ResourceLoader.Load<Translation>("res://locale/en.po");
		AssertThat(en.GetMessage(name).ToString()).IsEqual("Kingdom of Cossacks");
		AssertThat(ProjectSettings.GetSetting("application/config/use_custom_user_dir").AsBool()).IsTrue();
		AssertThat(ProjectSettings.GetSetting("application/config/custom_user_dir_name").AsString()).IsEqual("kingdom_of_cossacks");
	}

	/// <summary>
	/// Усе, що бере гра: сцени з scenes/ (крім тих, що для розробки), моделі з models.json — і все, від чого вони залежать
	/// (текстури моделей, підсцени, ресурси).
	/// </summary>
	private static HashSet<string> GameFiles()
	{
		var def = ModelLibrary.Def;
		var roots = Scenes("res://scenes").Except(DebugOnly)
			.Concat(def.Buildings.Values.SelectMany(levels => levels)
				.Select(ModelLibrary.ResolvePath))
			.Concat(def.Rocks.Append(def.Stump).Select(name => ModelLibrary.ResolvePath(name)))
			.Concat(def.Trees.Values.Select(t => t.Model))
			.Concat(def.Characters.Values)
			.Concat(def.Carry.Values)
			.Concat(def.Attachments.Values.SelectMany(a => a).Select(a => a.Scene));

		var found = new HashSet<string>();
		var stack = new Stack<string>(roots);
		while (stack.Count > 0)
		{
			string path = stack.Pop();
			if (!found.Add(path) || !ResourceLoader.Exists(path))
				continue;
			foreach (string dependency in ResourceLoader.GetDependencies(path))
			{
				// Залежність — «uid::тип::шлях» або сам шлях.
				string dep = dependency.Split("::")[^1];
				if (dep.StartsWith("uid://", System.StringComparison.Ordinal))
					dep = ResourceUid.GetIdPath(ResourceUid.TextToId(dep));
				stack.Push(dep);
			}
		}
		return found;
	}

	private static IEnumerable<string> Scenes(string folder)
	{
		using var dir = DirAccess.Open(folder);
		foreach (string file in dir.GetFiles().Where(f => f.EndsWith(".tscn", System.StringComparison.Ordinal) || f.EndsWith(".tres", System.StringComparison.Ordinal)))
			yield return $"{folder}/{file}";
		foreach (string sub in dir.GetDirectories())
		{
			foreach (string path in Scenes($"{folder}/{sub}"))
				yield return path;
		}
	}
}
