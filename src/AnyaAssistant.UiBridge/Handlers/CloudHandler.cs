// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class CloudHandler : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is CloudMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var cloud = (CloudMessage)message;
        Reply reply = context.Session.ConfigureCloud(
            cloud.Provider,
            string.IsNullOrWhiteSpace(cloud.Endpoint) ? null : cloud.Endpoint,
            cloud.Model,
            string.IsNullOrWhiteSpace(cloud.Key) ? null : cloud.Key);
        object answer = new { text = reply.Text, cloud = context.Session.CloudInfo };
        return Task.FromResult(answer);
    }
}
