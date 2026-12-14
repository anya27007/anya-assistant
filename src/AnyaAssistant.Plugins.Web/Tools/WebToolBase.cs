using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Web.Tools;

public abstract class WebToolBase : ITool
{
    protected WebToolBase(string name, string description, RiskLevel riskLevel, string parametersJsonSchema)
    {
        Name = name;
        Description = description;
        RiskLevel = riskLevel;
        ParametersJsonSchema = parametersJsonSchema;
    }

    public string Name { get; }
    public string Description { get; }
    public RiskLevel RiskLevel { get; }
    public string ParametersJsonSchema { get; }

    public abstract Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default);

    protected JsonDocument ParseArguments(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            throw new ArgumentException("Укажите аргументы инструмента.", nameof(arguments));

        return AnyaAssistant.Abstractions.Tools.ToolArguments.Parse(arguments, ParametersJsonSchema);
    }

    protected static string GetRequiredString(JsonElement root, string name, int maxLength)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new ArgumentException($"'{name}' must be a string.");

        var result = value.GetString();
        if (string.IsNullOrWhiteSpace(result) || result.Length > maxLength)
            throw new ArgumentException($"'{name}' must contain between 1 and {maxLength} characters.");

        return result;
    }

    protected static int GetInt32(JsonElement root, string name, int defaultValue, int min, int max)
    {
        if (!root.TryGetProperty(name, out var value))
            return defaultValue;

        if (!value.TryGetInt32(out var result) || result < min || result > max)
            throw new ArgumentException($"'{name}' must be between {min} and {max}.");

        return result;
    }

    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    protected static string ToJson<T>(T value) =>
        JsonSerializer.Serialize(value, IndentedJson);
}
