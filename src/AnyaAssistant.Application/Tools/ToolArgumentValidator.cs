using System.Text.Json;

namespace AnyaAssistant.Application.Tools;

/// <summary>
/// Пропорциональная проверка аргументов инструмента по его JSON-схеме без
/// внешних зависимостей. Поддерживает обязательные поля, типы, minLength/maxLength,
/// minimum/maximum, enum и additionalProperties=false. Вложенные схемы не
/// разбираются: этого достаточно для плоских схем инструментов Anya.
/// </summary>
public static class ToolArgumentValidator
{
    public static void Validate(string? arguments, string? schema)
    {
        var json = string.IsNullOrWhiteSpace(arguments) ? "{}" : arguments;

        JsonDocument argumentsDocument;
        try
        {
            argumentsDocument = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new ArgumentException("Аргументы должны быть корректным JSON-объектом.");
        }

        using (argumentsDocument)
        {
            var root = argumentsDocument.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Аргументы должны быть JSON-объектом.");
            }

            if (string.IsNullOrWhiteSpace(schema))
            {
                return;
            }

            JsonDocument schemaDocument;
            try
            {
                schemaDocument = JsonDocument.Parse(schema);
            }
            catch (JsonException)
            {
                // Некорректная схема не должна ломать вызов: инструмент сам
                // проверит аргументы.
                return;
            }

            using (schemaDocument)
            {
                var schemaRoot = schemaDocument.RootElement;
                if (schemaRoot.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                var properties = schemaRoot.TryGetProperty("properties", out var propertiesElement)
                    && propertiesElement.ValueKind == JsonValueKind.Object
                        ? propertiesElement
                        : default;

                ValidateRequired(root, schemaRoot);
                ValidateAdditionalProperties(root, schemaRoot, properties);

                if (properties.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in root.EnumerateObject())
                    {
                        if (properties.TryGetProperty(property.Name, out var propertySchema)
                            && propertySchema.ValueKind == JsonValueKind.Object)
                        {
                            ValidateValue(property.Name, property.Value, propertySchema);
                        }
                    }
                }
            }
        }
    }

    private static void ValidateRequired(JsonElement root, JsonElement schemaRoot)
    {
        if (!schemaRoot.TryGetProperty("required", out var required)
            || required.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in required.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var name = item.GetString()!;
            if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                throw new ArgumentException($"Обязательное поле «{name}» не заполнено.");
            }
        }
    }

    private static void ValidateAdditionalProperties(
        JsonElement root,
        JsonElement schemaRoot,
        JsonElement properties)
    {
        if (!schemaRoot.TryGetProperty("additionalProperties", out var additional)
            || additional.ValueKind != JsonValueKind.False)
        {
            return;
        }

        foreach (var property in root.EnumerateObject())
        {
            if (properties.ValueKind != JsonValueKind.Object
                || !properties.TryGetProperty(property.Name, out _))
            {
                throw new ArgumentException($"Неизвестный параметр «{property.Name}».");
            }
        }
    }

    private static void ValidateValue(string name, JsonElement value, JsonElement schema)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            throw new ArgumentException($"Поле «{name}» не может быть null.");
        }

        if (schema.TryGetProperty("type", out var type)
            && !MatchesType(value, type))
        {
            throw new ArgumentException(
                $"Поле «{name}» должно быть {DescribeType(type)}.");
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString() ?? string.Empty;

            if (schema.TryGetProperty("minLength", out var minLength)
                && minLength.TryGetInt32(out var min) && text.Length < min)
            {
                throw new ArgumentException(
                    $"Поле «{name}» должно содержать не меньше {min} символов.");
            }

            if (schema.TryGetProperty("maxLength", out var maxLength)
                && maxLength.TryGetInt32(out var max) && text.Length > max)
            {
                throw new ArgumentException(
                    $"Поле «{name}» должно содержать не больше {max} символов.");
            }
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            if (schema.TryGetProperty("minimum", out var minimum)
                && minimum.TryGetDecimal(out var min) && value.GetDecimal() < min)
            {
                throw new ArgumentException(
                    $"Поле «{name}» должно быть не меньше {min}.");
            }

            if (schema.TryGetProperty("maximum", out var maximum)
                && maximum.TryGetDecimal(out var max) && value.GetDecimal() > max)
            {
                throw new ArgumentException(
                    $"Поле «{name}» должно быть не больше {max}.");
            }
        }

        if (schema.TryGetProperty("enum", out var allowed)
            && allowed.ValueKind == JsonValueKind.Array
            && !IsAllowedValue(value, allowed))
        {
            throw new ArgumentException(
                $"Поле «{name}» содержит недопустимое значение.");
        }
    }

    private static bool MatchesType(JsonElement value, JsonElement type)
    {
        if (type.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in type.EnumerateArray())
            {
                if (MatchesType(value, item))
                {
                    return true;
                }
            }

            return false;
        }

        if (type.ValueKind != JsonValueKind.String)
        {
            return true;
        }

        return type.GetString() switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "number" => value.ValueKind == JsonValueKind.Number,
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "null" => value.ValueKind == JsonValueKind.Null,
            _ => true
        };
    }

    private static string DescribeType(JsonElement type)
    {
        var name = type.ValueKind == JsonValueKind.String ? type.GetString() : null;

        return name switch
        {
            "string" => "строкой",
            "boolean" => "логическим значением",
            "integer" => "целым числом",
            "number" => "числом",
            "object" => "объектом",
            "array" => "массивом",
            "null" => "null",
            _ => "значением ожидаемого типа"
        };
    }

    private static bool IsAllowedValue(JsonElement value, JsonElement allowed)
    {
        foreach (var item in allowed.EnumerateArray())
        {
            if (value.ValueKind == JsonValueKind.String && item.ValueKind == JsonValueKind.String)
            {
                if (string.Equals(value.GetString(), item.GetString(), StringComparison.Ordinal))
                {
                    return true;
                }
            }
            else if (value.ValueKind == JsonValueKind.Number && item.ValueKind == JsonValueKind.Number)
            {
                if (value.GetRawText() == item.GetRawText())
                {
                    return true;
                }
            }
            else if (value.ValueKind == item.ValueKind
                && value.GetRawText() == item.GetRawText())
            {
                return true;
            }
        }

        return false;
    }
}
