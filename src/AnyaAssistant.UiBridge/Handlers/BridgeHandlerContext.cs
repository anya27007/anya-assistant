// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Runtime;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class BridgeHandlerContext(
    StudioSession session,
    Func<string, Task<bool>> confirm,
    Action<string, object> emit,
    Action<Microphone?> setCapture,
    CancellationToken cancellationToken)
{
    public StudioSession Session { get; } = session;
    public CancellationToken CancellationToken { get; } = cancellationToken;
    public Task<bool> ConfirmAsync(string prompt) => confirm(prompt);
    public void Emit(string kind, object data) => emit(kind, data);
    public void SetCapture(Microphone? microphone) => setCapture(microphone);
}
