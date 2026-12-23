namespace Lekuk.Core;

public enum AlertSound { None, Bell, Soft, Rise }

/// <summary>Nada peringatan yang dibuat sendiri, sehingga tidak bergantung pada berkas suara pihak lain.</summary>
public static class Tones
{
    private const int Rate = 44100;

    /// <summary>WAV mono 16-bit. Volume 0 sampai 100.</summary>
    public static byte[] Create(AlertSound sound, int volume)
    {
        // (frekuensi, mulai detik, lama luruh, kekuatan)
        (double Hz, double Start, double Decay, double Gain)[] notes = sound switch
        {
            AlertSound.Bell => [(880, 0, 0.55, 0.6), (1320, 0.16, 0.7, 0.5), (1760, 0.16, 0.35, 0.18)],
            AlertSound.Soft => [(523.25, 0, 0.35, 0.6), (659.25, 0.12, 0.45, 0.5)],
            AlertSound.Rise => [(523.25, 0, 0.3, 0.5), (659.25, 0.14, 0.3, 0.5), (783.99, 0.28, 0.6, 0.55)],
            _ => [],
        };
        double seconds = notes.Length == 0 ? 0.05 : notes.Max(n => n.Start + n.Decay * 3.2);
        var samples = new double[(int)(seconds * Rate)];
        foreach (var (hz, start, decay, gain) in notes)
            for (int i = (int)(start * Rate); i < samples.Length; i++)
            {
                double t = i / (double)Rate - start;
                double attack = Math.Min(1, t / 0.008);
                double tone = Math.Sin(2 * Math.PI * hz * t) + 0.25 * Math.Sin(4 * Math.PI * hz * t) * Math.Exp(-t * 6);
                samples[i] += tone * gain * attack * Math.Exp(-t / decay * 2.2);
            }

        double level = Math.Pow(Math.Clamp(volume, 0, 100) / 100.0, 1.6) * 0.62;
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        int bytes = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (double s in samples) w.Write((short)(Math.Clamp(s * level, -1, 1) * short.MaxValue));
        return stream.ToArray();
    }
}
