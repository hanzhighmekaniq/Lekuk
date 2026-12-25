using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Lekuk.Core.Media;

namespace Lekuk.App.Ui;

/// <summary>Lirik berjajar vertikal: baris yang dinyanyikan terang dan besar, tetangganya memudar dan buram, dan semuanya bergeser mengikuti lagu.</summary>
/// <remarks>Bergerak hanya saat barisnya berganti. Di antaranya, yang berubah hanya nyala huruf di baris itu.</remarks>
public sealed class LyricStack : Canvas
{
    private const double Rest = 0.84, Glide = 560;
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseInOut }, Settle = new QuinticEase { EasingMode = EasingMode.EaseOut };
    // Baris yang akan datang hurufnya sudah redup sendiri, yang sudah lewat masih menyala penuh.
    private static readonly double[] Coming = [1, 1, 0.72, 0.5, 0.36, 0.26], Gone = [1, 0.4, 0.26, 0.17, 0.12, 0.08];

    private sealed class Row(Border body, SungText words, SungText? shade)
    {
        public Border Body { get; } = body;
        public SungText Words { get; } = words;
        public SungText? Shade { get; } = shade;
        public ScaleTransform Scale { get; } = new(Rest, Rest);
        public TranslateTransform Place { get; } = new();
        public BlurEffect Haze { get; } = new() { Radius = 0, RenderingBias = RenderingBias.Performance };
        public double Top, Height;
        public bool Current;
    }

    private readonly Dictionary<int, Row> _rows = [];
    private (double Size, int Before, int After, bool Centered, bool Hazy, bool Shaded, Color? Ink) _look = (20, 1, 3, false, true, false, null);
    private Lyrics? _of;
    private int _index = int.MinValue;
    private Action? _again;

    public LyricStack()
    {
        ClipToBounds = true;
        SizeChanged += (_, e) => { if (e.WidthChanged) { Clear(); _again?.Invoke(); } };
    }

    /// <summary>Baris yang diklik, untuk melompat ke sana.</summary>
    public Action<TimeSpan>? Picked { get; set; }

    private double RowHeight => Math.Ceiling(_look.Size * 1.34);
    private double Gap => Math.Round(_look.Size * 0.42);
    /// <summary>Jarak baris yang dinyanyikan dari tepi atas.</summary>
    private double Anchor => _look.Before * (RowHeight * Rest + Gap);
    /// <summary>Tinggi untuk semua barisnya, dengan tempat untuk baris panjang yang terlipat dua.</summary>
    public double Span => Anchor + RowHeight * 2 + _look.After * (RowHeight * Rest + Gap);

    /// <param name="shaded">Bayangan di belakang huruf, supaya terbaca tanpa latar.</param>
    /// <param name="ink">Null berarti mengikuti warna teks di sekitarnya.</param>
    public void Dress(double size, int before, int after, bool centered, bool hazy, bool shaded, Color? ink = null)
    {
        var look = (size, before, after, centered, hazy, shaded, ink);
        if (_look == look) return;
        _look = look;
        Clear();
    }

    /// <param name="index">Baris yang sedang dinyanyikan; -1 sebelum baris pertama.</param>
    /// <param name="rate">Laju lagunya; nol berarti sedang dijeda.</param>
    /// <param name="glow">Hurufnya menyala bertahap.</param>
    public void Show(Lyrics lyrics, int index, TimeSpan position, double rate, bool glow)
    {
        _again = () => Show(lyrics, index, position, rate, glow);
        if (ActualWidth < 40) return;
        if (lyrics != _of) Clear();
        _of = lyrics;
        if (index != _index) Arrange(index);
        if (!_rows.TryGetValue(index, out var now)) return;
        if (index < 0) now.Words.Sing(TimeSpan.Zero, TimeSpan.Zero, 0);
        else now.Words.Sing(position - lyrics.Lines[index].Time, glow ? lyrics.SungFor(index) : TimeSpan.Zero, rate);
    }

    private void Clear()
    {
        Children.Clear();
        _rows.Clear();
        _index = int.MinValue;
    }

    private void Arrange(int index)
    {
        int first = Math.Max(index < 0 ? -1 : 0, index - _look.Before - 1), last = Math.Min(_of!.Lines.Count - 1, index + _look.After + 1);
        bool jump = !_rows.TryGetValue(index, out var next);
        double shift = jump ? 0 : next!.Top - Anchor;
        foreach (int old in _rows.Keys.Where(i => i < first || i > last || jump).ToList())
        {
            Children.Remove(_rows[old].Body);
            _rows.Remove(old);
        }
        var fresh = new HashSet<int>();
        for (int i = first; i <= last; i++) if (!_rows.ContainsKey(i)) { _rows[i] = Make(i); fresh.Add(i); }

        double y = Anchor;
        for (int i = index; i <= last; i++) { _rows[i].Top = y; y += _rows[i].Height * (i == index ? 1 : Rest) + Gap; }
        y = Anchor;
        for (int i = index - 1; i >= first; i--) { y -= _rows[i].Height * Rest + Gap; _rows[i].Top = y; }

        for (int i = first; i <= last; i++)
        {
            var row = _rows[i];
            int away = i - index;
            bool isNew = fresh.Contains(i);
            if (isNew) row.Place.Y = row.Top + shift;
            if (isNew && !jump) row.Body.Opacity = 0;
            // Baris di bawah menyusul sedikit belakangan, jadi geseran terasa mengalir.
            double late = jump ? 0 : Math.Clamp(away, 0, 5) * 34, time = jump ? 0 : Glide;
            Move(row.Place, TranslateTransform.YProperty, row.Top, time, late, Settle);
            Move(row.Scale, ScaleTransform.ScaleXProperty, away == 0 ? 1 : Rest, time, late, Settle);
            Move(row.Scale, ScaleTransform.ScaleYProperty, away == 0 ? 1 : Rest, time, late, Settle);
            Move(row.Body, OpacityProperty, Light(away), jump ? 260 : 420, late, Ease, isNew && jump ? 0 : null);
            Blur(row, away, time);
            // Bayangan penuh hanya untuk baris yang dinyanyikan; di belakang huruf redup, ia tampak seperti noda.
            if (row.Shade is { } shade) Move(shade, OpacityProperty, away == 0 ? 0.85 : 0.3, time, late, Ease);
            if (away < 0) row.Words.Sing(TimeSpan.Zero, TimeSpan.Zero, 0);
            else if (away > 0) row.Words.Wait();
        }
        _index = index;
    }

    private double Light(int away)
    {
        if (away > _look.After || -away > _look.Before) return 0;
        // Tanpa animasi Windows, semua hurufnya menyala penuh, jadi redupnya dari sini.
        var steps = away > 0 && Motion.IsOn ? Coming : Gone;
        return steps[Math.Min(Math.Abs(away), steps.Length - 1)];
    }

    private void Blur(Row row, int away, double time)
    {
        row.Current = away == 0;
        double radius = _look.Hazy && away != 0 ? Math.Min(6, (Math.Abs(away) - 0.25) * _look.Size * 0.075) : 0;
        if (radius > 0) row.Body.Effect = row.Haze;
        else if (row.Body.Effect is null) return;
        row.Haze.Play(BlurEffect.RadiusProperty, radius, time * 0.8, Ease, done: () => { if (row.Current) row.Body.Effect = null; });
    }

    private Row Make(int index)
    {
        string text = index >= 0 && _of!.Lines[index].Text.Length > 0 ? _of.Lines[index].Text : "♪";
        bool rtl = !_look.Centered && Direction.Of(text) == FlowDirection.RightToLeft;
        var side = _look.Centered ? HorizontalAlignment.Center : rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        SungText Words() => new() { Text = text, FontSize = _look.Size, MaxLines = 2, Centered = _look.Centered, HorizontalAlignment = side };
        var words = Words();
        if (_look.Ink is { } ink) words.Foreground = new SolidColorBrush(ink);
        var layers = new Grid();
        SungText? shade = null;
        if (_look.Shaded)
        {
            // Bayangannya diam, jadi digambar sekali walau huruf di depannya sedang menyala.
            shade = Words();
            (shade.Foreground, shade.Opacity, shade.IsHitTestVisible) = (Brushes.Black, 0.85, false);
            shade.Effect = new BlurEffect { Radius = Math.Max(6, _look.Size * 0.36), RenderingBias = RenderingBias.Performance };
            shade.CacheMode = new BitmapCache();
            shade.RenderTransform = new TranslateTransform(0, 1.5);
            shade.Sing(TimeSpan.Zero, TimeSpan.Zero, 0);
            layers.Children.Add(shade);
        }
        layers.Children.Add(words);
        var body = new Border { Child = layers, Width = ActualWidth, Background = Brushes.Transparent, RenderTransformOrigin = new Point(_look.Centered ? 0.5 : rtl ? 1 : 0, 0) };
        var row = new Row(body, words, shade);
        body.RenderTransform = new TransformGroup { Children = { row.Scale, row.Place } };
        if (Picked is not null && index >= 0)
        {
            var at = _of!.Lines[index].Time;
            body.Cursor = Cursors.Hand;
            body.MouseLeftButtonUp += (_, e) => { e.Handled = true; Picked?.Invoke(at); };
        }
        Children.Add(body);
        body.Measure(new Size(ActualWidth, double.PositiveInfinity));
        row.Height = body.DesiredSize.Height;
        return row;
    }

    // Selama animasinya menunggu giliran, nilainya harus bertahan di tempat terakhir, bukan kembali ke awal.
    private static void Move(DependencyObject target, DependencyProperty property, double to, double milliseconds, double late, IEasingFunction ease, double? from = null)
    {
        var part = (IAnimatable)target;
        double now = from ?? (double)target.GetValue(property);
        part.BeginAnimation(property, null);
        target.SetValue(property, now);
        if (now == to) return;
        part.Play(property, new DoubleAnimation(to, Motion.Time(milliseconds)) { EasingFunction = ease, BeginTime = Motion.Time(late) });
    }
}
