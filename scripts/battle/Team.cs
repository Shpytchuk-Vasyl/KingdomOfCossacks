using Godot;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Сторона: козаки (гравець), Корона і в протистоянні — козацькі суперники Rival1–Rival3 (інші гравці чи штучні).
/// Збереження пишуть сторону назвою ("team":"royals"), тож значення не перейменовувати: старі збереження
/// не прочитаються. Мережеві накази (GameCommand) передають сторону числом.
/// </summary>
public enum Team
{
	Cossacks,
	Royals,
	Rival1,
	Rival2,
	Rival3,
}

/// <summary>Що спільне для сторін: хто гравець, хто на цьому пристрої, кольори прапорів.</summary>
public static class Teams
{
	/// <summary>Усі сторони (сітки шляхів на карті — по одній на кожну).</summary>
	public static readonly Team[] All = { Team.Cossacks, Team.Royals, Team.Rival1, Team.Rival2, Team.Rival3 };

	/// <summary>Сторони-гравці (козацькі міста): у звичайній грі — лише Cossacks.</summary>
	public static readonly Team[] Players = { Team.Cossacks, Team.Rival1, Team.Rival2, Team.Rival3 };

	/// <summary>
	/// Сторона гравця на цьому пристрої: її місто має інтерфейс, її воїнів можна брати під керування, її смужки — «свої».
	/// У звичайній грі й у протистоянні проти штучних — Cossacks; у мережевій грі в кожного своя.
	/// </summary>
	public static Team Local { get; set; } = Team.Cossacks;

	/// <summary>Козацьке місто (гравець чи суперник), а не Корона.</summary>
	public static bool IsPlayer(this Team team) => team != Team.Royals;

	/// <summary>Колір сторони: прапори над будівлями суперників, смужки здоров'я над воїнами козацьких міст, лобі.</summary>
	public static Color Color(this Team team) => team switch
	{
		Team.Cossacks => new Color(0.25f, 0.5f, 0.95f),
		Team.Royals => new Color(0.85f, 0.15f, 0.15f),
		Team.Rival1 => new Color(0.95f, 0.75f, 0.15f),
		Team.Rival2 => new Color(0.3f, 0.75f, 0.35f),
		_ => new Color(0.65f, 0.35f, 0.85f),
	};
}
