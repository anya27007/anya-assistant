
namespace AnyaAssistant.Abstractions.Interfaces;

/// <summary>
/// Общий контракт инструмента, который может вызывать Аня.
/// </summary>
public interface ITool
{
    /// <summary>
    /// Уникальное имя инструмента.
    /// Например: "open_app".
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Краткое описание того, что делает инструмент.
    /// </summary>
    string Description { get; }
}
