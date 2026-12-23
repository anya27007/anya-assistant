// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using AnyaAssistant.UiBridge;

namespace AnyaAssistant.Desktop;

/// <summary>Регистрации привязаны к окну. Все операции выполняются на потоке окна.</summary>
internal sealed class GlobalHotkeys(IntPtr handle) : IDisposable
{
    private const uint NoRepeat = 0x4000;
    private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);

    public bool TryRegister(string binding)
    {
        if (_ids.ContainsKey(binding)) return true;
        var shortcut = Shortcut.Parse(binding);
        int id = 1;
        while (_ids.ContainsValue(id)) id++;
        if (!RegisterHotKey(handle, id, shortcut.Modifiers | NoRepeat, shortcut.Key)) return false;
        _ids.Add(binding, id);
        return true;
    }

    public string? GetAction(int id, DesktopPreferences settings)
    {
        foreach (var (action, binding) in settings.GlobalShortcuts)
            if (_ids.TryGetValue(binding, out int current) && current == id) return action;
        return null;
    }

    public void Keep(DesktopPreferences settings)
    {
        var keep = settings.GlobalShortcuts.Select(item => item.Value);
        foreach (string binding in _ids.Keys.Except(keep, StringComparer.Ordinal).ToArray())
        {
            _ = UnregisterHotKey(handle, _ids[binding]);
            _ids.Remove(binding);
        }
    }

    public void Dispose()
    {
        foreach (int id in _ids.Values) _ = UnregisterHotKey(handle, id);
        _ids.Clear();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
