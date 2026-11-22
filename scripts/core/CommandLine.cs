using System;
using System.Linq;
using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Прапорці після `--` у командному рядку Godot: `--autotest`, `--mission=sich` тощо.
/// У debug-збірці ще й з файлу <see cref="ArgsFile"/> (через пробіл або з нових рядків): на Android
/// аргументи запуску до гри не доходять, а файл можна покласти через adb, див. __docs/developer-guide/android.md, «Файл аргументів».
/// </summary>
public static class CommandLine
{
	public const string ArgsFile = "user://debug_args.txt";

	private static string[]? _args;

	private static string[] Args => _args ??= Load();

	public static bool Has(string flag) => Args.Contains(flag);

	/// <summary>Значення прапорця `--name=value`, або null, якщо його немає.</summary>
	public static string? Value(string name)
	{
		string prefix = name + "=";
		string? arg = Args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
		return arg?[prefix.Length..];
	}

	private static string[] Load()
	{
		string[] args = OS.GetCmdlineUserArgs();
		if (!OS.IsDebugBuild() || !FileAccess.FileExists(ArgsFile))
			return args;
		string[] extra = FileAccess.GetFileAsString(ArgsFile).Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries);
		GD.Print($"[аргументи] з {ArgsFile}: {string.Join(' ', extra)}");
		return [.. args, .. extra];
	}
}
