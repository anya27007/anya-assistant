using System.Runtime.Versioning;
using AnyaAssistant.Abstractions.Models;
using Microsoft.Win32;

namespace AnyaAssistant.Platform.Applications;

/// <summary>
/// Установленные приложения из реестра Windows: App Paths и Uninstall
/// (HKLM 64/32 бит и HKCU). Реестр только читается.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryApplicationSource : IApplicationSource
{
    private const string AppPathsKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public int Priority => 40;

    public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken)
    {
        var locations = new (RegistryHive Hive, RegistryView View)[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Default)
        };

        foreach (var (hive, view) in locations)
        {
            using var baseKey = TryOpenBase(hive, view);

            if (baseKey is null)
            {
                continue;
            }

            foreach (var app in ReadAppPaths(baseKey, cancellationToken))
            {
                yield return app;
            }

            foreach (var app in ReadUninstall(baseKey, cancellationToken))
            {
                yield return app;
            }
        }
    }

    private static RegistryKey? TryOpenBase(RegistryHive hive, RegistryView view)
    {
        try
        {
            return RegistryKey.OpenBaseKey(hive, view);
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static IEnumerable<InstalledApplication> ReadAppPaths(RegistryKey baseKey, CancellationToken cancellationToken)
    {
        using var root = baseKey.OpenSubKey(AppPathsKey);

        if (root is null)
        {
            yield break;
        }

        foreach (var name in root.GetSubKeyNames())
        {
            cancellationToken.ThrowIfCancellationRequested();

            string? path;

            using (var key = root.OpenSubKey(name))
            {
                path = CleanPath(key?.GetValue(null) as string);
            }

            if (path is not null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                yield return new InstalledApplication(
                    Path.GetFileNameWithoutExtension(name),
                    path,
                    "Registry");
            }
        }
    }

    private static IEnumerable<InstalledApplication> ReadUninstall(RegistryKey baseKey, CancellationToken cancellationToken)
    {
        using var root = baseKey.OpenSubKey(UninstallKey);

        if (root is null)
        {
            yield break;
        }

        foreach (var name in root.GetSubKeyNames())
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var key = root.OpenSubKey(name);

            if (key is null)
            {
                continue;
            }

            var displayName = key.GetValue("DisplayName") as string;

            // Обновления и системные компоненты — не приложения для запуска.
            if (string.IsNullOrWhiteSpace(displayName)
                || key.GetValue("SystemComponent") is 1
                || key.GetValue("ParentKeyName") is not null)
            {
                continue;
            }

            var exe = CleanPath(key.GetValue("DisplayIcon") as string);

            if (exe is null)
            {
                exe = FindInInstallLocation(key.GetValue("InstallLocation") as string, displayName);
            }

            if (exe is not null)
            {
                yield return new InstalledApplication(displayName, exe, "Registry");
            }
        }
    }

    private static string? FindInInstallLocation(string? location, string displayName)
    {
        var folder = location?.Trim().Trim('"');

        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
        {
            return null;
        }

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        return FolderApplicationSource
            .ScanFolder(folder, displayName, options, "Registry")
            .Select(app => app.Path)
            .FirstOrDefault();
    }

    /// <summary>Убирает кавычки и суффикс «,0» у значка. Возвращает путь только к существующему .exe.</summary>
    internal static string? CleanPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var path = value.Trim();

        if (path.StartsWith('"'))
        {
            var end = path.IndexOf('"', 1);
            if (end <= 1) return null;
            var suffix = path[(end + 1)..].Trim();
            if (suffix.Length > 0 && (!suffix.StartsWith(',') || !int.TryParse(suffix[1..], out _)))
                return null;
            path = path[1..end];
        }
        else
        {
            var comma = path.LastIndexOf(',');

            if (comma > 0 && int.TryParse(path[(comma + 1)..], out _))
            {
                path = path[..comma];
            }
        }

        path = Environment.ExpandEnvironmentVariables(path.Trim());

        if (!Path.IsPathFullyQualified(path)
            || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(path))
        {
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(path);

        return stem.Contains("unins", StringComparison.OrdinalIgnoreCase)
            ? null
            : path;
    }
}
