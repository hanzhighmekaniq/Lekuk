using System.IO;
using System.Windows;
using Lekuk.Core;

namespace Lekuk.App;

public static class AiConnectDialog
{
    public static void Toggle(AiMonitor ai, Window? owner)
    {
        bool connect = ai.Connection == AiConnection.NotConnected;
        string question = connect
            ? T("Lekuk akan menambahkan {0} hook ke:", ClaudeHooks.Events.Length) + $"\n{AiMonitor.SettingsFile}\n\n" +
              T("Pengaturan lain tidak diubah dan cadangannya dibuat dulu. Lekuk hanya menampilkan status; isi prompt dan kode tidak disimpan.") +
              "\n\n" + T("Hubungkan sekarang?")
            : T("Lepas hook Lekuk dari:") + $"\n{AiMonitor.SettingsFile}\n\n" + T("Pengaturan lain tidak diubah.");
        if (Show(question, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        try
        {
            string? backup = connect ? ai.Connect() : ai.Disconnect();
            Show((connect ? T("Claude Code terhubung. Bila sesi yang sudah terbuka belum muncul, mulai ulang sesi itu.")
                    : T("Hook Lekuk sudah dilepas."))
                + (backup is null ? "" : "\n\n" + T("Cadangan:") + "\n" + backup), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            Show(T("Tidak ada yang diubah.") + "\n" + ex.Message, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        MessageBoxResult Show(string text, MessageBoxButton buttons, MessageBoxImage image) => owner is null
            ? MessageBox.Show(text, "Lekuk", buttons, image)
            : MessageBox.Show(owner, text, "Lekuk", buttons, image);
    }
}
