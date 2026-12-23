// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class StateHandler(Voice voice) : IBridgeHandler
{
    public bool IsExclusive => false;

    public bool CanHandle(BridgeMessage message) => message is StateMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var session = context.Session;
        object state = new
        {
            session.Mode,
            session.Modes,
            session.Preferences,
            session.StartupWarning,
            session.Pins,
            session.User,
            session.Chats,
            session.Workspace,
            session.Tools,
            session.SearchProviders,
            session.History,
            session.UndoPath,
            voice = voice.Available,
            microphone = voice.MicrophoneName,
            session.Model,
            cloud = session.CloudInfo,
            search = session.SearchInfo
        };
        return Task.FromResult(state);
    }
}
