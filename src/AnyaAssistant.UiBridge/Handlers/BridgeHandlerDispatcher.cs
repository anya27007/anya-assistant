// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class BridgeHandlerDispatcher
{
    private readonly IBridgeHandler[] _handlers;

    public BridgeHandlerDispatcher(Voice voice, Speaker speaker, string dataDirectory,
        Func<DesktopRequest, DesktopState>? desktop)
    {
        _handlers =
        [
            new StateHandler(voice),
            new DesktopHandler(desktop),
            new VoiceSettingsHandler(voice, speaker, dataDirectory),
            new ToolSettingsHandler(),
            new PreferencesHandler(),
            new HistoryHandler(),
            new CloudHandler(),
            new SearchHandler(),
            new ModeHandler(),
            new CommandSettingsHandler(),
            new AskHandler(),
            new VoiceHandler(voice),
            new SpeakHandler(speaker)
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
