using System.Text;

namespace AnyaAssistant.Runtime;

/// <summary>
/// Очистка текста на границе с интерфейсом: убирает управляющие символы
/// (включая ESC из терминала), оставляя переводы строк и табуляцию.
/// </summary>
public static class UiText
{
    public static string Clean(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        var clean = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch is '\n' or '\t' || !char.IsControl(ch)) clean.Append(ch);
        }
        return clean.ToString();
    }
}
