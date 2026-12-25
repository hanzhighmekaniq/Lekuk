using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Lekuk.Core;
using Lekuk.Windows;

namespace Lekuk.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Mode-mode ini berjalan tanpa tampilan.
        if (args is [TaskbarHider.WatchMode, var process, var watched, var original] && int.TryParse(process, out int id)) return TaskbarHider.Watch(id, watched, original == "1");
        if (args is [TaskbarHider.RecoverMode, var recovered]) return TaskbarHider.Recover(recovered, InstanceName(recovered == DefaultFolder ? null : recovered));
        if (args is [Cleanup.QuitMode]) return Cleanup.Quit(InstanceName(CustomFolder));
        if (args is [Cleanup.Mode, ..]) return Cleanup.Run(CustomFolder ?? DefaultFolder, args.Contains(Cleanup.WithData));
        return Run();
    }

    /// <summary>Dijalankan Windows saat pengguna masuk, bukan dibuka pengguna.</summary>
    public const string StartedByWindows = "--mulai";
    /// <summary>Diikuti nomor proses lama yang ditunggu sampai selesai, dan bagian pengaturan yang dibuka lagi.</summary>
    public const string Restarted = "--lanjut";

    /// <summary>Diikuti kode bahasa yang dipilih di pemasang.</summary>
    public const string InLanguage = "--bahasa";

    /// <summary>LEKUK_DATA memindahkan folder data, misalnya untuk pengujian, dan membuat instance terpisah.</summary>
    public static string? CustomFolder { get; } = Environment.GetEnvironmentVariable("LEKUK_DATA") is { Length: > 0 } folder
        && Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) is var full && !full.Equals(DefaultFolder, StringComparison.OrdinalIgnoreCase) ? full : null;
    /// <summary>Folder data, kunci rahasia, dan catatan di registry tetap bernama Lekuk, nama lamanya, supaya data pengguna tidak hilang.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lekuk");

    /// <summary>Folder data lain berarti instance terpisah, misalnya untuk pengujian.</summary>
    public static string InstanceName(string? customFolder) => @"Local\Lekuk.Instance" + (customFolder is { Length: > 0 }
        ? "." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(customFolder)))[..16] : "");

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int Run()
    {
        // Tanggal yang ditulis tanpa budaya, misalnya kunci di basis data, harus selalu tanggal Masehi.
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = L.Gregorian(CultureInfo.CurrentCulture);
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
