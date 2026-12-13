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
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string name, uint type, uint flags, out IntPtr pointer);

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
}
