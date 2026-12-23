// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class DesktopHandler(Func<DesktopRequest, DesktopState>? desktop) : IBridgeHandler
{
    public bool IsExclusive => false;

    public bool CanHandle(BridgeMessage message) => message is DesktopMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var request = ((DesktopMessage)message).Request;
        request.Settings?.Validate();
        if (desktop == null)
        {
            if (request.Settings != null || request.Hide)
                throw new InvalidOperationException("Для этого действия нужен Anya Assistant Desktop.");
            return Task.FromResult<object>(new DesktopState(DesktopPreferences.Default));
        }
        return Task.FromResult<object>(desktop(request));
    }
}
