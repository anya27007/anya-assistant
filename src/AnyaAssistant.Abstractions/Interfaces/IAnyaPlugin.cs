namespace AnyaAssistant.Abstractions.Interfaces;

/// <summary>
/// Точка входа внешнего плагина. Хост загружает сборку плагина в отдельный
/// <c>AssemblyLoadContext</c> и получает инструменты через этот интерфейс.
/// </summary>
public interface IAnyaPlugin
{
    /// <summary>
    /// Создаёт инструменты плагина. Метод вызывается один раз при загрузке.
    /// </summary>
    IReadOnlyCollection<ITool> CreateTools();
}
