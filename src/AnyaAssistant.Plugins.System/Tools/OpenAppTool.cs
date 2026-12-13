using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Plugins.System.Tools;

/// <summary>
/// Открывает приложение, найденное в каталоге приложений.
/// Модель передаёт только название. Путь берётся из каталога, аргументы не принимаются.
/// Уровень Dangerous: перед запуском всегда нужно подтверждение пользователя.
/// </summary>
public sealed class OpenAppTool : SystemToolBase, IPreparedConfirmation
{
    private const int MaxAliasLength = 64;
    private const int MaxCandidates = 5;

    private static readonly string[] AllowedExtensions = [".exe", ".lnk"];

    private readonly IApplicationCatalog _catalog;
    private readonly IApplicationLauncher _launcher;

    public OpenAppTool(IApplicationCatalog catalog, IApplicationLauncher? launcher = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _launcher = launcher ?? new ProcessApplicationLauncher();
    }

    public override string Name => ToolNames.OpenApp;
    public override string Description => "Opens an installed application by name. The application is found automatically; no command or arguments are accepted. The user must confirm the launch.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema => """{"type":"object","properties":{"application":{"type":"string","minLength":1,"maxLength":64}},"required":["application"],"additionalProperties":false}""";

    /// <summary>Текст для диалога подтверждения. Приложение не запускается.</summary>
    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        var app = Resolve(arguments);
        var fullPath = Path.GetFullPath(app.Path);
        var file = new FileInfo(fullPath);
        if (!file.Exists)
            throw new FileNotFoundException("The application file no longer exists.", fullPath);

        var expectedLength = file.Length;
        var expectedLastWriteUtc = file.LastWriteTimeUtc;
        var appName = app.Name;

        return new PreparedConfirmationAction(
            $"Открыть приложение «{appName}»?\nПуть: {fullPath}",
            cancellationToken =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                var current = new FileInfo(fullPath);
                if (!current.Exists ||
                    current.Length != expectedLength ||
                    current.LastWriteTimeUtc != expectedLastWriteUtc)
                {
                    throw new InvalidOperationException(
                        "Файл приложения изменился после запроса подтверждения. " +
                        "Повторите поиск и подтвердите запуск заново.");
                }

                _launcher.Launch(fullPath);
                return Task.FromResult(Serialize(new { opened = true, application = appName, path = fullPath }));
            });
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return PrepareAction(arguments).ExecuteAsync(cancellationToken);
    }

    private InstalledApplication Resolve(string arguments)
    {
        using var document = ParseArguments(arguments);

        if (!document.RootElement.TryGetProperty("application", out var element) ||
            element.ValueKind != global::System.Text.Json.JsonValueKind.String)
            throw new ArgumentException("A valid application name is required.", nameof(arguments));

        var query = element.GetString();
        if (string.IsNullOrWhiteSpace(query) || query.Length > MaxAliasLength)
            throw new ArgumentException("Application name must contain 1 to 64 characters.", nameof(arguments));

        var matches = _catalog.Find(query.Trim(), MaxCandidates);

        if (matches.Count == 0)
            throw new ArgumentException($"Application '{query.Trim()}' was not found.", nameof(arguments));

        var app = SelectMatch(query.Trim(), matches);

        if (string.IsNullOrWhiteSpace(app.Path) ||
            !Path.IsPathFullyQualified(app.Path) ||
            !AllowedExtensions.Contains(Path.GetExtension(app.Path), StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("The application entry is not a valid launch target.", nameof(arguments));

        return app;
    }

    private static InstalledApplication SelectMatch(string query, IReadOnlyList<InstalledApplication> matches)
    {
        if (matches.Count == 1)
            return matches[0];

        // Точное совпадение по имени выбирается без вопросов.
        var exact = matches.Where(m => string.Equals(m.Name, query, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (exact.Length == 1)
            return exact[0];

        var names = string.Join(", ", matches.Select(m => $"'{m.Name}'"));
        throw new ArgumentException($"Several applications match '{query}': {names}. Specify the full name.");
    }
}
