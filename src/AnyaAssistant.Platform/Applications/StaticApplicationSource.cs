using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Applications;

/// <summary>Приложения из конфигурации хоста: «название → полный путь». Высший приоритет.</summary>
public sealed class StaticApplicationSource : IApplicationSource
{
    private readonly IReadOnlyDictionary<string, string> _applications;

    public StaticApplicationSource(IReadOnlyDictionary<string, string> applications)
    {
        ArgumentNullException.ThrowIfNull(applications);
        _applications = new Dictionary<string, string>(applications);
    }

    public int Priority => 100;

    public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken)
    {
        foreach (var (name, path) in _applications)
        {
            if (!string.IsNullOrWhiteSpace(name)
                && !string.IsNullOrWhiteSpace(path)
                && Path.IsPathFullyQualified(path))
            {
                yield return new InstalledApplication(name, path, "Configured");
            }
        }
    }
}
