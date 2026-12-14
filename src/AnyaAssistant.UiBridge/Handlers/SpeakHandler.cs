// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class SpeakHandler(NeuralSpeech speech) : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is SpeakMessage or SelectVoiceMessage;

    public async Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        if (message is SelectVoiceMessage choice)
        {
            speech.Select(choice.Speaker);
            return speech.Selected;
        }
        var speak = (SpeakMessage)message;
        return await speech.RenderAsync(UiText.Clean(speak.Text), context.CancellationToken);
    }
}
