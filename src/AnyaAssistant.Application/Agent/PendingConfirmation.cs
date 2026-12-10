using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Agent;

internal sealed class PendingConfirmation
{
    public required ITool Tool { get; init; }

    public required string Arguments { get; init; }
}
