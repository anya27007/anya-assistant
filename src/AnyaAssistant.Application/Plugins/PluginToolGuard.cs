using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Оборачивает инструмент недоверенного плагина: эффективный уровень риска
/// поднимается минимум до <see cref="RiskLevel.Dangerous"/>, поэтому плагин
/// не может выполнить действие без подтверждения пользователя. Текст
/// подтверждения проксируется, если плагин его предоставляет.
/// </summary>
internal static class PluginToolGuard
{
    public static ITool Wrap(ITool tool) => tool switch
    {
        IPreparedConfirmation => new PreparedGuard(tool),
        IConfirmationDescriber => new DescribingGuard(tool),
        _ => new PlainGuard(tool)
    };

    private static RiskLevel Floor(ITool tool) =>
        tool.RiskLevel < RiskLevel.Dangerous ? RiskLevel.Dangerous : tool.RiskLevel;

    private abstract class GuardBase : ITool
    {
        protected GuardBase(ITool inner)
        {
            Inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        protected ITool Inner { get; }

        public string Name => Inner.Name;
        public string Description => Inner.Description;
        public RiskLevel RiskLevel => Floor(Inner);
        public string ParametersJsonSchema => Inner.ParametersJsonSchema;

        public virtual Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default) =>
            Inner.ExecuteAsync(arguments, cancellationToken);
    }

    private sealed class PlainGuard(ITool inner) : GuardBase(inner);

    private sealed class DescribingGuard(ITool inner)
        : GuardBase(inner), IConfirmationDescriber
    {
        public string DescribeAction(string arguments) =>
            ((IConfirmationDescriber)Inner).DescribeAction(arguments);
    }

    private sealed class PreparedGuard(ITool inner)
        : GuardBase(inner), IPreparedConfirmation
    {
        public string DescribeAction(string arguments) =>
            ((IConfirmationDescriber)Inner).DescribeAction(arguments);

        public PreparedConfirmationAction PrepareAction(string arguments) =>
            ((IPreparedConfirmation)Inner).PrepareAction(arguments);
    }
}
