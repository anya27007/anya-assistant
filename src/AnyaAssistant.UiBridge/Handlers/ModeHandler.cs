// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class ModeHandler : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is ModeMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var mode = (ModeMessage)message;
        Reply reply = context.Session.ConfigureMode(mode.Mode);
        object answer = new
        {
            text = reply.Text,
            mode = context.Session.Mode,
            model = context.Session.Model
        };
        return Task.FromResult(answer);
    }
}
