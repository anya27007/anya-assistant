using System.Runtime.InteropServices;
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Infrastructure.Security;

public sealed class WindowsSecretStore : ISecretStore
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public uint Flags, Type;
        public IntPtr Target, Comment;
        public long LastWritten;
        public uint Size;
        public IntPtr Blob;
        public uint Persist;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string name, uint type, uint flags, out IntPtr pointer);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CredWriteW(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    public string? Read(string target)
    {
        if (!OperatingSystem.IsWindows()) return null;
        if (!CredReadW(target, 1, 0, out var pointer))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == 1168) return null;
            throw new System.ComponentModel.Win32Exception(error);
        }
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            return Marshal.PtrToStringUni(credential.Blob, checked((int)credential.Size / 2));
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public void Write(string target, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        ArgumentException.ThrowIfNullOrEmpty(value);
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Диспетчер учётных данных Windows недоступен.");

        IntPtr targetPointer = Marshal.StringToHGlobalUni(target);
        IntPtr blobPointer = Marshal.StringToHGlobalUni(value);
        try
        {
            var credential = new Credential
            {
                Type = 1,
                Target = targetPointer,
                Size = checked((uint)(value.Length * sizeof(char))),
                Blob = blobPointer,
                Persist = 2
            };

            // CRED_PERSIST_LOCAL_MACHINE = 2: секрет переживает перезапуск процесса.
            if (!CredWriteW(ref credential, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            Marshal.FreeHGlobal(blobPointer);
            Marshal.FreeHGlobal(targetPointer);
        }
    }

    public void Delete(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        if (!OperatingSystem.IsWindows()) return;
        if (CredDeleteW(target, 1, 0)) return;

        int error = Marshal.GetLastWin32Error();
        if (error != 1168)
            throw new System.ComponentModel.Win32Exception(error);
    }
}
