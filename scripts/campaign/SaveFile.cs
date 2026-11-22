using Godot;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Файли збережень (місія, прогрес кампанії): запис, що не лишає половини файла, і відкладений набік файл,
/// який не читається. Android вбиває гру у фоні без попередження, хоч би й посеред запису.
/// </summary>
public static class SaveFile
{
	/// <summary>
	/// Пише текст спершу в «шлях.tmp», потім перейменовує поверх старого файла: уб'ють гру посеред запису —
	/// лишиться попереднє ціле збереження, а не половина нового. Не вдалося — помилка в журналі, старий файл
	/// не чіпається, повертає false.
	/// </summary>
	public static bool Write(string path, string text)
	{
		string temp = path + ".tmp";
		using (var file = Godot.FileAccess.Open(temp, Godot.FileAccess.ModeFlags.Write))
		{
			if (file is null)
			{
				GD.PushError($"Не вдалося записати збереження {temp}: {Godot.FileAccess.GetOpenError()}");
				return false;
			}
			if (!file.StoreString(text))
			{
				GD.PushError($"Не вдалося записати збереження {temp}: {file.GetError()}");
				file.Close();
				Remove(temp);
				return false;
			}
		}
		var error = DirAccess.RenameAbsolute(ProjectSettings.GlobalizePath(temp), ProjectSettings.GlobalizePath(path));
		if (error != Error.Ok)
		{
			GD.PushError($"Не вдалося записати збереження {path}: {error}");
			Remove(temp);
			return false;
		}
		return true;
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
