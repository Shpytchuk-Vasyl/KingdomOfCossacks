using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Ресурси, що зберігаються на складі. Вода не зберігається: її носять просто з криниці.
/// </summary>
public enum ResourceType
{
	Wood,
	Stone,
	Fish,
	Grain,
	Meat,
	Flour,
	Bread,
	Steel,
	Tools,
	Weapons,
	Mead,
	Saltpeter,
	Gunpowder,
	Cannon,
	Horse,
	Gold,
}

public static class ResourceInfo
{
	public static string DisplayName(ResourceType resource) => resource switch
	{
		ResourceType.Wood => Text.Tr("Дерево"),
		ResourceType.Stone => Text.Tr("Камінь"),
		ResourceType.Fish => Text.Tr("Риба"),
		ResourceType.Grain => Text.Tr("Зерно"),
		ResourceType.Meat => Text.Tr("М'ясо"),
		ResourceType.Flour => Text.Tr("Борошно"),
		ResourceType.Bread => Text.Tr("Хліб"),
		ResourceType.Steel => Text.Tr("Залізо"),
		ResourceType.Tools => Text.Tr("Інструменти"),
		ResourceType.Weapons => Text.Tr("Зброя"),
		ResourceType.Mead => Text.Tr("Питний мед"),
		ResourceType.Saltpeter => Text.Tr("Селітра"),
		ResourceType.Gunpowder => Text.Tr("Порох"),
		ResourceType.Cannon => Text.Tr("Гармата"),
		ResourceType.Horse => Text.Tr("Кінь"),
		ResourceType.Gold => Text.Tr("Золото"),
		_ => resource.ToString(),
	};

	public static Color DisplayColor(ResourceType resource) => resource switch
	{
		ResourceType.Wood => new Color(0.55f, 0.35f, 0.15f),
		ResourceType.Stone => new Color(0.6f, 0.6f, 0.6f),
		ResourceType.Fish => new Color(0.5f, 0.8f, 0.95f),
		ResourceType.Grain => new Color(0.95f, 0.8f, 0.3f),
		ResourceType.Meat => new Color(0.85f, 0.35f, 0.35f),
		ResourceType.Flour => new Color(0.97f, 0.95f, 0.9f),
		ResourceType.Bread => new Color(0.8f, 0.55f, 0.25f),
		ResourceType.Steel => new Color(0.4f, 0.45f, 0.55f),
		ResourceType.Tools => new Color(0.3f, 0.3f, 0.35f),
		ResourceType.Weapons => new Color(0.6f, 0.2f, 0.2f),
		ResourceType.Mead => new Color(0.9f, 0.65f, 0.15f),
		ResourceType.Saltpeter => new Color(0.95f, 0.95f, 0.85f),
		ResourceType.Gunpowder => new Color(0.15f, 0.15f, 0.15f),
		ResourceType.Cannon => new Color(0.25f, 0.25f, 0.28f),
		ResourceType.Horse => new Color(0.45f, 0.28f, 0.12f),
		ResourceType.Gold => new Color(1f, 0.85f, 0.2f),
		_ => Colors.White,
	};
}
