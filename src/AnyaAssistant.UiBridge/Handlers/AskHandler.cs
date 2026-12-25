// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class AskHandler : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is AskMessage;

    public async Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var ask = (AskMessage)message;
        return await context.Session.Ask(
            ask.Text,
            context.ConfirmAsync,
            context.CancellationToken,
            part => { context.Emit("delta", part); return Task.CompletedTask; },
            ask.AutoOpen,
            ask.UnlimitedIterations);
    }
}
