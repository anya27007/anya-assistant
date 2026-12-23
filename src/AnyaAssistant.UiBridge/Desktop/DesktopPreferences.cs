// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace AnyaAssistant.UiBridge;

public sealed record DesktopRequest(DesktopPreferences? Settings = null, bool Hide = false);

public sealed record DesktopState(DesktopPreferences Settings, string? Warning = null)
{
    public IReadOnlyDictionary<string, string> Defaults { get; } = DesktopPreferences.Defaults;
}

public sealed record DesktopPreferences(bool CloseToTray, bool StartHidden, IReadOnlyDictionary<string, string> Shortcuts)
{
    public static IReadOnlyDictionary<string, string> Defaults { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["toggleWindow"] = "Ctrl+Alt+A",
        ["activateVoice"] = "Ctrl+Alt+Space",
        ["chat"] = "Ctrl+1",
        ["voice"] = "Ctrl+2",
        ["history"] = "Ctrl+3",
        ["settings"] = "Ctrl+4",
        ["newChat"] = "Ctrl+N",
        ["search"] = "Ctrl+K",
        ["cancel"] = "Escape",
        ["send"] = "Enter",
        ["lineBreak"] = "Shift+Enter"
    }.AsReadOnly();

    public static DesktopPreferences Default { get; } = new(true, false, Defaults);

    [JsonIgnore]
    public IEnumerable<KeyValuePair<string, string>> GlobalShortcuts =>
        Shortcuts.Where(item => IsGlobal(item.Key) && item.Value.Length != 0);

    private static bool IsGlobal(string action) => action is "toggleWindow" or "activateVoice";

    public void Validate()
    {
        if (Shortcuts == null || Shortcuts.Count != Defaults.Count)
            throw new ArgumentException("Неполный список горячих клавиш.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (action, binding) in Shortcuts)
        {
            if (!Defaults.ContainsKey(action) || binding is not { Length: <= 32 })
                throw new ArgumentException("Неизвестное действие или сочетание.");
            if (binding.Length == 0) continue;
            if (!seen.Add(binding)) throw new ArgumentException($"Сочетание {binding} уже используется.");
            var chord = Shortcut.Parse(binding);
            if (IsGlobal(action))
            {
                if (!chord.HasCtrlOrAlt || chord.Key == 0x7B)
                    throw new ArgumentException("Для глобальной команды добавьте Ctrl или Alt. F12 зарезервирована Windows.");
            }
            else if (!chord.HasCtrlOrAlt && !chord.IsFunctionKey && binding != "Escape"
                     && !(action is "send" or "lineBreak" && binding is "Enter" or "Shift+Enter"))
            {
                throw new ArgumentException("Добавьте Ctrl или Alt, чтобы сочетание не мешало вводу текста.");
            }
        }
    }

    public static DesktopState Load(string directory)
    {
        string path = Path.Combine(directory, "desktop.json");
        if (!File.Exists(path)) return new(Default);
        try
        {
            var settings = JsonSerializer.Deserialize<DesktopPreferences>(File.ReadAllText(path), JsonSerializerOptions.Web)
                ?? throw new JsonException();
            settings.Validate();
            return new(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            return new(Default, "Не удалось прочитать desktop.json. Используются настройки по умолчанию.");
        }
    }

    public void Save(string directory)
    {
        Validate();
        string path = Path.Combine(directory, "desktop.json");
        string temporary = path + "." + Path.GetRandomFileName();
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, JsonSerializerOptions.Web));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
