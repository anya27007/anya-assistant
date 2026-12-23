// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace AnyaAssistant.UiBridge.Messages;

internal sealed record VoiceSettingsMessage(int Id, VoiceSettings? Settings, bool Preview) : BridgeMessage(Id)
{
    internal static bool TryParse(JsonElement root, int id, string type, out BridgeMessage? message)
    {
        message = null;
        VoiceSettings? settings = null;
        if (type != "voiceSettings" && (!root.TryGetProperty("settings", out var value)
            || (settings = VoiceSettings.Parse(value)) == null)) return false;
        message = new VoiceSettingsMessage(id, settings, type == "voicePreview");
        return true;
    }
}
