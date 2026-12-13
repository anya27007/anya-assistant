using System.Text.Json;

namespace AnyaAssistant.Abstractions.Tools;

public static class ToolArguments
{
    public static JsonDocument Parse(string arguments, string schema)
    {
        using var definition = JsonDocument.Parse(schema);
        var document = JsonDocument.Parse(arguments);
        try
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Ожидается объект JSON.");
            var known = definition.RootElement.GetProperty("properties");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
                if (!seen.Add(property.Name) || !known.TryGetProperty(property.Name, out _))
                    throw new ArgumentException($"Неизвестный или повторный параметр «{property.Name}».");
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }
}
