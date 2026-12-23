namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Ошибка загрузки одного плагина. Остальные плагины продолжают загружаться.
/// </summary>
public sealed record PluginLoadFailure(string Directory, string Message);
