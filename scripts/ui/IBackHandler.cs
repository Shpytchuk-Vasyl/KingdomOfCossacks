namespace KingdomOfCossacks.UI;

/// <summary>
/// Що робить кнопка чи жест «Назад» Android на цьому екрані. Вузол додає себе
/// в групу <see cref="Group"/>; ScreenSetup віддає «Назад» першому такому вузлу поточної сцени.
/// Без цього Godot просто закриває гру — випадковий жест від краю екрана, і все втрачено.
/// Esc на ПК сюди не йде: його ловлять самі екрани (ColonyControls, Battlefield.Control, BattleManager).
/// </summary>
public interface IBackHandler
{
	public const string Group = "back_handler";

	void GoBack();
}
