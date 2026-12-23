using System.Diagnostics;
using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class ListProcessesTool : SystemToolBase
{
    private const int MaximumProcesses = 100;

    public override string Name => AnyaAssistant.Abstractions.Tools.ToolNames.ListProcesses;
    public override string Description => "Returns names and process identifiers for a limited number of running processes.";
    public override RiskLevel RiskLevel => RiskLevel.Safe;
    public override string ParametersJsonSchema => """{"type":"object","properties":{"maxResults":{"type":"integer","minimum":1,"maximum":100,"default":50}},"additionalProperties":false}""";

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var document = ParseArguments(arguments);

        var maxResults = 50;
        if (document.RootElement.TryGetProperty("maxResults", out var value))
        {
            if (value.ValueKind != global::System.Text.Json.JsonValueKind.Number ||
                !value.TryGetInt32(out maxResults) ||
                maxResults is < 1 or > MaximumProcesses)
                throw new ArgumentException("Укажите целое число maxResults от 1 до 100.", nameof(arguments));
        }

        var processes = new List<object>();
        foreach (var process in Process.GetProcesses().OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                processes.Add(new { id = process.Id, name = process.ProcessName });
                if (processes.Count >= maxResults)
                    break;
            }
            catch (InvalidOperationException) { }
            catch (global::System.ComponentModel.Win32Exception) { }
            finally
            {
                process.Dispose();
            }
        }

        return Task.FromResult(Serialize(new { count = processes.Count, processes }));
    }
}
