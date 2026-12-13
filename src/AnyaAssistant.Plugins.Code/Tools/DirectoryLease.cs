using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AnyaAssistant.Plugins.Code.Tools;

/// <summary>Удерживает каталоги без совместного доступа на удаление и изменение до окончания операции.</summary>
internal sealed class DirectoryLease : IDisposable
{
    private readonly List<SafeFileHandle> _handles = [];

    public DirectoryLease(string root, string directory, bool create)
    {
        try
        {
            Pin(root);
            foreach (var part in Path.GetRelativePath(root, directory).Split(Path.DirectorySeparatorChar))
            {
                if (part == ".") continue;
                if (part == "..") throw new UnauthorizedAccessException();
                root = Path.Combine(root, part);
                if (create) Directory.CreateDirectory(root);
                Pin(root);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Pin(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            const uint backupSemantics = 0x02000000;
            const uint openReparsePoint = 0x00200000;
            var handle = CreateFileW(path, 0x80, FileShare.Read, IntPtr.Zero, FileMode.Open,
                backupSemantics | openReparsePoint, IntPtr.Zero);
            _handles.Add(handle);
            if (handle.IsInvalid)
                throw new IOException("Не удалось зафиксировать каталог для операции.",
                    new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
        }
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new UnauthorizedAccessException("Ссылки внутри рабочей области запрещены.");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, FileShare sharing,
        IntPtr security, FileMode mode, uint flags, IntPtr template);

    public void Dispose()
    {
        foreach (var handle in _handles) handle.Dispose();
    }
}
