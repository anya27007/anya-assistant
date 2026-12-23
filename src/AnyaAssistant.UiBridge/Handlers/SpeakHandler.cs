// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class SpeakHandler(Speaker speaker) : IBridgeHandler
{
    public bool IsExclusive => false;
    public bool CanHandle(BridgeMessage message) => message is SpeakMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var (audio, rate) = speaker.Generate(((SpeakMessage)message).Text, context.CancellationToken);
        return Task.FromResult<object>(new { audio, rate });
    }
}
