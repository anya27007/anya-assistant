// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Hosting;

namespace AnyaAssistant.Cli.Commands;

/// <summary>
/// Команда <c>cloud</c>: настройка OpenAI-совместимого облачного API,
/// включая OpenRouter. Ключ сохраняется в диспетчере учётных данных Windows
/// и никогда не выводится в консоль или JSON.
/// </summary>
internal sealed class CloudCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly ICloudRuntime _cloud;

    public CloudCommand (ICloudRuntime cloud)
    {
        ArgumentNullException.ThrowIfNull (cloud);
        _cloud = cloud;
    }

    public string Name => "cloud";

    public string Description => "облачный API: cloud [set-key <ключ> | clear-key | use <openai|openrouter|custom> <модель> [адрес]]";

    public object? JsonResult { get; private set; }

    public ValueTask<int> ExecuteAsync (
        CliCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        JsonResult = null;

        cancellationToken.ThrowIfCancellationRequested ();

        if (context.Arguments.Count == 0)
        {
            return ValueTask.FromResult (Show (context));
        }

        string action = context.Arguments[0].ToLowerInvariant ();
        try
        {
            switch (action)
            {
                case "set-key":
                    if (context.Arguments.Count != 2)
                    {
                        return ValueTask.FromResult (Usage (context));
                    }

                    CloudSettings current = _cloud.Load ();
                    string key = context.Arguments[1];
                    _cloud.SaveKey (current.Provider, current.Endpoint, key);
                    JsonResult = new { provider = current.Provider, endpoint = current.Endpoint, hasKey = true };
                    context.Out.WriteLine (TerminalText.Sanitize (
                        $"Ключ API сохранён для {current.Provider} ({current.Endpoint})."));
                    return ValueTask.FromResult (0);

                case "clear-key":
                    if (context.Arguments.Count != 1)
                    {
                        return ValueTask.FromResult (Usage (context));
                    }

                    CloudSettings removed = _cloud.Load ();
                    _cloud.ClearKey (removed.Provider, removed.Endpoint);
                    JsonResult = new { provider = removed.Provider, endpoint = removed.Endpoint, hasKey = false };
                    context.Out.WriteLine (TerminalText.Sanitize (
                        $"Ключ API удалён для {removed.Provider} ({removed.Endpoint})."));
                    return ValueTask.FromResult (0);

                case "use":
                    if (context.Arguments.Count is not 3 and not 4)
                    {
                        return ValueTask.FromResult (Usage (context));
                    }

                    string? endpoint = context.Arguments.Count == 4 ? context.Arguments[3] : null;
                    CloudSettings saved = _cloud.Save (
                        context.Arguments[1],
                        endpoint,
                        context.Arguments[2]);
                    JsonResult = new
                    {
                        provider = saved.Provider,
                        endpoint = saved.Endpoint,
                        model = saved.Model,
                        hasKey = saved.HasKey
                    };
                    context.Out.WriteLine (TerminalText.Sanitize (Format (saved)));
                    return ValueTask.FromResult (0);

                default:
                    return ValueTask.FromResult (Usage (context));
            }
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
                or ArgumentException
                or NotSupportedException
                or Win32Exception)
        {
            context.Error.WriteLine (TerminalText.Sanitize (exception.Message));
            return ValueTask.FromResult (1);
        }
    }

    private int Show (CliCommandContext context)
    {
        try
        {
            CloudSettings settings = _cloud.Load ();
            JsonResult = new
            {
                provider = settings.Provider,
                endpoint = settings.Endpoint,
                model = settings.Model,
                hasKey = settings.HasKey
            };
            context.Out.WriteLine (TerminalText.Sanitize (Format (settings)));
            return 0;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException)
        {
            context.Error.WriteLine (TerminalText.Sanitize (exception.Message));
            return 1;
        }
    }

    private static string Format (CloudSettings settings) => string.Join (
        Environment.NewLine,
        $"Провайдер: {settings.Provider}",
        $"Адрес API: {settings.Endpoint}",
        $"Модель: {(string.IsNullOrWhiteSpace (settings.Model) ? "(не задана)" : settings.Model)}",
        $"Ключ API: {(settings.HasKey ? "сохранён" : "не найден")}",
        "Настройка: anya-assistant cloud use openrouter openai/gpt-4o-mini",
        "Ключ: anya-assistant cloud set-key <ключ>");

    private static int Usage (CliCommandContext context)
    {
        context.Error.WriteLine (
            "Использование: anya-assistant cloud [set-key <ключ> | clear-key | "
            + "use <openai|openrouter|custom> <модель> [адрес]]");
        return 2;
    }
}
