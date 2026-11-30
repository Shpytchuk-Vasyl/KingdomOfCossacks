using System;
using System.IO;
using System.Text;
using Godot;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Файли збережень (місія, прогрес кампанії): запис, що не лишає половини файла, і відкладений набік файл,
/// який не читається. Android вбиває гру у фоні без попередження, хоч би й посеред запису, а телефон може й сісти.
/// </summary>
public static class SaveFile
{
	/// <summary>
	/// Пише текст спершу в «шлях.tmp» і скидає його на диск, потім одним кроком ставить поверх старого файла:
	/// уб'ють гру чи сяде батарея посеред запису — лишиться попереднє ціле збереження, а не половина нового.
	/// Не вдалося — помилка в журналі, старий файл не чіпається, повертає false.
	/// </summary>
	/// <remarks>
	/// .NET, а не FileAccess Godot: FileAccess не вміє fsync, а DirAccess.Rename на Windows спершу видаляє старий файл
	/// і лише потім переносить новий. Без fsync система може перейменувати файл раніше, ніж запише його вміст, і після
	/// вимкнення живлення на місці збереження лишиться порожній файл. File.Move з overwrite — це rename на Android і
	/// MoveFileEx із заміною на Windows: старий файл зникає тієї ж миті, коли з'являється новий.
	/// </remarks>
	public static bool Write(string path, string text)
	{
		string target = ProjectSettings.GlobalizePath(path);
		string temp = target + ".tmp";
		try
		{
			using (var file = File.Create(temp))
			{
				file.Write(Encoding.UTF8.GetBytes(text));
				file.Flush(flushToDisk: true);
			}
			File.Move(temp, target, overwrite: true);
			return true;
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException)
		{
			GD.PushError($"Не вдалося записати збереження {path}: {error.Message}");
			try
			{
				File.Delete(temp);
			}
			catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
			{
				// Залишок .tmp нічого не ламає: наступний запис його перепише.
			}
			return false;
		}
	}

	/// <summary>
	/// Відкладає файл, який не читається, поруч як «шлях.bad» (попередній .bad замінюється): наступний запис
	/// тоді не затре його, і прогрес гравця ще можна врятувати руками. Повертає, куди відкладено.
	/// </summary>
	public static string SetAside(string path)
	{
		string bad = path + ".bad";
		Remove(bad);
		var error = DirAccess.RenameAbsolute(ProjectSettings.GlobalizePath(path), ProjectSettings.GlobalizePath(bad));
		if (error != Error.Ok)
			GD.PushError($"Не вдалося відкласти збереження {path} у {bad}: {error}");
		return bad;
	}

	public static void Remove(string path)
	{
		if (Godot.FileAccess.FileExists(path))
			DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
	}
}
