namespace Lekuk.Core;

/// <summary>Mengatur kapan notch tipis atau minimal melebar sebentar untuk memperlihatkan isinya.</summary>
public sealed class Glancer
{
    private DateTime? _next;
    private DateTime _until;
    private int _every;

    public bool IsGlancing { get; private set; }

    /// <param name="every">Jarak antar intipan dalam menit; 0 berarti tidak mengintip.</param>
    public bool Update(DateTime now, int every)
    {
        if (every == 0) { (_next, IsGlancing, _every) = (null, false, 0); return false; }
        if (_next is null || every != _every || _next > now.AddMinutes(every)) (_next, _every) = (now.AddMinutes(every), every); // juga setelah jam komputer dimundurkan
        if (IsGlancing && now >= _until) (IsGlancing, _next) = (false, now.AddMinutes(every));
        else if (!IsGlancing && now >= _next) (IsGlancing, _until) = (true, now + NotchRules.GlanceTime);
        return IsGlancing;
    }
}
