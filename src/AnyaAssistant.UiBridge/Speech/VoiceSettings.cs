// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnyaAssistant.UiBridge;

internal sealed record VoiceSettings(string Microphone = "", string Recognizer = "", string Speaker = "",
    int SilenceMs = 1200, int MaxSeconds = 30, int Speed = 100, int Pitch = 4, int Volume = 100)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    internal static VoiceSettings? Parse(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object || json.GetPropertyCount() != 8) return null;
        try
        {
            var value = json.Deserialize<VoiceSettings>(JsonOptions);
            return value is
            {
                Microphone.Length: <= 128, Recognizer.Length: <= 300, Speaker.Length: <= 300,
                SilenceMs: >= 400 and <= 3000, MaxSeconds: >= 5 and <= 60,
                Speed: >= 70 and <= 150, Pitch: >= -6 and <= 6, Volume: >= 0 and <= 100
            } ? value : null;
        }
        catch (JsonException) { return null; }
    }
}
