// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Platform.Files;

/// <summary>Файловые операции ОС: корзина и показ объекта в проводнике/файловом менеджере.</summary>
public sealed class PlatformFileSystem : IFileSystemService
{
    private const uint FoDelete = 3;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    public Task MoveToTrashAsync(string fullPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = ValidateExisting(fullPath);
        string root = Path.GetPathRoot(path) ?? string.Empty;
        if (path.Equals(root, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Нельзя переместить корень файловой системы в корзину.", nameof(fullPath));

        if (OperatingSystem.IsWindows())
            MoveToWindowsRecycleBin(path);
        else if (OperatingSystem.IsLinux())
            MoveToLinuxTrash(path);
        else
            throw new PlatformNotSupportedException("Корзина поддерживается только в Windows и Linux.");

        return Task.CompletedTask;
    }

    public Task RevealAsync(string fullPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = ValidateExisting(fullPath);
        var start = new System.Diagnostics.ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        if (OperatingSystem.IsWindows())
        {
            string target = Directory.Exists(path) ? path : Path.GetDirectoryName(path)!;
            start.FileName = "explorer.exe";
            start.ArgumentList.Add("/select,");
            start.ArgumentList.Add(target);
        }
        else if (OperatingSystem.IsLinux())
        {
            start.FileName = "xdg-open";
            start.ArgumentList.Add(Directory.Exists(path) ? path : Path.GetDirectoryName(path)!);
        }
        else
        {
            throw new PlatformNotSupportedException("Проводник поддерживается только в Windows и Linux.");
        }

        using var process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("Не удалось открыть файловый менеджер.");
        return Task.CompletedTask;
    }

    private static string ValidateExisting(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            throw new ArgumentException("Не указан путь.", nameof(fullPath));
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        if (!File.Exists(path) && !Directory.Exists(path))
            throw new FileNotFoundException("Файл или каталог не найден.", path);
        return path;
    }

    [SupportedOSPlatform("windows")]
    private static void MoveToWindowsRecycleBin(string path)
    {
        var operation = new ShFileOpStruct
        {
            wFunc = FoDelete,
            pFrom = path + "\0",
            fFlags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi
        };
        int result = SHFileOperationW(ref operation);
        if (result != 0)
            throw new IOException(
                "Не удалось переместить объект в корзину.",
                new Win32Exception(result));
    }

    private static void MoveToLinuxTrash(string path)
    {
        string home = Environment.GetEnvironmentVariable("HOME")
            ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(home))
            throw new InvalidOperationException("Не удалось определить домашний каталог для корзины.");
        string dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } configured
            ? configured
            : Path.Combine(home, ".local", "share");
        string trashRoot = Path.Combine(dataHome, "Trash");
        string filesDirectory = Path.Combine(trashRoot, "files");
        string infoDirectory = Path.Combine(trashRoot, "info");
        Directory.CreateDirectory(filesDirectory);
        Directory.CreateDirectory(infoDirectory);

        string originalName = Path.GetFileName(path);
        string candidate = originalName;
        int suffix = 1;
        while (File.Exists(Path.Combine(filesDirectory, candidate)) ||
               Directory.Exists(Path.Combine(filesDirectory, candidate)) ||
               File.Exists(Path.Combine(infoDirectory, candidate + ".trashinfo")))
            candidate = $"{originalName}.{suffix++}";

        string destination = Path.Combine(filesDirectory, candidate);
        string infoPath = Path.Combine(infoDirectory, candidate + ".trashinfo");
        string encoded = Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.OrdinalIgnoreCase);
        string deletionDate = DateTimeOffset.Now.ToString(
            "yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        File.WriteAllText(
            infoPath,
            $"[Trash Info]\nPath={encoded}\nDeletionDate={deletionDate}\n",
            new UTF8Encoding(false));

        try
        {
            try
            {
                if (Directory.Exists(path)) Directory.Move(path, destination);
                else File.Move(path, destination);
            }
            catch (IOException)
            {
                if (Directory.Exists(path))
                {
                    CopyDirectory(path, destination);
                    Directory.Delete(path, recursive: true);
                }
                else
                {
                    File.Copy(path, destination, overwrite: false);
                    File.Delete(path);
                }
            }
        }
        catch
        {
            File.Delete(infoPath);
            throw;
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(source, file);
            string target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: false);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
    private static extern int SHFileOperationW(ref ShFileOpStruct fileOp);
}
