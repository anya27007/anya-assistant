using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Sample.Tools;

/// <summary>
/// Простейший безопасный инструмент примера плагина.
/// </summary>
public sealed class HelloTool : ITool
{
    public string Name => "sample.hello";

    public string Description => "Возвращает приветствие из примера плагина.";

    public RiskLevel RiskLevel => RiskLevel.Safe;

    public string ParametersJsonSchema => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    public Task<string> ExecuteAsync (
        string arguments,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested ();
        return Task.FromResult ("""{"message":"Привет из sample-плагина!"}""");
    }
}
