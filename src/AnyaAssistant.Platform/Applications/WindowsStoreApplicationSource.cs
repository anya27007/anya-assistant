using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Applications;

/// <summary>Сырой элемент shell:AppsFolder: отображаемое имя и AUMID.</summary>
/// <param name="Name">Отображаемое имя элемента.</param>
/// <param name="Aumid">AUMID (или уже готовая цель shell:AppsFolder\AUMID).</param>
public readonly record struct ShellAppsFolderEntry(string? Name, string? Aumid);

/// <summary>
/// Приложения Microsoft Store из виртуальной папки shell:AppsFolder.
/// Цель запуска хранится как shell:AppsFolder\AUMID. Ошибки COM не ломают каталог:
/// источник просто возвращает пустой список.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsStoreApplicationSource : IApplicationSource
{
    private const string ShellAppsFolder = "shell:AppsFolder";

    private readonly Func<CancellationToken, IEnumerable<ShellAppsFolderEntry>> _readEntries;

    public WindowsStoreApplicationSource()
        : this(ReadShellAppsFolder)
    {
    }

    /// <summary>Конструктор для тестов: подменяет чтение shell:AppsFolder без COM.</summary>
    public WindowsStoreApplicationSource(Func<CancellationToken, IEnumerable<ShellAppsFolderEntry>> readEntries)
    {
        _readEntries = readEntries ?? throw new ArgumentNullException(nameof(readEntries));
    }

    public int Priority => 20;

    public IEnumerable<InstalledApplication> Enumerate(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Array.Empty<InstalledApplication>();
        }

        var applications = new List<InstalledApplication>();

        try
        {
            foreach (var entry in _readEntries(cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var name = entry.Name?.Trim();
                var target = ToAppsFolderTarget(entry.Aumid);

                if (string.IsNullOrWhiteSpace(name) || target is null)
                {
                    continue;
                }

                applications.Add(new InstalledApplication(name, target, "MicrosoftStore"));
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // COM недоступен (урезанная среда, другой shell) — приложений Магазина просто нет.
            applications.Clear();
        }

        return applications;
    }

    private static string? ToAppsFolderTarget(string? value)
    {
        var raw = value?.Trim();

        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        var existingAumid = ApplicationLaunchTargets.GetAumid(raw);
        return existingAumid is not null
            ? ApplicationLaunchTargets.CreateAppsFolderTarget(existingAumid)
            : ApplicationLaunchTargets.CreateAppsFolderTarget(raw);
    }

    private static IReadOnlyList<ShellAppsFolderEntry> ReadShellAppsFolder(CancellationToken cancellationToken)
    {
        var entries = new List<ShellAppsFolderEntry>();

        if (!OperatingSystem.IsWindows())
        {
            return entries;
        }

        object? shell = null;
        object? folder = null;
        object? items = null;

        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");

            if (shellType is null)
            {
                return entries;
            }

            shell = Activator.CreateInstance(shellType);

            if (shell is null)
            {
                return entries;
            }

            dynamic shellApplication = shell;
            folder = shellApplication.Namespace(ShellAppsFolder);

            if (folder is null)
            {
                return entries;
            }

            dynamic namespaceFolder = folder;
            items = namespaceFolder.Items();

            if (items is null)
            {
                return entries;
            }

            dynamic collection = items;
            var count = collection.Count;

            for (var index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                object? item = null;

                try
                {
                    item = collection.Item(index);

                    if (item is null)
                    {
                        continue;
                    }

                    dynamic application = item;
                    var name = application.Name as string;
                    var path = application.Path as string;
                    entries.Add(new ShellAppsFolderEntry(name, path));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Один битый элемент не должен ломать весь список.
                }
                finally
                {
                    Release(item);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // COM недоступен (урезанная среда, другой shell) — приложений Магазина просто нет.
            entries.Clear();
        }
        finally
        {
            Release(items);
            Release(folder);
            Release(shell);
        }

        return entries;
    }

    private static void Release(object? value)
    {
        if (value is null || !Marshal.IsComObject(value))
        {
            return;
        }

        try
        {
            Marshal.FinalReleaseComObject(value);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidComObjectException or COMException)
        {
            // Объект уже освобождён или не является COM-объектом.
        }
    }
}
