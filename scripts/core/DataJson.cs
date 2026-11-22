using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KingdomOfCossacks;

/// <summary>Спільні налаштування для JSON-файлів даних (`data/`): їх пишуть руками.</summary>
public static class DataJson
{
	/// <summary>
	/// snake_case, коментарі й кома після останнього елемента дозволені.
	/// Невідоме поле — помилка: інакше одруківка на кшталт "garison" мовчки ігнорувалася б.
	/// Переліки (enum) пишуться рядками в snake_case: "near_forest", "choice"; невідоме значення — теж помилка.
	/// Словник <see cref="System.Collections.Generic.OrderedDictionary{TKey,TValue}"/> — у порядку з файлу, ключ двічі —
	/// помилка (<see cref="OrderedDictionaryJsonConverter"/>).
	/// </summary>
	public static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
		Converters =
		{
			new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false),
			new OrderedDictionaryJsonConverter(),
		},
	};

	public static string ReadText(string path)
	{
		string json = Godot.FileAccess.GetFileAsString(path);
		if (string.IsNullOrEmpty(json))
			throw new InvalidOperationException($"Не вдалося прочитати {path}: {Godot.FileAccess.GetOpenError()}");
		return json;
	}

	/// <summary>Читає цілий файл даних: корінь — <see cref="DataFile"/>, тож ключ "$schema" не стає помилкою.</summary>
	public static T Parse<T>(string json, string what) where T : DataFile =>
		JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidOperationException($"Порожній файл: {what}");
}

/// <summary>
/// Корінь файлу з <c>data/</c>. На початку файлу — <c>"$schema": "./назва.schema.json"</c>: за схемою поруч редактор
/// показує опис поля й підсвічує помилки. Гра його не читає, а властивість є лише для того, щоб строгий розбір
/// (<see cref="JsonUnmappedMemberHandling.Disallow"/>) не відкидав цей ключ. Деінде, крім кореня, він — помилка.
/// </summary>
public abstract class DataFile
{
	[JsonPropertyName("$schema")]
	public string? Schema { get; init; }
}
