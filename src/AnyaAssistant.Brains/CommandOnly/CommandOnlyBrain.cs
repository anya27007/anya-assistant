using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Brains.CommandOnly;

/// <summary>
/// Режим без ИИ. Определяет намерение («открой …») и предлагает вызов инструмента.
/// Каталога приложений здесь нет: название ищет IApplicationCatalog внутри инструмента.
/// </summary>
public sealed class CommandOnlyBrain : IBrain
{
    private const int MaxApplicationNameLength = 64;

    private static readonly string[] OpenPrefixes =
        ["открой ", "запусти ", "open ", "launch "];

    public Task<BrainResponse> ProcessAsync(
        BrainRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        // Второй шаг цикла: инструмент уже отработал. Новых вызовов нет, иначе цикл повторял бы команду.
        if (request.ToolResults.Count > 0)
        {
            return Task.FromResult(new BrainResponse
            {
                Text = DescribeToolResult(request.ToolResults[^1])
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
                Text = "Пока доступны команды: «Открой <название приложения>» или «Запусти <название приложения>». Например: «Открой Discord», «Открой калькулятор»."
            });
        }

        var application = TryGetApplicationName(normalized);

        if (application is null)
        {
            return Task.FromResult(new BrainResponse
            {
                Text = "Я пока не распознаю эту команду. Напиши «помощь», чтобы увидеть доступные команды."
            });
        }

        var arguments = JsonSerializer.Serialize(new { application });

        return Task.FromResult(new BrainResponse
        {
            Text = $"Подготовлен запрос на открытие приложения: {application}. Выполнение ещё не произведено.",
            ToolCalls =
            [
                new ToolCallRequest
                {
                    ToolName = ToolNames.OpenApp,
                    Arguments = arguments
                }
            ]
        });
    }

    private static string DescribeToolResult(ToolResultInfo result)
    {
        return result.Status switch
        {
            "Executed" => "Готово.",
            "PendingConfirmation" => "Жду подтверждения.",
            _ => string.IsNullOrWhiteSpace(result.Content)
                ? "Не удалось выполнить команду."
                : $"Не удалось выполнить команду: {result.Content}"
        };
    }

    private static string? TryGetApplicationName(string message)
    {
        foreach (var prefix in OpenPrefixes)
        {
            if (!message.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var name = message[prefix.Length..].Trim().Trim('"', '\'', '«', '»').Trim();

            return name.Length is > 0 and <= MaxApplicationNameLength
                ? name
                : null;
        }

        return null;
    }
}
