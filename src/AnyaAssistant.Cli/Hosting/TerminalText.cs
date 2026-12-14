// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Очищает текст перед выводом в терминал: удаляет управляющие символы,
/// включая ESC/CSI, оставляя только перевод строки и табуляцию.
/// </summary>
internal static class TerminalText
{
    /// <summary>
    /// Удаляет управляющие символы, кроме <c>\n</c> и <c>\t</c>.
    /// </summary>
    /// <param name="value">Текст, полученный от модели, инструмента или плагина.</param>
    public static string Sanitize (string? value)
    {
        if (string.IsNullOrEmpty (value))
        {
            return string.Empty;
        }

        StringBuilder builder = new (value.Length);

        foreach (char character in value)
        {
            if (character is '\n' or '\t' || !char.IsControl (character))
            {
                builder.Append (character);
            }
        }

        return builder.ToString ();
    }
}
