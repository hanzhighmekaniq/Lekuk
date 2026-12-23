using System.Windows.Threading;

namespace Lekuk.App.Ui;

/// <summary>Pekerjaan gambar WPF di luar thread tampilan.</summary>
/// <remarks>
/// Menggambar dengan WPF membuat jendela tersembunyi di thread yang dipakai. Thread dari <see cref="Task.Run(Action)"/> tidak pernah
/// menjawab pesan ke jendela itu, sehingga Windows menunggu lama saat keluar akun. Thread di sini selalu menjawab.
/// </remarks>
public static class Painter
{
    private static readonly Dispatcher[] Threads = [Start(), Start()];
    private static int _turn;

    public static Task<T> Run<T>(Func<T> work) => Threads[(Interlocked.Increment(ref _turn) & int.MaxValue) % Threads.Length].InvokeAsync(work).Task;

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() => { ready.SetResult(Dispatcher.CurrentDispatcher); Dispatcher.Run(); }) { IsBackground = true, Name = "Gambar" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    }
}
