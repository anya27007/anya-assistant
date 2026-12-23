// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace AnyaAssistant.UiBridge.Messages;

internal sealed record ToolRunMessage(int Id, string Name, string Arguments) : BridgeMessage(Id);

internal sealed record ToolSettingsMessage(int Id, string? Target = null, string Name = "", bool Enabled = false)
    : BridgeMessage(Id)
{
    public static bool TryParse(JsonElement root, int id, string type, out BridgeMessage? message)
    {
        message = null;
        if (type == "toolSettings")
        {
            message = new ToolSettingsMessage(id);
            return true;
        }
        if (!root.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
            name.GetString() is not { Length: > 0 and <= 512 } value || value.Any(char.IsControl)) return false;
        if (type == "toolRun")
        {
            if (!root.TryGetProperty("arguments", out var arguments) || arguments.ValueKind != JsonValueKind.String)
                return false;
            try
            {
                using var document = JsonDocument.Parse(arguments.GetString()!, new JsonDocumentOptions
                {
                    MaxDepth = 16,
                    AllowDuplicateProperties = false
                });
                if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
                message = new ToolRunMessage(id, value, document.RootElement.GetRawText());
                return true;
            }
            catch (JsonException) { return false; }
        }
        if (!root.TryGetProperty("target", out var target) || target.ValueKind != JsonValueKind.String ||
            target.GetString() is not ("tool" or "plugin") ||
            !root.TryGetProperty("enabled", out var enabled) || enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        message = new ToolSettingsMessage(id, target.GetString(), value, enabled.GetBoolean());
        return true;
    }
}
