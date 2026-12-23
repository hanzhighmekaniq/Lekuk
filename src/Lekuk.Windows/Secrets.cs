using System.Runtime.InteropServices;
using System.Text;

namespace Lekuk.Windows;

/// <summary>Rahasia seperti API key disimpan di Windows Credential Manager, bukan di berkas pengaturan.</summary>
/// <param name="scope">Membedakan data pengujian dari data asli.</param>
public sealed class Secrets(string scope)
{
    private const int Generic = 1, LocalMachine = 2, NotFound = 1168, MaxBytes = 2560;

    private string Target(string name) => $"{scope}/{name}";

    public string? Read(string name)
    {
        if (!CredRead(Target(name), Generic, 0, out nint found)) return null;
        try
        {
            var c = Marshal.PtrToStructure<CREDENTIAL>(found);
            if (c.BlobSize == 0) return null;
            var bytes = new byte[c.BlobSize];
            Marshal.Copy(c.Blob, bytes, 0, bytes.Length);
            return Encoding.Unicode.GetString(bytes);
        }
        finally { CredFree(found); }
    }

    public bool Write(string name, string value)
    {
        var bytes = Encoding.Unicode.GetBytes(value);
        if (bytes.Length > MaxBytes) return false;
        var blob = Marshal.AllocCoTaskMem(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var c = new CREDENTIAL { Type = Generic, TargetName = Target(name), UserName = "Lekuk", Blob = blob, BlobSize = (uint)bytes.Length, Persist = LocalMachine };
            return CredWrite(ref c, 0);
        }
        finally
        {
            Marshal.Copy(new byte[bytes.Length], 0, blob, bytes.Length);
            Marshal.FreeCoTaskMem(blob);
        }
    }

    /// <summary>Menghapus semua rahasia di cakupan ini.</summary>
    public void DeleteAll()
    {
        if (!CredEnumerate($"{scope}/*", 0, out int count, out nint list)) return;
        try
        {
            for (int i = 0; i < count; i++)
                CredDelete(Marshal.PtrToStructure<CREDENTIAL>(Marshal.ReadIntPtr(list, i * nint.Size)).TargetName, Generic, 0);
        }
        finally { CredFree(list); }
    }

    public bool Delete(string name) => CredDelete(Target(name), Generic, 0) || Marshal.GetLastWin32Error() == NotFound;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags, Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint BlobSize;
        public nint Blob;
        public uint Persist, AttributeCount;
        public nint Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredReadW")] private static extern bool CredRead(string target, int type, int flags, out nint credential);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredWriteW")] private static extern bool CredWrite(ref CREDENTIAL credential, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredDeleteW")] private static extern bool CredDelete(string target, int type, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CredEnumerateW")] private static extern bool CredEnumerate(string filter, int flags, out int count, out nint list);
    [DllImport("advapi32.dll")] private static extern void CredFree(nint buffer);
}
