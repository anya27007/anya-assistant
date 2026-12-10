using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Abstractions.Interfaces;

public interface IBrain
{
    Task<BrainResponse> ProcessAsync(
        BrainRequest request,
        CancellationToken cancellationToken = default);
}
