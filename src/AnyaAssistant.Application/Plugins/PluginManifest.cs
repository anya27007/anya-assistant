namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Содержимое <c>plugin.json</c> — манифеста внешнего плагина.
/// </summary>
public sealed class PluginManifest
{
    /// <summary>Уникальный идентификатор плагина, например <c>sample.hello</c>.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Отображаемое имя плагина.</summary>
    public string Name { get; init; } = string.Empty;

    public int ApiVersion { get; init; } = 1;

    /// <summary>Версия плагина в свободной форме.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>Необязательное описание для человека.</summary>
    public string? Description { get; init; }

    /// <summary>Относительный путь к сборке плагина внутри каталога плагина.</summary>
    public string Assembly { get; init; } = string.Empty;

    /// <summary>Полное имя типа, реализующего <c>IAnyaPlugin</c>.</summary>
    public string EntryType { get; init; } = string.Empty;

    /// <summary>Отключённый плагин пропускается без загрузки сборки.</summary>
    public bool Enabled { get; init; } = true;

    public string[] Dependencies { get; init; } = [];
}
