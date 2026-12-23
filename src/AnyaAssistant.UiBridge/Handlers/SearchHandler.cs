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
        var request = (SearchMessage)message;
        SearchSettings search = context.Session.ConfigureSearch(
            request.Provider,
            string.IsNullOrWhiteSpace(request.Endpoint) ? null : request.Endpoint,
            request.AllowInsecureHttp);
        object answer = new { text = $"Поисковик сохранён. Выбран {SearchProviders.DisplayName(search.Provider)}.", search };
        return Task.FromResult(answer);
    }
}
