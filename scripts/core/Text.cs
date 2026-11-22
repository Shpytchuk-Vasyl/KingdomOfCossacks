using System.Globalization;
using System.Linq;
using Godot;

namespace KingdomOfCossacks;

/// <summary>
/// Тексти гри через переклади Godot (gettext, locale/*.po). Ключ (msgid) — сам український рядок,
/// як прийнято в gettext: код читається, а без перекладу показується оригінал.
/// Це тонка обгортка над TranslationServer — те саме, що Tr() / TrN() у вузлів, але доступне
/// й поза вузлами (дані, правила, склад) і з підстановкою чисел {0}, {1}… Нові рядки потрапляють
/// у locale/*.po інструментом tools/locale/update_po.py; тест перевіряє, що кожен ключ з коду там є.
/// </summary>
public static class Text
{
	/// <summary>Перекладений рядок: Text.Tr("Кампанія"). Порожній рядок лишається порожнім (у gettext "" — це заголовок файлу).</summary>
	public static string Tr(string key) => key.Length == 0 ? key : TranslationServer.Translate(key);

	/// <summary>Перекладений рядок з підстановкою: Text.Tr("Найбільше {0}", max).</summary>
	public static string Tr(string key, params object?[] args) =>
		string.Format(CultureInfo.CurrentCulture, TranslationServer.Translate(key), args);

	/// <summary>
	/// Рядок з числом у правильній формі множини: Text.TrN("Протриматися {0} день", "Протриматися {0} дні", n).
	/// Перші два аргументи — ключ (форми для 1 і для 2, як msgid і msgid_plural); третя українська форма
	/// («5 днів») — у locale/uk.po. {0} замінюється числом, {1}… — рештою аргументів.
	/// </summary>
	public static string TrN(string one, string few, int n, params object?[] args) =>
		string.Format(CultureInfo.CurrentCulture, TranslationServer.TranslatePlural(one, few, n), args.Prepend(n).ToArray());
}
