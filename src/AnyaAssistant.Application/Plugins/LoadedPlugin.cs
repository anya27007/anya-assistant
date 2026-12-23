using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Успешно загруженный плагин и созданные им инструменты.
/// </summary>
/// <param name="Trusted">
/// Плагин перечислен в <c>Plugins:Trusted</c>; его инструменты сохраняют
/// собственный уровень риска. Недоверенные инструменты поднимаются минимум
/// до <c>Dangerous</c>.
/// </param>
public sealed record LoadedPlugin(
    PluginManifest Manifest,
    string Directory,
    IReadOnlyCollection<ITool> Tools,
    bool Trusted = true);
