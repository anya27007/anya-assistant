using System.Diagnostics;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class ProcessApplicationLauncher : IApplicationLauncher
{
    private static readonly string[] AllowedExtensions = [".exe", ".lnk"];

    public void Launch(string executablePath)
    {
        // Приложения Магазина запускаются через explorer.exe по AUMID.
        if (ApplicationLaunchTargets.IsAppsFolderTarget(executablePath))
        {
            LaunchStoreApplication(executablePath);
            return;
        }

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

    private static void LaunchStoreApplication(string target)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = target,
            UseShellExecute = true
        };

        Process.Start(startInfo);
    }
}
