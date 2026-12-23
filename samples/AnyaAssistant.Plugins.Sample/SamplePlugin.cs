using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Plugins.Sample;

/// <summary>
/// Пример точки входа внешнего плагина.
/// </summary>
public sealed class SamplePlugin : IAnyaPlugin
{
    public IReadOnlyCollection<ITool> CreateTools () =>
    [
        new Tools.HelloTool ()
    ];
}
