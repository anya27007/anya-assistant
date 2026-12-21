using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Brains.CommandOnly;

/// <summary>
/// Выполняет только цепочки, назначенные фразам в реестре.
/// </summary>
public sealed class CommandOnlyBrain(
    IApplicationCatalog? catalog = null,
    IBrain? fallback = null,
    Func<CommandRegistry>? loadRegistry = null) : IBrain
{
    private bool CheckAvailability { get; init; }

    public IBrain CreateRequestScope()
    {
        var registry = loadRegistry?.Invoke();
        return new CommandOnlyBrain(catalog, fallback?.CreateRequestScope(), registry == null ? null : () => registry)
        {
            CheckAvailability = true
        };
    }

    public Task<BrainResponse> ProcessAsync(
        BrainRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var message = request.Message?.Trim() ?? string.Empty;

        if (message.Length == 0)
        {
            return Task.FromResult(new BrainResponse
            {
                Text = "Напиши команду, и я попробую её распознать."
            });
        }

        var commands = loadRegistry?.Invoke().Find(message);
        if (commands == null)
        {
            if (fallback != null) return fallback.ProcessAsync(request, cancellationToken);
            return Task.FromResult(new BrainResponse
            {
                Text = "Команда не распознана. Уточни фразу или открой список команд через /commands."
            });
        }

        if (request.ToolResults.Count == 0 && (CheckAvailability || request.AvailableTools.Count > 0))
        {
            var available = request.AvailableTools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var step in commands)
            {
                var name = step.Call.ToolName;
                if (available.Contains(name) && step.OpenFoundSite)
                    name = ToolNames.OpenSite;
                if (!available.Contains(name))
                    return Task.FromResult(new BrainResponse { Text = $"Инструмент «{name}» недоступен. Проверьте плагины." });
            }
        }

        return Task.FromResult(Continue(commands, request.ToolResults));
    }

    private static BrainResponse Continue(
        IReadOnlyList<TextCommandParser.Command> commands, IReadOnlyList<ToolResultInfo> results)
    {
        var summary = new List<string>(results.Count);
        var resultIndex = 0;
        for (var index = 0; index < commands.Count; index++)
        {
            var step = commands[index];
            if (resultIndex == results.Count)
                return new BrainResponse
                {
                    Text = $"Действие {index + 1} из {commands.Count}: {step.Description}",
                    ToolCalls = [step.Call]
                };

            var result = results[resultIndex++];
            if (step.OpenFoundSite && result.Status == "Executed")
            {
                if (resultIndex == results.Count)
                    return new BrainResponse
                    {
                        Text = "Проверьте найденный адрес.",
                        ToolCalls = [new ToolCallRequest { ToolName = ToolNames.OpenSite,
                            Arguments = JsonSerializer.Serialize(new { url = result.Content }) }]
                    };
                result = results[resultIndex++];
            }

            summary.Add(DescribeToolResult(result));
            if (result.Status != "Executed")
                break;
        }

        return new BrainResponse { Text = string.Join(Environment.NewLine, summary) };
    }

    private static string DescribeToolResult(ToolResultInfo result)
    {
        if (result is { Status: "Executed", ToolName: ToolNames.WebSearch })
            return SearchResults.Format(result.Content);

        if (result is { Status: "Executed", ToolName: ToolNames.GetDateTime })
        {
            try
            {
                using var json = JsonDocument.Parse(result.Content);
                var root = json.RootElement;
                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("local", out var local) &&
                    local.ValueKind == JsonValueKind.String &&
                    local.TryGetDateTimeOffset(out var date))
                {
                    return $"Местное время {date:HH:mm}, {date:dd.MM.yyyy}.";
                }
            }
            catch (JsonException)
            {
                // Инструмент вернул ответ в неизвестном формате.
            }

            return "Не удалось прочитать местное время.";
        }

        if (result is { Status: "Executed", ToolName: ToolNames.OpenSite })
            return "Открываю сайт в браузере.";

        if (result is { Status: "Executed", ToolName: ToolNames.FindSite })
            return $"Найденный адрес: {result.Content}";

        return result.Status switch
        {
            "Denied" => "Команда отменена.",
            "Executed" => "Готово.",
            "PendingConfirmation" => "Жду подтверждения.",
            _ => string.IsNullOrWhiteSpace(result.Content)
                ? "Не удалось выполнить команду."
                : $"Не удалось выполнить команду: {result.Content}"
        };
    }
}
