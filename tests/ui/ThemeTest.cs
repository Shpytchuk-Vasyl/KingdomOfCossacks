using System.Linq;
using GdUnit4;
using Godot;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>Тема інтерфейсу: шрифти мають усі українські літери й знаки, якими пише гра.</summary>
[TestSuite]
[RequireGodotRuntime]
public class ThemeTest
{
	private const string ThemePath = "res://ui/theme.tres";
	private static readonly string[] InterfaceIcons =
		{ "happiness", "townies", "research", "sun", "rain", "storm", "crown", "battle", "sleep", "warning", "missing", "exit", "settings", "about" };
	private const string Ukrainian =
		"АБВГҐДЕЄЖЗИІЇЙКЛМНОПРСТУФХЦЧШЩЬЮЯабвгґдеєжзиіїйклмнопрстуфхцчшщьюяʼ'«»—–№×≤…";

	/// <summary>
	/// Знаки інтерфейсу — лише в шрифті тексту. ★ і → у Rubik немає, тому зірки — значок star,
	/// а рецепт пишемо «результат = складник + складник», як у референсі.
	/// </summary>
	private const string Symbols = "=+−‹›×";

	[TestCase]
	public void FontsHaveEveryUkrainianLetter()
	{
		var theme = GD.Load<Theme>(ThemePath);
		var fonts = new[] { theme.DefaultFont, theme.GetFont("font", "Title") };
		var missing = fonts.SelectMany(font => Ukrainian.Where(c => !font.HasChar(c)).Select(c => $"{font.ResourcePath}: «{c}»"))
			.Concat(Symbols.Where(c => !theme.DefaultFont.HasChar(c)).Select(c => $"шрифт тексту: «{c}»"));
		AssertThat(string.Join(", ", missing)).IsEmpty();
	}

	/// <summary>
	/// Значки імпортуються в 128 px (svg/scale=0.25 у *.svg.import), а не в 512: на телефоні вони
	/// не більші за 64 px, і зайва пам'ять ні до чого. Новий значок — виправити його .import.
	/// </summary>
	[TestCase]
	public void IconsAreImportedSmall()
	{
		using var dir = DirAccess.Open(UI.Icons.Folder);
		var big = dir.GetFiles()
			.Where(f => f.EndsWith(".svg", System.StringComparison.Ordinal))
			.Select(f => (f, Size: GD.Load<Texture2D>(UI.Icons.Folder + f).GetSize()))
			.Where(x => x.Size.X > 128)
			.Select(x => $"{x.f}: {x.Size.X}px");
		AssertThat(string.Join(", ", big)).IsEmpty();
	}

	/// <summary>Новий ресурс чи воїн без значка — помилка, а не порожнє місце в інтерфейсі.</summary>
	[TestCase]
	public void EveryResourceAndUnitHasAnIcon()
	{
		var balance = Economy.EconomyBalance.Load();
		var ids = System.Enum.GetValues<Economy.ResourceType>().Select(UI.Icons.IdOf)
			.Concat(balance.Military.Units.Keys.Select(UI.Icons.IdOfUnit))
			.Concat(InterfaceIcons);
		var missing = ids.Distinct().Where(id => !ResourceLoader.Exists($"{UI.Icons.Folder}{id}.svg"));
		AssertThat(string.Join(", ", missing)).IsEmpty();
	}
}
