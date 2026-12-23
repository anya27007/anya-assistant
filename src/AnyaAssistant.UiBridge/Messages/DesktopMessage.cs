// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace AnyaAssistant.UiBridge.Messages;

internal sealed record DesktopMessage(int Id, DesktopRequest Request) : BridgeMessage(Id)
{
    public static bool TryParse(JsonElement root, int id, string type, out BridgeMessage? message)
    {
        if (type is "desktop" or "desktopHide")
        {
            message = new DesktopMessage(id, new(Hide: type == "desktopHide"));
            return true;
        }

        message = null;
        if (!root.TryGetProperty("closeToTray", out var close) || close.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !root.TryGetProperty("startHidden", out var hidden) || hidden.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !root.TryGetProperty("shortcuts", out var bindings) || bindings.ValueKind != JsonValueKind.Object)
            return false;

        var shortcuts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in bindings.EnumerateObject())
        {
            if (!DesktopPreferences.Defaults.ContainsKey(entry.Name) || entry.Value.ValueKind != JsonValueKind.String
                || entry.Value.GetString() is not { Length: <= 32 } binding)
                return false;
            shortcuts.Add(entry.Name, binding);
        }
        if (shortcuts.Count != DesktopPreferences.Defaults.Count) return false;

        message = new DesktopMessage(id, new(new DesktopPreferences(close.GetBoolean(), hidden.GetBoolean(), shortcuts)));
        return true;
    }
}
