using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Applications;

/// <summary>Встроенные программы Windows: блокнот, калькулятор, Paint и т.п. Список фиксирован.</summary>
public sealed class SystemApplicationSource : IApplicationSource
{
    private static readonly (string Name, string Relative)[] Known =
    [
        ("Notepad", @"System32\notepad.exe"),
        ("Calculator", @"System32\calc.exe"),
        ("Paint", @"System32\mspaint.exe"),
        ("Snipping Tool", @"System32\SnippingTool.exe"),
        ("Task Manager", @"System32\Taskmgr.exe"),
        ("Explorer", @"explorer.exe")
    ];

    private readonly string _windowsDirectory;

    public SystemApplicationSource(string windowsDirectory)
    {
        _windowsDirectory = windowsDirectory ?? string.Empty;
    }

    public int Priority => 20;

    public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_windowsDirectory))
        {
            yield break;
        }

        foreach (var (name, relative) in Known)
        {
            var path = Path.Combine(_windowsDirectory, relative);

            if (File.Exists(path))
            {
                yield return new InstalledApplication(name, path, "System");
            }
        }
    }
}
