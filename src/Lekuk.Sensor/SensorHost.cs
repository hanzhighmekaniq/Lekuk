using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;

namespace Lekuk.Sensor;

/// <summary>Layanan Windows yang mengirim satu baris angka kepada siapa pun yang membuka salurannya, lalu menutupnya.</summary>
/// <remarks>Salurannya satu arah. Tidak ada perintah atau data dari luar yang dibaca, karena layanan ini berjalan dengan hak penuh.</remarks>
public sealed class SensorHost : ServiceBase
{
    public const string Name = "HanzDeckSensor";

    public SensorHost() => ServiceName = Name;

    // Thread latar ikut berakhir bersama prosesnya saat layanan dihentikan.
    protected override void OnStart(string[] args) => new Thread(() => Serve(Name, new Fans().Read)) { IsBackground = true }.Start();

    public static void Serve(string pipe, Func<string> read)
    {
        string line = "";
        Stopwatch? age = null;
        while (true)
        {
            try
            {
                using var stream = new NamedPipeServerStream(pipe, PipeDirection.Out, 4, PipeTransmissionMode.Byte, PipeOptions.None, 0, 256, Access());
                stream.WaitForConnection();
                // Diminta sesering apa pun, firmware-nya ditanya paling banyak sekali per detik.
                if (age is null || age.ElapsedMilliseconds > 1000)
                {
                    try { line = read(); }
                    catch (Exception) { line = ""; }
                    age = Stopwatch.StartNew();
                }
                byte[] text = Encoding.ASCII.GetBytes(line + "\n");
                stream.Write(text, 0, text.Length);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        }
    }

    private static PipeSecurity Access()
    {
        var access = new PipeSecurity();
        using var self = WindowsIdentity.GetCurrent();
        access.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        access.AddAccessRule(new PipeAccessRule(self.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        access.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.Read, AccessControlType.Allow));
        return access;
    }
}
