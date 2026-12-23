// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace AnyaAssistant.UiBridge.Messages;

internal abstract record HistoryMessage(int Id) : BridgeMessage(Id)
{
    internal sealed record Search(int Id, string Query, int Offset) : HistoryMessage(Id);
    internal sealed record Page(int Id, int Offset) : HistoryMessage(Id);
    internal sealed record Pin(int Id, string Chat, bool Pinned) : HistoryMessage(Id);
    internal sealed record Delete(int Id, string? Chat) : HistoryMessage(Id);
    internal sealed record Export(int Id) : HistoryMessage(Id);

    public static bool TryParse(JsonElement root, int id, string type, out BridgeMessage? message)
    {
        var chat = root.TryGetProperty("chat", out var name) && name.ValueKind == JsonValueKind.String
            ? name.GetString() : null;
        var offset = root.TryGetProperty("offset", out var skip) && skip.ValueKind == JsonValueKind.Number &&
            skip.TryGetInt32(out var number) ? number : -1;
        message = type switch
        {
            "historySearch" when offset >= 0 && root.TryGetProperty("query", out var q) &&
                q.ValueKind == JsonValueKind.String && q.GetString() is { Length: <= 256 } query =>
                new Search(id, query, offset),
            "historyPage" when offset >= 0 => new Page(id, offset),
            "chatPin" when chat is { Length: > 0 and <= 64 } && root.TryGetProperty("pinned", out var pin)
                && pin.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                new Pin(id, chat, pin.GetBoolean()),
            "chatDelete" when chat is { Length: > 0 and <= 64 } => new Delete(id, chat),
            "historyClear" => new Delete(id, null),
            "historyExport" => new Export(id),
            _ => null
        };
        return message != null;
    }
}
