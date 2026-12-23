using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.System.Tools;

public abstract class SystemToolBase : ITool
{
    protected static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public abstract string Name { get; }
    public abstract string Description { get; }
    public abstract RiskLevel RiskLevel { get; }
    public abstract string ParametersJsonSchema { get; }

    public abstract Task<string> ExecuteAsync(
        string arguments,
        CancellationToken cancellationToken = default);

    protected JsonDocument ParseArguments(string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            throw new ArgumentException("Передайте аргументы в виде объекта JSON.", nameof(arguments));

        var document = AnyaAssistant.Abstractions.Tools.ToolArguments.Parse(arguments, ParametersJsonSchema);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw new ArgumentException("Аргументы должны быть объектом JSON.", nameof(arguments));
        }

        return document;
    }

    protected static string Serialize(object value) =>
        JsonSerializer.Serialize(value, JsonOptions);
}
