using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KingdomOfCossacks;

/// <summary>
/// <see cref="OrderedDictionary{TKey,TValue}"/> з рядковими ключами в даних — звичайний об'єкт <c>{ "ключ": значення }</c>,
/// прочитаний по порядку, тож словник обходиться так, як ключі записано у файлі. Ключ двічі — помилка розбору:
/// вбудований розбір System.Text.Json мовчки взяв би останнє значення. Підключено в <see cref="DataJson.Options"/>.
/// </summary>
/// <remarks>
/// Симуляція не може спиратися на порядок обходу <see cref="Dictionary{TKey,TValue}"/>: .NET його не обіцяє. Тому
/// товари купця, ціни й черга матеріалів будови, ваги набору воїнів — <see cref="OrderedDictionary{TKey,TValue}"/>:
/// він обходиться в порядку додавання на кожному пристрої.
/// </remarks>
public sealed class OrderedDictionaryJsonConverter : JsonConverterFactory
{
	public override bool CanConvert(Type typeToConvert) =>
		typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(OrderedDictionary<,>)
		&& typeToConvert.GetGenericArguments()[0] == typeof(string);

	public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
		(JsonConverter)Activator.CreateInstance(typeof(StringKeyed<>).MakeGenericType(typeToConvert.GetGenericArguments()[1]))!;

	private sealed class StringKeyed<TValue> : JsonConverter<OrderedDictionary<string, TValue>>
	{
		public override OrderedDictionary<string, TValue> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			if (reader.TokenType != JsonTokenType.StartObject)
				throw new JsonException("Тут має бути об'єкт { \"ключ\": значення }");
			var map = new OrderedDictionary<string, TValue>();
			while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
			{
				string key = reader.GetString()!;
				if (map.ContainsKey(key))
					throw new JsonException($"Ключ \"{key}\" записано двічі");
				reader.Read();
				map.Add(key, JsonSerializer.Deserialize<TValue>(ref reader, options)!);
			}
			return map;
		}

		public override void Write(Utf8JsonWriter writer, OrderedDictionary<string, TValue> value, JsonSerializerOptions options)
		{
			writer.WriteStartObject();
			foreach (var (key, item) in value)
			{
				writer.WritePropertyName(key);
				JsonSerializer.Serialize(writer, item, options);
			}
			writer.WriteEndObject();
		}
	}
}
