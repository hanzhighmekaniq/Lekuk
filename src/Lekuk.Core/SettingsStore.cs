namespace Lekuk.Core;

public sealed class SettingsStore(string path)
{
    private readonly JsonFile<AppSettings> _file = new(path);

    public AppSettings Load() => _file.Load().Normalize();
    public bool TrySave(AppSettings settings) => _file.TrySave(settings);
}
