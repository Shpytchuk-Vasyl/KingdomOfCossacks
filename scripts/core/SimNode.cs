using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Вузол симуляції, чий такт кличе не рушій, а світ (<see cref="Economy.World"/>) одним циклом: жителі, воїни, будівлі.
/// Кожен окремий виклик рушія в C# коштує (на слабкому телефоні — десятки мікросекунд), а таких вузлів сотні.
/// </summary>
public interface ITickedNode
{
	/// <summary>Прибрано (<see cref="SimNode.Remove"/>): світ його більше не кличе, як рушій — вимкнений вузол.</summary>
	bool Removed { get; set; }
}

/// <summary>Прибирання вузлів симуляції.</summary>
public static class SimNode
{
	/// <summary>
	/// Прибрати вузол симуляції: одразу вимкнути обробку, а звільнити — як завжди, у кінці кадру. Без цього вузол, що вже
	/// «помер», ще діяв би в наступних фізичних тактах того самого кадру (куля влучала б двічі), а скільки тактів
	/// у кадрі — залежить від частоти кадрів: копії мережевої гри (lockstep) розходились би.
	/// </summary>
	public static void Remove(Node node)
	{
		node.ProcessMode = Node.ProcessModeEnum.Disabled;
		if (node is ITickedNode ticked)
			ticked.Removed = true;
		node.QueueFree();
	}
}
