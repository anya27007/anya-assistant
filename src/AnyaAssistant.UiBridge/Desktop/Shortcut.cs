// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace AnyaAssistant.UiBridge;

/// <summary>Сочетание WebUI с соответствующими кодами RegisterHotKey.</summary>
public readonly record struct Shortcut(uint Modifiers, uint Key)
{
    private const uint Alt = 1, Control = 2, Shift = 4;
    internal bool HasCtrlOrAlt => (Modifiers & (Alt | Control)) != 0;
    internal bool IsFunctionKey => Key is >= 0x70 and <= 0x87;

    public static Shortcut Parse(string binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        var key = binding;
        uint modifiers = 0;
        if (key.StartsWith("Ctrl+", StringComparison.Ordinal)) { modifiers |= Control; key = key[5..]; }
        if (key.StartsWith("Alt+", StringComparison.Ordinal)) { modifiers |= Alt; key = key[4..]; }
        if (key.StartsWith("Shift+", StringComparison.Ordinal)) { modifiers |= Shift; key = key[6..]; }

        uint code = key switch
        {
            [>= 'A' and <= 'Z' or >= '0' and <= '9'] => key[0],
            ['F', >= '1' and <= '9'] or ['F', '1' or '2', >= '0' and <= '9'] when
                uint.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out uint number) &&
                number <= 24 => 0x6F + number,
            "Backspace" => 0x08,
            "Enter" => 0x0D,
            "Escape" => 0x1B,
            "Space" => 0x20,
            "PageUp" => 0x21,
            "PageDown" => 0x22,
            "End" => 0x23,
            "Home" => 0x24,
            "ArrowLeft" => 0x25,
            "ArrowUp" => 0x26,
            "ArrowRight" => 0x27,
            "ArrowDown" => 0x28,
            "Insert" => 0x2D,
            "Delete" => 0x2E,
            _ => throw new ArgumentException("Клавиша не поддерживается.")
        };
        if (binding is "Alt+F4" or "Ctrl+Alt+Delete" or "Ctrl+Escape" or "Ctrl+Shift+Escape" or "Alt+Escape")
            throw new ArgumentException($"Сочетание {binding} используется Windows.");
        return new(modifiers, code);
    }
}
