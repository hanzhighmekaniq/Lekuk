namespace Lekuk.Core.Docking;

/// <param name="Target">Alamat shell aplikasi, misalnya shell:AppsFolder\Chrome.</param>
/// <param name="Path">Berkas programnya bila diketahui.</param>
public sealed record KnownApp(string Name, string Target, string Path = "");

/// <summary>Mencocokkan jendela yang berjalan dengan aplikasi di Menu Mulai dan di Dock.</summary>
public sealed class AppMatch
{
    public const string Folder = @"shell:AppsFolder\";
    private readonly Dictionary<string, KnownApp> _byId = new(StringComparer.OrdinalIgnoreCase), _byPath = new(StringComparer.OrdinalIgnoreCase);

    // Program yang menjalankan program lain: jendelanya bukan milik satu aplikasi tertentu.
    private static readonly string[] Hosts = ["cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "rundll32.exe", "mmc.exe", "javaw.exe", "java.exe", "pythonw.exe", "python.exe", "control.exe", "msiexec.exe", "explorer.exe"];

    /// <summary>Identitas jendela yang punya isi Dock sendiri, misalnya profil Chrome kedua; tidak digabung ke aplikasi utamanya.</summary>
    public HashSet<string> Own { get; set => field = new(value, StringComparer.OrdinalIgnoreCase); } = [];

    public AppMatch(IEnumerable<KnownApp> apps)
    {
        foreach (var app in apps)
        {
            if (app.Target.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)) _byId.TryAdd(app.Target[Folder.Length..], app);
            if (app.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !Hosts.Contains(FileName(app.Path), StringComparer.OrdinalIgnoreCase))
            {
                // Beberapa pintasan memakai program yang sama; nama terpendek biasanya aplikasi utamanya.
                if (!_byPath.TryGetValue(app.Path, out var known) || app.Name.Length < known.Name.Length) _byPath[app.Path] = app;
            }
        }
    }

    /// <summary>Aplikasi pemilik jendela. Jendela dengan identitas yang sama masuk ke satu ikon.</summary>
    /// <param name="id">AppUserModelID jendela; kosong bila tidak ada.</param>
    public KnownApp Find(string id, string path)
    {
        path = Settled(path);
        if (id.Length > 0 && _byId.TryGetValue(id, out var app)) return app;
        if (path.Length > 0 && !Own.Contains(id) && !IsWebApp(id) && ByPath(path) is { } known) return known;
        if (IsExplorer(path) && _byId.TryGetValue("Microsoft.Windows.Explorer", out app)) return app;
        string name = System.IO.Path.GetFileNameWithoutExtension(FileName(path));
        return new(name.Length > 0 ? char.ToUpper(name[0]) + name[1..] : id, path.Length > 0 && !IsWebApp(id) && !Own.Contains(id) ? path : Folder + id, path);
    }

    /// <summary>Isi Dock untuk sebuah pintasan. Bila aplikasinya ada di Menu Mulai, dipakai alamat aplikasinya supaya jendelanya dikenali.</summary>
    /// <param name="arguments">Bila ada, pintasannya bukan aplikasi polosnya, misalnya Chrome dengan profil tertentu.</param>
    public DockItem Pin(string name, string file, string id, string target, string arguments = "")
    {
        if (id.Length > 0 && _byId.TryGetValue(id, out var app) || arguments.Length == 0 && (_byPath.TryGetValue(target, out app) || IsExplorer(target) && _byId.TryGetValue("Microsoft.Windows.Explorer", out app))) return new(DockKind.App, app.Name, app.Target);
        return new(DockKind.App, name, file) { Id = id, Program = arguments.Length == 0 && !Hosts.Contains(FileName(target), StringComparer.OrdinalIgnoreCase) ? target : "" };
    }

    /// <summary>Berkas program dari alamat shell; kosong bila tidak diketahui.</summary>
    public string PathOf(string target) => target.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) && _byId.TryGetValue(target[Folder.Length..], out var app) ? app.Path : "";

    /// <summary>Isi Dock ini mewakili aplikasi tersebut.</summary>
    public bool Is(DockItem item, KnownApp app)
    {
        if (item.Kind != DockKind.App) return false;
        if (Same(item.Target, app.Target) || item.Id.Length > 0 && Same(Folder + item.Id, app.Target)) return true;
        if (item.Arguments.Length > 0 || app.Path.Length == 0 || app.Target.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) && Own.Contains(app.Target[Folder.Length..])) return false;
        // Yang disematkan lewat berkas programnya tetap dikenali setelah aplikasinya berpindah ke folder versi baru.
        return SameProgram(item.Target, app) || SameProgram(item.Program, app) || item.Target.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)
            && _byId.TryGetValue(item.Target[Folder.Length..], out var known) && Same(known.Path, app.Path) && !IsWebApp(app.Target);
    }

    private bool SameProgram(string file, KnownApp app)
    {
        if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return Same(file, app.Path);
        file = Settled(file);
        return Same(file, app.Path) || !IsWebApp(app.Target) && (ByPath(file) is { } known ? known == app : SquirrelRoot(file) is { } root && Same(root, SquirrelRoot(app.Path) ?? "") && Same(FileName(file), FileName(app.Path)));
    }

    private KnownApp? ByPath(string path)
    {
        if (_byPath.TryGetValue(path, out var app)) return app;
        // Discord, GitHub Desktop, dan sejenisnya: programnya di folder tiap versi, sedangkan pintasannya menuju Update.exe atau program pembuka di folder induknya.
        return SquirrelRoot(path) is { } root && (_byPath.TryGetValue(root + @"\Update.exe", out app) || _byPath.TryGetValue(root + @"\" + FileName(path), out app)) ? app : null;
    }

    /// <summary>Telegram dan sejenisnya memperbarui diri selagi berjalan: program yang masih terbuka diganti namanya menjadi "Telegram.exe.old".</summary>
    private static string Settled(string path)
    {
        int name = path.LastIndexOfAny(['\\', '/']) + 1, end = path.LastIndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return end > name && end + 4 < path.Length && path[end + 4] is '.' or '~' or '_' or '-' ? path[..(end + 4)] : path;
    }

    // Aplikasi web dari Chrome dan Edge punya identitas sendiri walau programnya sama.
    private static bool IsWebApp(string id) => id.Contains("_crx_", StringComparison.Ordinal);
    private static string? SquirrelRoot(string path)
    {
        string? folder = System.IO.Path.GetDirectoryName(path);
        return folder is not null && System.IO.Path.GetFileName(folder) is { Length: > 4 } name && name.StartsWith("app-", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(name[4]) ? System.IO.Path.GetDirectoryName(folder) : null;
    }

    // Banyak pintasan di Menu Mulai membuka foldernya lewat explorer.exe; jendelanya tetap milik File Explorer.
    private static bool IsExplorer(string path) => FileName(path).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);
    private static bool Same(string a, string b) => a.Length > 0 && a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
}
