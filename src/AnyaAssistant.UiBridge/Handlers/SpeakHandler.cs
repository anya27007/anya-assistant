// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class SpeakHandler : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is SpeakMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var speak = (SpeakMessage)message;
        return Task.FromResult<object>(Speaker.Render(UiText.Clean(speak.Text)));
    }
}
