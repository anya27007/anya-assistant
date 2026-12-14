// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Nodes;
using AnyaAssistant.Runtime;

namespace AnyaAssistant.UiBridge.Messages;

internal static class OutgoingMessage
{
    /// <summary>Собирает ответный конверт и рекурсивно чистит все строки от управляющих символов.</summary>
    public static string Serialize(int id, string type, object data)
    {
        var message = JsonSerializer.SerializeToNode(new { id, type, data }, JsonSerializerOptions.Web);
        Clean(message);
        return message!.ToJsonString(JsonSerializerOptions.Web);
    }

    /// <summary>Рекурсивно чистит все строки ответа, чтобы ESC и прочие управляющие символы не попали в UI.</summary>
    private static void Clean(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToArray())
                {
                    var value = obj[key];
                    if (value is JsonValue text && text.TryGetValue<string>(out var content))
                        obj[key] = UiText.Clean(content);
                    else
                        Clean(value);
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    var value = array[i];
                    if (value is JsonValue text && text.TryGetValue<string>(out var content))
                        array[i] = UiText.Clean(content);
                    else
                        Clean(value);
                }
                break;
        }
    }
}
