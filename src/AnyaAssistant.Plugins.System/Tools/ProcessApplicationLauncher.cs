using System.Diagnostics;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class ProcessApplicationLauncher : IApplicationLauncher
{
    private static readonly string[] AllowedExtensions = [".exe", ".lnk"];

    public void Launch(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathFullyQualified(executablePath))
            throw new ArgumentException("A fully qualified path is required.", nameof(executablePath));

        if (!AllowedExtensions.Contains(Path.GetExtension(executablePath), StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Only .exe and .lnk targets can be launched.", nameof(executablePath));

        if (!File.Exists(executablePath))
            throw new FileNotFoundException("The application file no longer exists.", executablePath);

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = true
        };

        Process.Start(startInfo);
    }
}
