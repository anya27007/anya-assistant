using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Abstractions.Interfaces;

public interface IBrain
{
    /// <summary>Фиксирует настройки мозга на один цикл работы агента.</summary>
    IBrain CreateRequestScope() => this;

    Task<BrainResponse> ProcessAsync(
        BrainRequest request,
        CancellationToken cancellationToken = default);
}
