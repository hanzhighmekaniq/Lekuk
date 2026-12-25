using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Lekuk.App.Ui;
using Lekuk.Core.Chat;

namespace Lekuk.App;

public partial class SettingsWindow
{
    private void BuildChat()
    {
        var s = _settings.Current;
        Header("Tanya AI");
        Choice("Penyedia", [.. ProviderInfo.All.Select(p => (p.Name, p.Id))], s.ChatProvider, (x, v) => x.ChatProvider = v);
        Note("Modelnya dipilih di halaman Tanya AI: klik nama model di kiri atas.");

        Header("API key");
        Note("Disimpan terenkripsi di Windows Credential Manager, bukan di berkas pengaturan. Pemakaian ditagih penyedia ke akun Anda.");
        foreach (var provider in ProviderInfo.All) KeyRow(provider);

        Header("Jawaban");
        var extra = new TextBox { Text = s.ChatInstructions, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 74, MaxHeight = 160, MaxLength = 2000, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 10) }.Own();
        AutomationProperties.SetName(extra, T("Petunjuk tambahan untuk AI"));
        extra.LostKeyboardFocus += (_, _) => _settings.Update(x => x.ChatInstructions = extra.Text);
        Rows.Children.Add(new TextBlock { Text = T("Petunjuk tambahan untuk AI"), Margin = new Thickness(0, 4, 0, 6) });
        Rows.Children.Add(extra);
        Note("Contoh: jawab dengan santai, atau selalu beri contoh kode C#.");

        Header("Terjemahan");
        Choice("Terjemahkan ke", [("Bahasa tampilan", ""), .. Translation.Languages.Select(c => (Translation.Name(c, Culture), c))], s.TranslateTo, (x, v) => x.TranslateTo = v);
        Toggle("Terjemahkan sendiri saat berhenti mengetik", s.TranslateLive, (x, v) => x.TranslateLive = v);
        Note("Memakai penyedia dan model yang sama dengan Tanya AI. Bila dimatikan, tekan Enter untuk menerjemahkan.");

        Header("Privasi");
        Note("Pertanyaan dikirim langsung ke penyedia yang dipilih, tanpa server perantara. HanzDeck tidak menyimpan obrolan ke disk.");
        Note("OpenAI dan Gemini diminta tidak menyimpan percakapan. Claude Opus 5.6 mewajibkan penyimpanan 30 hari di Anthropic; pilih model lain bila itu tidak sesuai untuk Anda.");
        Note("Bila pengaman Claude menolak pertanyaan yang sebenarnya wajar, Anthropic mencoba menjawabnya dengan model pengganti.");
    }

    private void KeyRow(ProviderInfo provider)
    {
        bool saved = _app.Chat.HasKey(provider.Id);
        var panel = new WrapPanel();
        var note = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -4, 0, 8), Visibility = Visibility.Collapsed };
        if (saved)
        {
            panel.Children.Add(new TextBlock { Text = T("Tersimpan"), Opacity = 0.72, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            var remove = new Button { Content = T("Hapus") };
            AutomationProperties.SetName(remove, T("Hapus API key {0}", provider.Name));
            remove.Click += (_, _) => { _app.Chat.RemoveKey(provider.Id); Build(); };
            panel.Children.Add(remove);
            Row(provider.Name, panel, panel);
            return;
        }
        var box = new PasswordBox { Width = 196, MaxLength = 1000, VerticalAlignment = VerticalAlignment.Center };
        var save = new Button { Content = T("Simpan"), Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
        var create = new Button { Content = T("Buat"), Margin = new Thickness(8, 0, 0, 0), ToolTip = provider.KeyPage };
        AutomationProperties.SetName(save, T("Simpan API key {0}", provider.Name));
        AutomationProperties.SetName(create, T("Buat API key di situs {0}", provider.Name));
        box.PasswordChanged += (_, _) => save.IsEnabled = box.Password.Length > 0;
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && save.IsEnabled) Save(); };
        save.Click += (_, _) => Save();
        create.Click += (_, _) => Shell.Open(provider.KeyPage);
        panel.Children.Add(box);
        panel.Children.Add(save);
        panel.Children.Add(create);
        Row(provider.Name, panel, box);
        AutomationProperties.SetName(box, T("API key {0}", provider.Name));
        Rows.Children.Add(note);

        async void Save()
        {
            panel.IsEnabled = false;
            note.Visibility = Visibility.Visible;
            note.Text = T("Memeriksa kunci ke {0}.", provider.Name);
            string? problem = await _app.Chat.SaveKeyAsync(provider.Id, box.Password);
            panel.IsEnabled = true;
            if (_app.Chat.HasKey(provider.Id))
            {
                // Kunci pertama yang dimasukkan sekaligus menentukan penyedianya.
                if (!_app.Chat.IsReady) _app.Chat.Use(provider.Id);
                Build();
                if (problem is not null) Say(problem);
            }
            else note.Text = problem;
        }
    }
}
