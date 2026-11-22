namespace KingdomOfCossacks;

/// <summary>
/// Id будівель з data/balance/economy.json, на які код посилається напряму (а не лише через дані).
/// Що всі вони є в балансі, перевіряє tests/core/DataIntegrityTest.cs.
/// </summary>
public static class BuildingIds
{
	/// <summary>Ратуша: серце міста, ставиться першою, знести не можна.</summary>
	public const string GuildHall = "guild_hall";
	public const string Palisade = "palisade";
	public const string Gate = "gate";
	/// <summary>Дві страви, мінімум для настрою: риба й м'ясо — порадниця підказує, чого бракує.</summary>
	public const string FishingHut = "fishing_hut";
	public const string Farm = "farm";
	/// <summary>
	/// Коронна застава й вежа — ними випадкова карта вільної гри доповнює табір Корони (RandomMap). Застава ставиться
	/// на рівні з місії (royal.outpost_levels, Colony.PlaceRoyal).
	/// </summary>
	public const string RoyalBarracks = "royal_barracks";
	public const string Watchtower = "watchtower";

	public static readonly string[] All = { GuildHall, Palisade, Gate, FishingHut, Farm, RoyalBarracks, Watchtower };
}

/// <summary>Id типів воїнів з military.units у балансі, на які код посилається напряму.</summary>
public static class UnitIds
{
	public const string Cossack = "cossack";
	public const string Gunner = "gunner";
	public const string Cavalry = "cavalry";
	public const string Chaika = "chaika";
	public const string Kobzar = "kobzar";
	public const string Kharakternyk = "kharakternyk";
	public const string Royal = "royal";
	public const string RoyalGunner = "royal_gunner";
	public const string Hussar = "hussar";

	/// <summary>Солом'яна мішень полігона — є лише в коді, не в балансі.</summary>
	public const string Target = "target";

	/// <summary>Наші воїни, яких можна відправити в бій, у порядку показу.</summary>
	public static readonly string[] Ours = { Cossack, Kharakternyk, Gunner, Cavalry, Chaika, Kobzar };

	/// <summary>Усі id з балансу (без мішені).</summary>
	public static readonly string[] All = { Cossack, Gunner, Cavalry, Chaika, Kobzar, Kharakternyk, Royal, RoyalGunner, Hussar };
}
