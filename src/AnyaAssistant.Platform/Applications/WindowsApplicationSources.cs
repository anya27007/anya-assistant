namespace AnyaAssistant.Platform.Applications;

internal static class WindowsApplicationSources
{
    public static IReadOnlyList<IApplicationSource> CreateDefault()
    {
        var sources = new List<IApplicationSource>();

        var installRoots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")
        };

        var startMenuRoots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Microsoft", "Windows", "Start Menu", "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs)
        };

        sources.Add(new FolderApplicationSource(installRoots));
        sources.Add(new StartMenuApplicationSource(startMenuRoots));
        sources.Add(new SystemApplicationSource(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));

        if (OperatingSystem.IsWindows())
        {
            // Приложения Магазина идут после ярлыков «Пуска», но раньше папок установки.
            sources.Add(new WindowsStoreApplicationSource());
            sources.Add(new RegistryApplicationSource());
        }

        return sources;
    }
}
