using System.Linq;
using Godot;
using KingdomOfCossacks.Campaign;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Інструменти розробки в сцені гри — за прапорцями запуску (<c>__docs/developer-guide/command-line.md</c>): налагоджувальні
/// прапорці для знімків і ручних перевірок, перевірки тест-карти, знімки екрана, схема карти, бот автотесту. Робочий код
/// кличе лише <see cref="Attach"/>, наприкінці збирання гри (<see cref="GameLoader"/>).
/// </summary>
public static class DevTools
{
	/// <summary>Усе, що просили прапорці й тест-карта, — для першого міста (зі сцени), коли гру вже зібрано.</summary>
	public static void Attach(Colony colony, GameSession session)
	{
		ApplyOptions(colony);

		if (session.TestMap is { } testMap)
		{
			var runner = new TestMapRunner();
			runner.Setup(colony, testMap);
			colony.AddChild(runner);
		}

		if (ScreenshotTaker.IsRequested())
		{
			var screenshots = new ScreenshotTaker();
			screenshots.Setup(colony);
			colony.AddChild(screenshots);
		}

		// --map-preview=файл.png: схема карти згори (з коронним табором) і вихід.
		if (MapPreview.IsRequested())
			MapPreview.SaveAndQuit(colony);

		// На тестовій карті перевіряє TestMapRunner, бот-гравець там не потрібен.
		if (EconomyAutoTest.IsRequested() && session.TestMap is null)
		{
			var autoTest = new EconomyAutoTest();
			autoTest.Setup(colony);
			colony.AddChild(autoTest);
		}
	}

	/// <summary>Для знімків і ручних перевірок: погода, відкрита панель, меню будівництва, привид будівлі, посадка на чайки.</summary>
	private static void ApplyOptions(Colony colony)
	{
		var battlefield = colony.Battlefield;
		// Для знімків і заміру дощу: --weather=rain|storm|sunny — погода до кінця доби.
		if (CommandLine.Value("--weather") is { } weather)
			colony.World.Weather = System.Enum.Parse<Weather>(weather, ignoreCase: true);
		// Для знімків і ручних перевірок: --select=forge відкриває панель першої такої будівлі.
		// --select=chaika — панель першої своєї чайки; --seat-chaikas — посадити на чайки вільних (як гравець на панелі).
		if (CommandLine.Has("--seat-chaikas"))
			Callable.From(() => battlefield.Chaikas(colony.Team).ToList().ForEach(battlefield.FillChaika)).CallDeferred();
		if (CommandLine.Value("--select") == UnitIds.Chaika)
			Callable.From(() => { if (battlefield.Chaikas(colony.Team).FirstOrDefault() is { } chaika) colony.Hud?.OpenChaikaPanel(chaika); }).CallDeferred();
		else if (CommandLine.Value("--select") is { } selectId)
			colony.Controls?.Select(colony.World.Buildings.FirstOrDefault(b => b.Def.Id == selectId));
		// --build-menu=well — меню будівництва на цій будівлі; --place=well — одразу привид цієї будівлі.
		if (CommandLine.Value("--build-menu") is { } menuId)
			Callable.From(() => colony.Hud?.OpenBuildPicker(null, menuId)).CallDeferred();
		if (CommandLine.Value("--place") is { } placeId && colony.Balance.Buildings.FirstOrDefault(b => b.Id == placeId) is { } placeDef)
			colony.Controls?.StartPlacing(placeDef);
	}
}
