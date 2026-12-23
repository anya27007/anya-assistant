// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class ToolSettingsHandler : IBridgeHandler
{
    public bool IsExclusive => true;
    public bool CanHandle(BridgeMessage message) => message is ToolSettingsMessage or ToolRunMessage;

    public async Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        if (message is ToolRunMessage run)
            return await context.Session.RunToolAsync(run.Name, run.Arguments, context.ConfirmAsync, context.CancellationToken);
        var request = (ToolSettingsMessage)message;
        if (request.Target != null)
            context.Session.SetEnabled(request.Target, request.Name, request.Enabled);
        return context.Session.ToolSettings;
    }
}
