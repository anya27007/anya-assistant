// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class BridgeHandlerDispatcher
{
    private readonly IBridgeHandler[] _handlers;

    public BridgeHandlerDispatcher(Voice voice, NeuralSpeech speech)
    {
        _handlers =
        [
            new StateHandler(voice, speech),
            new CloudHandler(),
            new SearchHandler(),
            new ModeHandler(),
            new CommandSettingsHandler(),
            new AskHandler(),
            new VoiceHandler(voice),
            new SpeakHandler(speech)
        ];
    }

    public bool IsExclusive(BridgeMessage message) =>
        Find(message).IsExclusive;

    public Task<object> ExecuteAsync(BridgeMessage message, BridgeHandlerContext context) =>
        Find(message).HandleAsync(message, context);

    private IBridgeHandler Find(BridgeMessage message) =>
        _handlers.FirstOrDefault(handler => handler.CanHandle(message))
        ?? throw new PlatformNotSupportedException();
}
