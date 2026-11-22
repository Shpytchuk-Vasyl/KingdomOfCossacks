using System.Collections.Generic;

namespace KingdomOfCossacks.Economy;

public enum Terrain
{
	Grass,
	Forest,
	Rock,
	Water,
}

/// <summary>
/// Що буде на карті місії. Найпростіше — озеро, річка й скелі на звичних місцях (тестові карти, вільна гра).
/// Карти кампанії описують місцевість рисами (<see cref="Features"/>): Дніпро з островом, байраки, скелі над річкою…
/// Координати — частки ширини й висоти карти (0–1, можна й за край), розміри — у клітинках.
/// </summary>
public sealed class MapOptions
{
	/// <summary>Озеро на північному сході (лише без <see cref="Features"/>).</summary>
	public bool Lake { get; init; } = true;
	/// <summary>Річка вздовж східного краю (лише без <see cref="Features"/>).</summary>
	public bool River { get; init; } = true;
	/// <summary>Скелі на південному заході (лише без <see cref="Features"/>).</summary>
	public bool Rocks { get; init; } = true;
	/// <summary>Поріг шуму для лісу: менше — більше лісу (типово 0.1).</summary>
	public float Forest { get; init; } = 0.1f;
	/// <summary>
	/// Власне зерно карти: місцевість місії завжди та сама, і збережена місія відтворює її з цих самих даних.
	/// null — карта із зерна гри (як і погода, бій, купець).
	/// </summary>
	public int? Seed { get; init; }
	/// <summary>Біля якого місця стає коронний табір: [x, y] у частках карти (типово [0.82, 0.82]).</summary>
	public List<float>? Camp { get; init; }
	/// <summary>Сторона карти місії в клітинках (null — як у сцені). Вільна гра бере розмір зі своєї сторінки.</summary>
	public int? Size { get; init; }
	/// <summary>Висота карти (уздовж y) для довгої карти — скажімо, уздовж річки (Кодак); null — квадратна, як <see cref="Size"/>.</summary>
	public int? Height { get; init; }
	/// <summary>
	/// Де стає Ратуша гравця: [x, y] у частках карти (типово посередині). Задано — Ратушу можна ставити лише на суходолі,
	/// куди від старту дійти пішки (Кодак: свій берег, а фортеця — за Дніпром, дістатися лише чайкою).
	/// </summary>
	public List<float>? Start { get; init; }
	/// <summary>Риси місцевості, по черзі поверх лісу з шуму. Якщо задано — Lake, River і Rocks не діють.</summary>
	public List<MapFeature> Features { get; init; } = new();
	/// <summary>
	/// На скільки частин річка без бродів ділить міста протистояння (0 — не ділить): суперник на іншому березі, і без
	/// чайок до нього не дійти. Табір Корони тоді — у своїй, ще одній частині. Ставить лише випадкова карта вільної гри.
	/// </summary>
	public int Parts { get; init; }
}

/// <summary>
/// Риса місцевості: фігура (коло/овал навколо <see cref="At"/> або смуга вздовж <see cref="Path"/>), залита однією місцевістю.
/// Так описуються річки й протоки (вода смугою), острови (трава овалом по воді), скелі, гаї й поляни, плавні (вода плямами).
/// </summary>
public sealed class MapFeature
{
	public Terrain Terrain { get; init; }
	/// <summary>Центр овалу [x, y] у частках карти.</summary>
	public List<float>? At { get; init; }
	/// <summary>Півосі овалу в клітинках: по x, а по y — <see cref="RadiusY"/> (якщо 0 — коло).</summary>
	public float Radius { get; init; } = 3f;
	public float RadiusY { get; init; }
	/// <summary>Смуга через точки [[x, y], …] у частках карти; лінія між ними плавно згладжується.</summary>
	public List<List<float>>? Path { get; init; }
	/// <summary>Ширина смуги в клітинках.</summary>
	public float Width { get; init; } = 2f;
	/// <summary>Наскільки нерівний край (клітинок шуму).</summary>
	public float Wobble { get; init; } = 1f;
	/// <summary>Яку частку фігури залити (плямами): 1 — суцільно, 0.3 — окремі озерця чи гайки.</summary>
	public float Density { get; init; } = 1f;
	/// <summary>Броди (гребля, перешийок) на смузі: де саме — частки її довжини; там лишається трава на дві клітинки.</summary>
	public List<float> Fords { get; init; } = new();
	/// <summary>Що можна замінити; null — будь-що. Скажімо, гай ["grass"] не заходить у воду й на скелі.</summary>
	public List<Terrain>? Over { get; init; }
	/// <summary>
	/// Горб заввишки стільки метрів: фігура не міняє місцевість, а лише піднімає землю — найвище посередині,
	/// до краю сходить нанівець. Біля води рельєф сам вирівнюється.
	/// </summary>
	public float Hill { get; init; }
}
