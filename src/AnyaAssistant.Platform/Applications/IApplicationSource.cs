using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Applications;

/// <summary>Один источник приложений: папка, меню «Пуск», реестр.</summary>
public interface IApplicationSource
{
    /// <summary>Приоритет при одинаковых названиях. Больше число — выше приоритет.</summary>
    int Priority { get; }

    IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken);
}
