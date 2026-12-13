using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Успешно загруженный плагин и созданные им инструменты.
/// </summary>
public sealed record LoadedPlugin(
    PluginManifest Manifest,
    string Directory,
    IReadOnlyCollection<ITool> Tools);
