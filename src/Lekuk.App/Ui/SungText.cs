using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lekuk.App.Ui;

/// <summary>Baris lirik yang menyala bertahap selagi dinyanyikan, seperti karaoke.</summary>
/// <remarks>Hurufnya digambar sekali; yang bergerak hanya kuasnya, jadi tidak ada tata letak yang dihitung ulang di tiap frame.</remarks>
public sealed class SungText : FrameworkElement
{
    private const double Soft = 26, Unsung = 0.36;

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(SungText), Inherited());
    public static readonly DependencyProperty FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner(typeof(SungText), Inherited());
    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(SungText), Inherited());

    private static FrameworkPropertyMetadata Inherited() => new() { Inherits = true, AffectsMeasure = true, AffectsRender = true };

    private sealed record Row(FormattedText Text, double Width, TranslateTransform Edge);

    private readonly List<Row> _rows = [];
    private double _wrapped = -1;
    private string _text = "";
    private bool _reversed;
    // Lagu berjalan terus di antara dua laporan pemutar, jadi posisinya dihitung dari saat terakhir disamakan.
    private TimeSpan _at, _sung;
    private double _rate;
    private long _since;

    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public FontFamily FontFamily { get => (FontFamily)GetValue(FontFamilyProperty); set => SetValue(FontFamilyProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public int MaxLines { get; set; } = 3;
    /// <summary>Baris yang terlipat ditaruh di tengah baris yang lebih panjang.</summary>
    public bool Centered { get; set; }
    /// <summary>Batas FPS untuk gerak menyalanya; geraknya pelan, jadi tidak perlu secepat monitor.</summary>
    public int MostFps { get; set; } = 30;

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            _reversed = Direction.Of(value) == FlowDirection.RightToLeft;
            (_sung, _rate) = (TimeSpan.Zero, -1);
            _wrapped = -1;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public SungText() => FlowDirection = FlowDirection.LeftToRight; // arah hurufnya ditangani sendiri

    /// <param name="at">Sudah berapa lama baris ini dinyanyikan.</param>
    /// <param name="sung">Perkiraan lama menyanyikannya; nol berarti langsung menyala penuh.</param>
    /// <param name="rate">Laju lagunya; nol berarti sedang dijeda.</param>
    public void Sing(TimeSpan at, TimeSpan sung, double rate)
    {
        if (!Motion.IsOn) sung = TimeSpan.Zero;
        // Laporan posisi yang sedikit bergeser tidak perlu membuat nyalanya tersentak.
        if (sung == _sung && rate == _rate && (sung == TimeSpan.Zero || (Now - at).Duration() < TimeSpan.FromMilliseconds(180))) return;
        (_at, _sung, _rate, _since) = (at, sung, rate, Stopwatch.GetTimestamp());
        Light();
    }

    /// <summary>Belum dinyanyikan sama sekali.</summary>
    public void Wait() => Sing(TimeSpan.Zero, TimeSpan.FromSeconds(1), 0);

    private TimeSpan Now => _at + Stopwatch.GetElapsedTime(_since) * Math.Max(0, _rate);

    private void Light()
    {
        double total = _rows.Sum(r => r.Width), before = 0;
        double now = Now.TotalSeconds, all = _sung.TotalSeconds;
        foreach (var row in _rows)
        {
            double start = total > 0 ? all * before / total : 0, length = total > 0 ? all * row.Width / total : 0;
            before += row.Width;
            double done = length <= 0 ? 1 : Math.Clamp((now - start) / length, 0, 1);
            row.Edge.BeginAnimation(TranslateTransform.XProperty, null);
            row.Edge.X = Edge(row, done);
            if (done >= 1 || _rate <= 0) continue;
            row.Edge.Play(TranslateTransform.XProperty, new DoubleAnimation(Edge(row, 1), TimeSpan.FromSeconds(length * (1 - done) / _rate))
            {
                BeginTime = TimeSpan.FromSeconds(Math.Max(0, start - now) / _rate),
            }, MostFps);
        }
    }

    // Tepi lembutnya mulai sebelum huruf pertama dan berakhir sesudah huruf terakhir.
    private double Edge(Row row, double done) => _reversed ? row.Width - done * (row.Width + Soft) : -Soft + done * (row.Width + Soft);

    protected override Size MeasureOverride(Size available)
    {
        Wrap(available.Width);
        return new Size(_rows.Count == 0 ? 0 : _rows.Max(r => r.Width), _rows.Sum(r => r.Text.Height));
    }

    protected override Size ArrangeOverride(Size final) => final;

    private void Wrap(double room)
    {
        if (room == _wrapped && _rows.Count > 0) return;
        _wrapped = room;
        _rows.Clear();
        if (_text.Length == 0) return;
        var lines = new List<string>();
        string line = "";
        foreach (string word in _text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string longer = line.Length == 0 ? word : line + " " + word;
            if (WidthOf(longer) <= room) { line = longer; continue; }
            if (line.Length > 0) lines.Add(line);
            line = word;
            // Tulisan tanpa spasi, misalnya Jepang, dipotong di antara hurufnya.
            while (WidthOf(line) > room && lines.Count < MaxLines)
            {
                int[] parts = StringInfo.ParseCombiningCharacters(line);
                int fit = 1;
                while (fit < parts.Length - 1 && WidthOf(line[..parts[fit + 1]]) <= room) fit++;
                if (fit >= parts.Length) break;
                lines.Add(line[..parts[fit]]);
                line = line[parts[fit]..];
            }
        }
        if (line.Length > 0) lines.Add(line);
        bool cut = lines.Count > MaxLines;
        for (int i = 0; i < Math.Min(lines.Count, MaxLines); i++)
        {
            bool last = cut && i == MaxLines - 1;
            var edge = new TranslateTransform();
            var text = Shape(last ? string.Join(' ', lines.Skip(i)) : lines[i], Ink(edge));
            if (last && double.IsFinite(room)) (text.MaxTextWidth, text.MaxLineCount, text.Trimming) = (Math.Max(1, room), 1, TextTrimming.CharacterEllipsis);
            _rows.Add(new(text, last && double.IsFinite(room) ? Math.Min(room, text.WidthIncludingTrailingWhitespace) : text.WidthIncludingTrailingWhitespace, edge));
        }
        Light();
    }

    private double WidthOf(string text) => Shape(text, Brushes.Black).WidthIncludingTrailingWhitespace;

    private FormattedText Shape(string text, Brush brush) => new(text, CultureInfo.CurrentUICulture, _reversed ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        new Typeface(FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), FontSize, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private LinearGradientBrush Ink(TranslateTransform edge)
    {
        var bright = (Foreground as SolidColorBrush)?.Color ?? Colors.White;
        var dim = Color.FromArgb((byte)(bright.A * Unsung), bright.R, bright.G, bright.B);
        return new(_reversed ? dim : bright, _reversed ? bright : dim, new Point(0, 0), new Point(Soft, 0)) { MappingMode = BrushMappingMode.Absolute, Transform = edge };
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != ForegroundProperty && e.Property != FontFamilyProperty && e.Property != FontSizeProperty) return;
        _wrapped = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double y = 0, widest = _rows.Count == 0 ? 0 : _rows.Max(r => r.Width);
        foreach (var row in _rows)
        {
            // Kuas nyalanya ikut bergeser bersama hurufnya.
            if (Centered) dc.PushTransform(new TranslateTransform((widest - row.Width) / 2, 0));
            // Teks dari kanan ke kiri digambar mulai dari tepi kanannya.
            double x = !_reversed ? 0 : row.Text.MaxTextWidth > 0 ? 0 : row.Width;
            dc.DrawText(row.Text, new Point(x, y));
            if (Centered) dc.Pop();
            y += row.Text.Height;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(SungText owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => nameof(SungText);
        protected override string GetNameCore() => owner.Text;
        protected override bool IsControlElementCore() => true;
    }
}
