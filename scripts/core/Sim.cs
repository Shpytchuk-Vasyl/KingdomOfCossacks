namespace KingdomOfCossacks;

/// <summary>Стан симуляції, спільний для всіх її вузлів.</summary>
public static class Sim
{
	/// <summary>
	/// Мережева гра чекає наказів наступного ходу (<see cref="Net.Lockstep"/>): цей фізичний такт симуляція стоїть —
	/// кожен її вузол (воїни, кулі, жителі, будівлі, міста, бій) нічого не рахує. Інтерфейс і камера живуть далі.
	/// </summary>
	public static bool Stalled { get; set; }

	/// <summary>
	/// Мережева гра: скільки ігрових секунд триває цей такт — крок фізики × спільна швидкість гри. Задає світ
	/// (<see cref="Economy.World"/>, обробляється першим) після наказів ходу: нова швидкість приходить наказом і діє з
	/// того самого такту на всіх пристроях.
	/// </summary>
	public static float Step { get; set; }

	/// <summary>
	/// Тривалість такту для вузла симуляції — замість delta з _PhysicsProcess. Без мережі це і є delta. У мережевій
	/// грі — <see cref="Step"/>: delta від Godot там не годиться, бо Engine.TimeScale він бере раз на кадр, а кадр
	/// повільного телефона вміщає кілька тактів, тож та сама зміна швидкості подіяла б на різних пристроях з різних
	/// тактів, і копії гри розійшлися б.
	/// </summary>
	public static float Delta(double delta) => Net.Lockstep.Current is null ? (float)delta : Step;
}
