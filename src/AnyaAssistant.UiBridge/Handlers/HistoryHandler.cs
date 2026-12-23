// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class HistoryHandler : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is HistoryMessage;

    public async Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var session = context.Session;
        switch (message)
        {
            case HistoryMessage.Search search:
                return session.SearchHistory(search.Query, search.Offset);
            case HistoryMessage.Page page:
                return session.EarlierTurns(page.Offset);
            case HistoryMessage.Pin pin:
                session.PinChat(pin.Chat, pin.Pinned);
                return new { text = pin.Pinned ? "Чат закреплён." : "Чат откреплён." };
            case HistoryMessage.Delete delete:
                var prompt = delete.Chat == null ? "Удалить сообщения всех чатов и снять закрепления?"
                    : $"Удалить сообщения чата «{delete.Chat}»?";
                if (!await context.ConfirmAsync(prompt + " Действие нельзя отменить. Журнал инструментов сохранится."))
                    return new { deleted = false };
                session.DeleteHistory(delete.Chat);
                return new { deleted = true };
            case HistoryMessage.Export:
                if (!await context.ConfirmAsync("Сохранить все чаты из базы в читаемый файл JSON в папке данных?"))
                    return new { path = "" };
                return new { path = session.ExportHistory() };
            default: throw new InvalidOperationException();
        }
    }
}
