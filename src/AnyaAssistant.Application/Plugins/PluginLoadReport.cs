namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Результат загрузки внешних плагинов.
/// </summary>
public sealed class PluginLoadReport
{
    public static PluginLoadReport Empty { get; } = new (
        Array.Empty<LoadedPlugin> (),
        Array.Empty<PluginLoadFailure> ());

    public PluginLoadReport (
        IReadOnlyList<LoadedPlugin> plugins,
        IReadOnlyList<PluginLoadFailure> failures)
    {
        Plugins = plugins ?? throw new ArgumentNullException (nameof (plugins));
        Failures = failures ?? throw new ArgumentNullException (nameof (failures));
    }

    public IReadOnlyList<LoadedPlugin> Plugins { get; }

    public IReadOnlyList<PluginLoadFailure> Failures { get; }

    public bool HasFailures => Failures.Count > 0;
}
