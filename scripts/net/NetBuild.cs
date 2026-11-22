using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Godot;

namespace KingdomOfCossacks.Net;

/// <summary>Чим збірка гостя не підходить хостові.</summary>
public enum NetMismatch
{
	None,
	/// <summary>Інша версія гри.</summary>
	Version,
	/// <summary>Версія та сама, а дані гри (баланс, правила) інші.</summary>
	Data,
}

/// <summary>
/// Збірка гри на пристрої: версія (<c>application/config/version</c>) і відбиток даних — сума вмісту
/// <c>data/**/*.json</c>, які бере гра. Мережею грають лише однакові збірки: кожна копія рахує гру сама, і інший код
/// чи інший баланс розводить копії з першого ходу. Відбиток ловить розробницькі збірки з тією самою версією, але
/// іншим балансом.
/// </summary>
public sealed record NetBuild(string Version, string Data)
{
	private const string DataRoot = "res://data/";
	/// <summary>Тест-карти — лише для розробника: у збірку для телефона вони не йдуть (export_presets.cfg).</summary>
	private const string DevOnlyData = "res://data/test_maps/";
	/// <summary>
	/// Схеми JSON поруч з даними — лише для редактора: гра їх не читає, у збірку вони не йдуть (export_presets.cfg).
	/// Якби відбиток їх брав, гра, запущена з теки проєкту, і збірка для телефона завжди мали б різні відбитки.
	/// </summary>
	private const string SchemaSuffix = ".schema.json";

	private static NetBuild? _local;

	/// <summary>Збірка цього пристрою. Відбиток рахується при першому зверненні, а не на старті гри.</summary>
	public static NetBuild Local => _local ??= new NetBuild(
		ProjectSettings.GetSetting("application/config/version").AsString(),
		Fingerprint(DataFiles().Select(path => (path, FileAccess.GetFileAsBytes(path)))));

	/// <summary>Чи пустить хост гостя. Спершу версія: інша версія майже завжди має й інші дані.</summary>
	public static NetMismatch Check(NetBuild host, NetBuild guest)
	{
		ArgumentNullException.ThrowIfNull(host);
		ArgumentNullException.ThrowIfNull(guest);
		if (!string.Equals(host.Version, guest.Version, StringComparison.Ordinal))
			return NetMismatch.Version;
		return string.Equals(host.Data, guest.Data, StringComparison.Ordinal) ? NetMismatch.None : NetMismatch.Data;
	}

	/// <summary>Пояснення гостеві, чому хост його не пустив (для <see cref="NetMismatch.None"/> — порожній рядок).</summary>
	public static string Explain(NetMismatch mismatch, NetBuild host, NetBuild guest)
	{
		ArgumentNullException.ThrowIfNull(host);
		ArgumentNullException.ThrowIfNull(guest);
		return mismatch switch
		{
			NetMismatch.Version => Text.Tr("Ваша версія гри {0} не збігається з версією хоста {1}. Оновіть гру, щоб версія на всіх пристроях була та сама", guest.Version, host.Version),
			NetMismatch.Data => Text.Tr("Версія гри та сама, але дані гри інші, ніж у хоста ({0} і {1}). Поставте на всі пристрої ту саму збірку гри", guest.Data, host.Data),
			_ => "",
		};
	}

	/// <summary>Файли даних, які бере збірка гри: усі <c>data/**/*.json</c>, крім тест-карт і схем, — за абеткою.</summary>
	public static List<string> DataFiles()
	{
		var files = new List<string>();
		void Walk(string dir)
		{
			if (string.Equals(dir, DevOnlyData, StringComparison.Ordinal))
				return;
			files.AddRange(DirAccess.GetFilesAt(dir)
				.Where(f => f.EndsWith(".json", StringComparison.Ordinal) && !f.EndsWith(SchemaSuffix, StringComparison.Ordinal))
				.Select(f => dir + f));
			foreach (string sub in DirAccess.GetDirectoriesAt(dir))
				Walk(dir + sub + "/");
		}
		Walk(DataRoot);
		files.Sort(StringComparer.Ordinal);
		return files;
	}

	/// <summary>
	/// Відбиток файлів: перші 4 байти SHA-256 від шляхів і вмісту — 8 шістнадцяткових цифр, щоб їх можна було прочитати
	/// гравцеві. Порядок файлів не важить.
	/// </summary>
	public static string Fingerprint(IEnumerable<(string Path, byte[] Content)> files)
	{
		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		foreach (var (path, content) in files.OrderBy(f => f.Path, StringComparer.Ordinal))
		{
			hash.AppendData(Encoding.UTF8.GetBytes($"{path}\n{content.Length}\n"));
			hash.AppendData(content);
		}
		return Convert.ToHexString(hash.GetHashAndReset(), 0, 4);
	}
}
