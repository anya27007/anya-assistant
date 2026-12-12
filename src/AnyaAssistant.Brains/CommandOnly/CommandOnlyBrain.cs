using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Brains.CommandOnly;

public sealed class CommandOnlyBrain : IBrain
{
    private static readonly IReadOnlyDictionary<string, string> Applications =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["discord"] = "Discord",
            ["дискорд"] = "Discord",
            ["калькулятор"] = "Calculator",
            ["calculator"] = "Calculator",
            ["блокнот"] = "Notepad",
            ["notepad"] = "Notepad",
            ["visual studio"] = "Visual Studio"
        };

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

        var normalized = message.ToLowerInvariant();

        if (normalized is "помощь" or "help" or "список команд" or "покажи список команд")
        {
            return Task.FromResult(new BrainResponse
            {
                Text = "Пока доступны команды: «Открой Discord», «Открой калькулятор», «Открой блокнот», «Открой Visual Studio»."
            });
        }

        var application = TryGetApplication(normalized);

        if (application is null)
        {
            return Task.FromResult(new BrainResponse
            {
                Text = "Я пока не распознаю эту команду. Напиши «помощь», чтобы увидеть доступные команды."
            });
        }

        var arguments = JsonSerializer.Serialize(new
        {
            application
        });

        return Task.FromResult(new BrainResponse
        {
            Text = $"Подготовлен запрос на открытие приложения: {application}. Выполнение ещё не произведено.",
            ToolCalls =
            [
                new ToolCallRequest
                {
                    ToolName = "OpenApplication",
                    Arguments = arguments
                }
            ]
        });
    }

    private static string? TryGetApplication(string message)
    {
        string[] prefixes = ["открой ", "запусти ", "open ", "launch "];

        foreach (var prefix in prefixes)
        {
            if (!message.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var requestedApplication = message[prefix.Length..].Trim().Trim('"', '\'');

            return Applications.TryGetValue(requestedApplication, out var application)
                ? application
                : null;
        }

        return null;
    }
}
