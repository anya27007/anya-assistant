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
    public override string Description => "Открыть приложение по названию или полному пути к программе или ярлыку.";
    public override RiskLevel RiskLevel => RiskLevel.Dangerous;
    public override string ParametersJsonSchema => """{"type":"object","properties":{"application":{"title":"Название или путь к приложению","type":"string","minLength":1}},"required":["application"],"additionalProperties":false}""";

    /// <summary>Текст для диалога подтверждения. Приложение не запускается.</summary>
    public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

    public PreparedConfirmationAction PrepareAction(string arguments)
    {
        var app = Resolve(arguments);
        var aumid = ApplicationLaunchTargets.GetAumid(app.Path);

        return aumid is not null
            ? PrepareStoreAction(app, aumid)
            : PrepareFileAction(app);
    }

    private PreparedConfirmationAction PrepareFileAction(InstalledApplication app)
    {
        var fullPath = Path.GetFullPath(app.Path);
        var file = new FileInfo(fullPath);
        if (!file.Exists)
            throw new FileNotFoundException("Файл приложения больше не существует.", fullPath);

        var expectedHash = HashFile(fullPath);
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
                    current.LastWriteTimeUtc != expectedLastWriteUtc ||
                    !HashFile(fullPath).SequenceEqual(expectedHash))
                {
                    throw new InvalidOperationException(
                        "Файл приложения изменился после запроса подтверждения. " +
                        "Повторите поиск и подтвердите запуск заново.");
                }

                _launcher.Launch(fullPath);
                return Task.FromResult(Serialize(new { opened = true, application = appName, path = fullPath }));
            });
    }

    private PreparedConfirmationAction PrepareStoreAction(InstalledApplication app, string aumid)
    {
        var target = ApplicationLaunchTargets.CreateAppsFolderTarget(aumid);
        var appName = app.Name;

        if (target is null)
            throw new ArgumentException("Запись приложения не подходит для запуска.", nameof(app));

        return new PreparedConfirmationAction(
            $"Открыть приложение «{appName}»?\nПакет (AUMID): {aumid}",
            cancellationToken =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                // AUMID — не файл: вместо хэша проверяем только корректность цели запуска.
                if (!ApplicationLaunchTargets.IsAppsFolderTarget(target))
                {
                    throw new InvalidOperationException(
                        "Цель запуска приложения Магазина изменилась. " +
                        "Повторите поиск и подтвердите запуск заново.");
                }

                _launcher.Launch(target);
                return Task.FromResult(Serialize(new { opened = true, application = appName, package = aumid }));
            });
    }

    public override Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return PrepareAction(arguments).ExecuteAsync(cancellationToken);
    }

    private static byte[] HashFile(string path)
    {
        using var input = File.OpenRead(path);
        return global::System.Security.Cryptography.SHA256.HashData(input);
    }

    private InstalledApplication Resolve(string arguments)
    {
        using var document = ParseArguments(arguments);

        if (!document.RootElement.TryGetProperty("application", out var element) ||
            element.ValueKind != global::System.Text.Json.JsonValueKind.String)
            throw new ArgumentException("Укажите название приложения.", nameof(arguments));

        var query = element.GetString()?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(query) || query.Any(char.IsControl))
            throw new ArgumentException("Укажите название или путь к приложению.", nameof(arguments));

        InstalledApplication app;
        if (Path.IsPathFullyQualified(query))
        {
            app = new InstalledApplication(Path.GetFileNameWithoutExtension(query), query, "Path");
        }
        else
        {
            var matches = _catalog.Find(query, MaxCandidates);
            if (matches.Count == 0 && query.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                matches = _catalog.Find(query[..^4], MaxCandidates);
            if (matches.Count == 0)
                throw new ArgumentException($"Приложение «{query}» не найдено. Укажите полный путь.", nameof(arguments));
            app = SelectMatch(query, matches);
        }

        // Приложение Магазина запускается по AUMID, а не по файлу.
        if (ApplicationLaunchTargets.IsAppsFolderTarget(app.Path))
            return app;

        if (string.IsNullOrWhiteSpace(app.Path) ||
            !Path.IsPathFullyQualified(app.Path) ||
            !AllowedExtensions.Contains(Path.GetExtension(app.Path), StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Запись приложения не подходит для запуска.", nameof(arguments));

        return app;
    }

    private static InstalledApplication SelectMatch(string query, IReadOnlyList<InstalledApplication> matches)
    {
        if (matches.Count == 1)
            return matches[0];

        // Каталог ставит точное совпадение первым (с учётом псевдонимов и нормализации).
        // Если такое совпадение единственное — берём его без уточнения.
        if (matches[0].MatchKind == MatchKind.Exact
            && matches.Count(m => m.MatchKind == MatchKind.Exact) == 1)
            return matches[0];

        // Запасной вариант: точное совпадение по отображаемому имени.
        var exact = matches.Where(m => string.Equals(m.Name, query, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (exact.Length == 1)
            return exact[0];

        var names = string.Join(", ", matches.Select(m => $"'{m.Name}'"));
        throw new ArgumentException($"Найдено несколько приложений по запросу «{query}» ({names}). Уточните полное имя.");
    }
}
