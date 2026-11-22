using System.Collections.Generic;
using System.Linq;
using KingdomOfCossacks.Campaign;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Тестова карта: місія з готовим стартом (будівлі, наука, загін) і перевірками,
/// які оцінюються після Days ігрових днів. Описані в data/test_maps/test_maps.json.
/// </summary>
public sealed class TestMapDef
{
	public string Id { get; init; } = "";
	public string Name { get; init; } = "";
	/// <summary>Що перевіряємо — показується в меню й на екрані карти.</summary>
	public string Description { get; init; } = "";
	/// <summary>Через скільки днів оцінювати перевірки в автоматичному режимі.</summary>
	public int Days { get; init; } = 5;
	/// <summary>Вільний загін сам іде на найближчу королівську будівлю (бій без гравця).</summary>
	public bool AutoAttack { get; init; }
	/// <summary>Зерно випадковості: та сама карта й ті самі кидки щоразу, тож перевірка відтворювана.</summary>
	public int? Seed { get; init; }
	public MissionDef Mission { get; init; } = new();
	/// <summary>Правила вільної гри для цієї карти (шкода своїм, великі бої…); null — звичайні.</summary>
	public GameRules? Rules { get; init; }
	public List<GoalDef> Checks { get; init; } = new();
}

public sealed class TestMapsDef : DataFile
{
	public const string DefaultPath = "res://data/test_maps/test_maps.json";

	public List<TestMapDef> Maps { get; init; } = new();

	/// <summary>Чи є файл тестових карт: у збірку для гравця він не йде (exclude_filter у export_presets.cfg).</summary>
	public static bool Available => Godot.FileAccess.FileExists(DefaultPath);

	public TestMapDef Get(string id) => Maps.First(m => m.Id == id);

	public static TestMapsDef Load(string path = DefaultPath) =>
		DataJson.Parse<TestMapsDef>(DataJson.ReadText(path), "тестові карти");
}
