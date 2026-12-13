using System.Diagnostics;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class ProcessApplicationLauncher : IApplicationLauncher
{
    private static readonly string[] AllowedExtensions = [".exe", ".lnk"];

    public void Launch(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath))
            throw new ArgumentException("Укажите полный путь.", nameof(executablePath));

        if (!AllowedExtensions.Contains(Path.GetExtension(executablePath), StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Можно запускать только файлы .exe и .lnk.", nameof(executablePath));

        if (!File.Exists(executablePath))
            throw new FileNotFoundException("Файл приложения больше не существует.", executablePath);

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = true
        };

        Process.Start(startInfo);
    }
}
