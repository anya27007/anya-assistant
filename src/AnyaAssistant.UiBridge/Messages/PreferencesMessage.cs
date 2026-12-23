// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Runtime;

namespace AnyaAssistant.UiBridge.Messages;

internal abstract record PreferencesMessage(int Id) : BridgeMessage(Id)
{
    internal sealed record Profile(int Id, string Name, string Preferences) : PreferencesMessage(Id);
    internal sealed record Models(int Id, string Mode, ModelOptions Options) : PreferencesMessage(Id);
    internal sealed record Storage(int Id, StorageOptions Options) : PreferencesMessage(Id);
    internal sealed record Behavior(int Id, BehaviorOptions Options) : PreferencesMessage(Id);
    internal sealed record ClearKey(int Id) : PreferencesMessage(Id);

    public static bool TryParse(JsonElement root, int id, string type, out BridgeMessage? message)
    {
        string? Field(string key, int max) =>
            root.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String &&
            item.GetString() is { } value && value.Length <= max ? value.Trim() : null;
        bool? Flag(string key) => root.TryGetProperty(key, out var flag) &&
            flag.ValueKind is JsonValueKind.True or JsonValueKind.False ? flag.GetBoolean() : null;

        message = type switch
        {
            "profile" when Field("name", 60) is { } name && Field("preferences", 500) is { } preferences =>
                new Profile(id, name, preferences),
            "modelSave" when Field("mode", 256) is { Length: > 0 } mode &&
                Field("localModel", 200) is { } local && Field("localEndpoint", 500) is { } endpoint &&
                Field("fallback", 16) is { } fallback && Field("title", 100) is { } title &&
                Field("referer", 500) is { } referer =>
                new Models(id, mode, new(local, endpoint, fallback, title, referer)),
            "storageSave" when Field("workspace", 1024) is { } workspace &&
                Field("pluginsDirectory", 1024) is { } directory && Flag("pluginsEnabled") is { } enabled &&
                Field("trusted", 1024) is { } trusted =>
                new Storage(id, new(workspace, directory, enabled, trusted)),
            "behavior" when Flag("saveHistory") is { } history && Flag("handsFree") is { } handsFree &&
                Flag("autoSpeak") is { } speak && Flag("captions") is { } captions =>
                new Behavior(id, new(history, handsFree, speak, captions)),
            "cloudClear" => new ClearKey(id),
            _ => null
        };
        return message != null;
    }
}
