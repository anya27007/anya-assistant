// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal interface IBridgeHandler
{
    bool IsExclusive { get; }

    bool CanHandle(BridgeMessage message);

    Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context);
}
