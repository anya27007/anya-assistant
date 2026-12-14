using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnyaAssistant.Brains.Shared;

/// <summary>
/// Терпимый к формату конвертер аргументов вызова инструмента. Модели иногда
/// присылают <c>arguments</c> строкой с JSON, а иногда — готовым объектом,
/// массивом или числом. Строка сохраняется как есть, «сырое» значение
/// сериализуется обратно в текст. Пустое значение и <c>null</c> превращаются
/// в <c>{}</c>, чтобы не терять весь ответ.
/// </summary>
internal sealed class ToolArgumentsJsonConverter : JsonConverter<string>
{
    // Без этого System.Text.Json вернёт null, не вызывая Read.
    public override bool HandleNull => true;

    public override string Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return "{}";
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var value = reader.GetString();
            return string.IsNullOrWhiteSpace(value) ? "{}" : value;
        }

        using var document = JsonDocument.ParseValue(ref reader);
        return document.RootElement.GetRawText();
    }

    public override void Write(
        Utf8JsonWriter writer,
        string value,
        JsonSerializerOptions options)
        => writer.WriteStringValue(string.IsNullOrWhiteSpace(value) ? "{}" : value);
}
