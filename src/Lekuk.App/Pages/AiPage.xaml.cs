using System.Windows;
using System.Windows.Media;
using Lekuk.App.Ui;
using Lekuk.Core;

namespace Lekuk.App.Pages;

public partial class AiPage : PageView
{
    private sealed record Item(string Project, string Detail, string Elapsed, string Tasks, Brush Color);

    private List<Item> _items = [];

    public AiPage(AppServices app) : base(app)
    {
        InitializeComponent();
        Connect.Click += (_, _) => AiConnectDialog.Toggle(App.Ai, null);
        App.Ai.StateChanged += _ => Refresh();
        App.Ai.ConnectionChanged += Refresh;
    }

    public override void Refresh()
    {
        var now = DateTimeOffset.Now;
        var items = App.Ai.Sessions.Ordered().Select(x => new Item(
            x.Project.Length > 0 ? x.Project : "Claude Code", AiText.Detail(x, now),
            x.State == AiState.Working ? AiText.Elapsed(now - x.TurnStarted) : T("{0} lalu", AiText.Elapsed(now - x.StateSince)),
            x.TasksTotal > 0 ? T("{0}/{1} tugas", x.TasksDone, x.TasksTotal) : "", StateColor(x.State))).ToList();
        if (!items.SequenceEqual(_items)) List.ItemsSource = _items = items;

        Empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Connect.Visibility = App.Ai.Connection == AiConnection.NotConnected ? Visibility.Visible : Visibility.Collapsed;
        (EmptyTitle.Text, EmptyText.Text) = App.Ai.Connection switch
        {
            AiConnection.NotConnected => (T("Pantau Claude Code dari sini"), T("Lihat sesi yang bekerja, butuh izin, atau sudah selesai.")),
            AiConnection.PortBusy => (T("Tidak bisa menerima status"), T("Port {0} dipakai aplikasi lain. Tutup aplikasi itu, lalu buka ulang HanzDeck.", ClaudeHooks.Port)),
            _ => (T("Belum ada sesi"), T("Sesi Claude Code muncul di sini begitu ada aktivitas.")),
        };
    }

    public static Brush StateColor(AiState state) => state switch
    {
        AiState.Working => Theme.Blue,
        AiState.NeedsPermission or AiState.NeedsReply => Theme.Orange,
        AiState.Done => Theme.Green,
        AiState.Failed => Theme.Red,
        _ => Theme.Gray,
    };
}
