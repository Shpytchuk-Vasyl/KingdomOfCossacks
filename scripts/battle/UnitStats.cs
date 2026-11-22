using System.Collections.Generic;

namespace KingdomOfCossacks.Battle;

public enum UnitDomain
{
	Land,
	/// <summary>Пливе лише водою (чайка).</summary>
	Water,
}

public enum UnitRole
{
	/// <summary>Б'ється: стріляє, рубає або гатить з гармати.</summary>
	Soldier,
	/// <summary>Не стріляє: поруч зі своїми воїнами підсилює їх, сам — переконує ворогів скласти зброю.</summary>
	Kobzar,
}

/// <summary>
/// Характеристики типу юніта. AiSpreadDegrees — розкид пострілу AI;
/// гравець у режимі Контроль стріляє точно туди, куди цілиться.
/// </summary>
public sealed record UnitStats(
	string Name,
	float MaxHp,
	float Damage,
	float Range,
	float ReloadTime,
	float MoveSpeed,
	float BulletSpeed,
	float AiSpreadDegrees,
	UnitRole Role = UnitRole.Soldier)
{
	private static readonly IReadOnlyDictionary<string, float> NoBonus = new Dictionary<string, float>();

	/// <summary>Id типу з балансу (cossack, gunner, hussar...). За ним рахуються бонуси проти.</summary>
	public string TypeId { get; init; } = "";
	/// <summary>Б'є впритул (шабля), без куль.</summary>
	public bool Melee { get; init; }
	/// <summary>Стріляє ядрами по дузі з ураженням по площі.</summary>
	public bool Artillery { get; init; }
	public float SplashRadius { get; init; }
	/// <summary>Множник шкоди по стінах і вежах.</summary>
	public float StructureMultiplier { get; init; } = 0.25f;
	/// <summary>Множник шкоди проти певних типів: кіннота проти гармашів, піхота проти кінноти.</summary>
	public IReadOnlyDictionary<string, float> BonusVs { get; init; } = NoBonus;
	public UnitDomain Domain { get; init; } = UnitDomain.Land;
	/// <summary>Скільки куль за один постріл (бортовий залп чайки).</summary>
	public int Volley { get; init; } = 1;
	/// <summary>Скільки місць для десанту (чайка).</summary>
	public int Capacity { get; init; }
	/// <summary>Скільки місць у чайці займає цей воїн; 0 — не сідає (кіннота).</summary>
	public int BoatSlots { get; init; }
	/// <summary>
	/// Дивиться лише за рухом, а не за прицілом: кінь не побіжить задом, бо вершник замахнувся вбік,
	/// а на чайці крутять гармати, а не сам човен. Удар і постріл ідуть туди, куди цілились.
	/// </summary>
	public bool SteerByMovement { get; init; }
	/// <summary>Швидкість повороту, °/с; 0 — миттєво. Гармаш крутить гармату повільно.</summary>
	public float TurnSpeed { get; init; }
	/// <summary>Стріляє лише в межах ± стільки градусів від того, куди дивиться; 0 — куди завгодно (гармаш — 15°).</summary>
	public float AimArc { get; init; }
	/// <summary>Частка куль, що його не беруть (характерник «заговорений від куль»); ядро й шабля б'ють повністю.</summary>
	public float BulletWard { get; init; }
	/// <summary>Стрілець, що впритул рубає шаблею (характерник): з такої відстані — удар замість пострілу; 0 — ні.</summary>
	public float MeleeRange { get; init; }
	public float MeleeDamage { get; init; }
	/// <summary>Особливе вміння (кнопка дії в Контролі): "morok" — характерник стає невидимим. null — немає.</summary>
	public string? Ability { get; init; }
	public float AbilitySeconds { get; init; }
	public float AbilityCooldown { get; init; }

	public float BonusAgainst(UnitStats target) =>
		BonusVs.TryGetValue(target.TypeId, out float multiplier) ? multiplier : 1f;
}
