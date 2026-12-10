using System.Diagnostics;

namespace AnyaAssistant.Plugins.System.Tools;

public sealed class ProcessApplicationLauncher : IApplicationLauncher
{
    public void Launch(string executablePath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = true
        };

        Process.Start(startInfo);
    }
}
