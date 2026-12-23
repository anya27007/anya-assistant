// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace AnyaAssistant.Runtime;

public sealed record ModelOptions(string LocalModel, string LocalEndpoint, string Fallback, string Title, string Referer)
{
    internal Dictionary<string, string?> Configuration() => new()
    {
        ["Brain:Local:Model"] = LocalModel,
        ["Brain:Local:Endpoint"] = LocalEndpoint,
        ["Brain:Fallback"] = Fallback,
        ["Brain:Cloud:Title"] = Title,
        ["Brain:Cloud:Referer"] = Referer
    };
}

public sealed record StorageOptions(string Workspace, string PluginsDirectory, bool PluginsEnabled, string Trusted)
{
    internal Dictionary<string, string?> Configuration() => new()
    {
        ["Workspace:Root"] = Workspace,
        ["Plugins:Directory"] = PluginsDirectory,
        ["Plugins:Enabled"] = PluginsEnabled.ToString(),
        ["Plugins:Trusted"] = Trusted
    };
}

public sealed record BehaviorOptions(bool SaveHistory, bool HandsFree, bool AutoSpeak, bool Captions);

internal sealed record SavedPreferences(string? Mode = null, ModelOptions? Models = null,
    StorageOptions? Storage = null, BehaviorOptions? Behavior = null, string[]? Pins = null)
{
    public Dictionary<string, string?> Configuration()
    {
        var settings = Models?.Configuration() ?? [];
        if (Mode != null) settings["Brain:Provider"] = Mode;
        if (Storage != null)
            foreach (var pair in Storage.Configuration()) settings.Add(pair.Key, pair.Value);
        return settings;
    }
}

// Только явные пользовательские настройки. Конфиг приложения и ключи не копируются.
internal sealed class PreferenceStore
{
    private readonly string _path;
    public SavedPreferences Value { get; private set; }

    public PreferenceStore(string directory)
    {
        _path = Path.Combine(directory, "preferences.json");
        Value = File.Exists(_path)
            ? JsonSerializer.Deserialize<SavedPreferences>(File.ReadAllText(_path)) ?? new()
            : new();
    }

    public void Save(SavedPreferences value)
    {
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(value));
            File.Move(temp, _path, true);
            Value = value;
        }
        finally { File.Delete(temp); }
    }
}
