using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Abstractions.Interfaces;

/// <summary>Каталог установленных приложений. Реализация зависит от ОС и живёт в Platform.</summary>
public interface IApplicationCatalog
{
    /// <summary>Ищет приложения по названию. Лучшие совпадения идут первыми.</summary>
    IReadOnlyList<InstalledApplication> Find(string query, int maxResults = 5);
}
