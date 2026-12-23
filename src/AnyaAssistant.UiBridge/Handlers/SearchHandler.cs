// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class SearchHandler : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is SearchMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var search = (SearchMessage)message;
        Reply reply = context.Session.ConfigureSearch(
            search.Provider,
            string.IsNullOrWhiteSpace(search.Endpoint) ? null : search.Endpoint);
        object answer = new { text = reply.Text, search = context.Session.SearchInfo };
        return Task.FromResult(answer);
    }
}
