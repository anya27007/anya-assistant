using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Brains.CommandOnly;

/// <summary>
/// Режим без ИИ. Определяет намерение («открой …») и предлагает вызов инструмента.
/// Каталога приложений здесь нет: название ищет IApplicationCatalog внутри инструмента.
/// </summary>
public sealed class CommandOnlyBrain(IApplicationCatalog? catalog = null, IBrain? fallback = null) : IBrain
{
    public Task<BrainResponse> ProcessAsync(
        BrainRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        // Агент прерывает пакет на первом подтверждении. Продолжаем только после успеха.
        var completed = request.ToolResults.Count(r => r.ToolName != ToolNames.FindSite);
        if (request.ToolResults.Count > 0 && request.ToolResults[^1] is { ToolName: ToolNames.FindSite, Status: "Executed" } found)
            return Task.FromResult(new BrainResponse
            {
                Text = "Проверьте найденный адрес.",
                ToolCalls = [new ToolCallRequest { ToolName = ToolNames.OpenSite,
                    Arguments = JsonSerializer.Serialize(new { url = found.Content }) }]
            });
        var summary = string.Join(Environment.NewLine, request.ToolResults.Where(r => r.ToolName != ToolNames.FindSite || r.Status != "Executed").Select(DescribeToolResult));
        if (request.ToolResults.Count > 0 && request.ToolResults[^1].Status != "Executed")
        {
            return Task.FromResult(new BrainResponse
            {
                Text = summary
            });
        }

        var message = request.Message?.Trim() ?? string.Empty;

        if (message.Length == 0)
        {
            return Task.FromResult(new BrainResponse
            {
                Text = "Напиши команду, и я попробую её распознать."
            });
        }

        var normalized = message.ToLowerInvariant();

        if (normalized is "помощь" or "help" or "список команд" or "покажи список команд")
        {
            return Task.FromResult(new BrainResponse
            {
                Text = "Доступны команды «Открой <приложение>», «Запусти <приложение>», «Открой сайт <название или домен>», «Сколько времени?». Например, «Открой мне ChatGPT и ещё калькулятор»."
            });
        }

        var commands = TextCommandParser.Parse(normalized, catalog);
        if (commands.Count == 0)
        {
            if (fallback != null) return fallback.ProcessAsync(request, cancellationToken);
            return Task.FromResult(new BrainResponse
            {
                Text = "Команда не распознана. Уточни команду. Укажи до четырёх действий, например «Открой ChatGPT и блокнот»."
            });
        }

        if (completed >= commands.Count)
        {
            return Task.FromResult(new BrainResponse { Text = summary });
        }

        var next = commands[completed];
        return Task.FromResult(new BrainResponse
        {
            Text = $"Действие {completed + 1} из {commands.Count}: {next.Description}",
            ToolCalls = [next.Call]
        });
    }

    private static string DescribeToolResult(ToolResultInfo result)
    {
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
