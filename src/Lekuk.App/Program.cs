using System.IO;
using System.Security.Cryptography;
using System.Text;
using Lekuk.Windows;

namespace Lekuk.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Dua mode ini berjalan tanpa tampilan, jadi WPF tidak ikut dimuat.
        if (args is [TaskbarHider.WatchMode, var process, var watched] && int.TryParse(process, out int id)) return TaskbarHider.Watch(id, watched);
        if (args is [TaskbarHider.RecoverMode, var recovered]) return TaskbarHider.Recover(recovered, InstanceName(recovered == DefaultFolder ? null : recovered));
        return Run();
    }

    public static string DefaultFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lekuk");

    /// <summary>Folder data lain berarti instance terpisah, misalnya untuk pengujian.</summary>
    public static string InstanceName(string? customFolder) => @"Local\Lekuk.Instance" + (customFolder is { Length: > 0 }
        ? "." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(customFolder)))[..16] : "");

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int Run()
    {
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
