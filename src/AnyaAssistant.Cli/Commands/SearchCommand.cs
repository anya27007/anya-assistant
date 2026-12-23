// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Hosting;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда search: статус и выбор провайдера веб-поиска.</summary>
internal sealed class SearchCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly ISearchRuntime _search;

    public SearchCommand(ISearchRuntime search)
    {
        ArgumentNullException.ThrowIfNull(search);
        _search = search;
    }

    public string Name => "search";

    public string Description => "Поиск в интернете: search [use <duckduckgo|google|bing|searxng|custom|plugin.ID> [адрес]]";

    public object? JsonResult { get; private set; }

    public ValueTask<int> ExecuteAsync(CliCommandContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        JsonResult = null;
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (context.Arguments.Count == 0)
                return ValueTask.FromResult(Show(context));

            if (!context.Arguments[0].Equals("use", StringComparison.OrdinalIgnoreCase) ||
                context.Arguments.Count is not (2 or 3))
                return ValueTask.FromResult(Usage(context));

            string provider = context.Arguments[1];
            string? endpoint = context.Arguments.Count == 3 ? context.Arguments[2] : null;
            if (!SearchProviders.NeedsEndpoint(provider) && endpoint != null)
                return ValueTask.FromResult(Usage(context));
            SearchSettings saved = _search.Save(provider, endpoint);
            JsonResult = new
            {
                provider = saved.Provider,
                endpoint = saved.Endpoint,
                allowInsecureHttp = saved.AllowInsecureHttp
            };
            context.Out.WriteLine(TerminalText.Sanitize(Format(saved)));
            return ValueTask.FromResult(0);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            context.Error.WriteLine(TerminalText.Sanitize(exception.Message));
            return ValueTask.FromResult(1);
        }
    }

    private int Show(CliCommandContext context)
    {
        try
        {
            SearchSettings settings = _search.Load();
            JsonResult = new
            {
                provider = settings.Provider,
                endpoint = settings.Endpoint,
                allowInsecureHttp = settings.AllowInsecureHttp,
                available = _search.AvailableProviders
            };
            context.Out.WriteLine(TerminalText.Sanitize(Format(settings)));
            return 0;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            context.Error.WriteLine(TerminalText.Sanitize(exception.Message));
            return 1;
        }
    }

    private string Format(SearchSettings settings)
    {
        string endpoint = string.IsNullOrWhiteSpace(settings.Endpoint) ? "(не требуется)" : settings.Endpoint;
        return string.Join(
            Environment.NewLine,
            $"Провайдер поиска: {settings.Provider}",
            $"Адрес: {endpoint}",
            $"Доступные провайдеры: {string.Join(", ", _search.AvailableProviders)}",
            "Выбрать: anya-assistant search use <duckduckgo|google|bing|searxng|custom|plugin.ID> [адрес]");
    }

    private static int Usage(CliCommandContext context)
    {
        context.Error.WriteLine(
            "Использование: anya-assistant search [use <duckduckgo|google|bing|searxng|custom|plugin.ID> [адрес]]");
        return 2;
    }
}
