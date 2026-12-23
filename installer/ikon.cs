#:property TargetFramework=net10.0-windows
#:property UseWPF=true
#:property PublishAot=false
#:property TreatWarningsAsErrors=false
// Menggambar ikon Lekuk dan gambar installernya: dotnet run installer/ikon.cs -- <keluaran.ico> <folder gambar installer>
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

var thread = new Thread(() => { Draw(args[0]); Wizard(args[1]); });
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();

static void Draw(string path)
{
    int[] sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
    var images = sizes.Select(Png).ToArray();
    using var file = new BinaryWriter(File.Create(path));
    file.Write((short)0); file.Write((short)1); file.Write((short)sizes.Length);
    int at = 6 + 16 * sizes.Length;
    for (int i = 0; i < sizes.Length; i++)
    {
        file.Write((byte)(sizes[i] % 256)); file.Write((byte)(sizes[i] % 256)); file.Write((short)0);
        file.Write((short)1); file.Write((short)32); file.Write(images[i].Length); file.Write(at);
        at += images[i].Length;
    }
    foreach (var image in images) file.Write(image);
}

static void Wizard(string folder)
{
    File.WriteAllBytes(Path.Combine(folder, "kecil.png"), Png(128));
    // Sisi kiri halaman terakhir: pojok layar dengan notch di tepi atasnya.
    const double wide = 328, high = 628;
    var drawing = new DrawingVisual();
    using (var dc = drawing.RenderOpen())
    {
        var all = new Rect(0, 0, wide, high);
        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1C, 0x24, 0x5C), Color.FromRgb(0x3E, 0x4F, 0xB0), new Point(0.2, 0), new Point(0.9, 1)), null, all);
        dc.DrawRectangle(new RadialGradientBrush(Color.FromArgb(0xB0, 0x86, 0xA0, 0xF5), Color.FromArgb(0, 0x86, 0xA0, 0xF5)) { Center = new Point(0, 1), GradientOrigin = new Point(0, 1), RadiusX = 1.1, RadiusY = 0.6 }, null, all);
        dc.PushTransform(new TranslateTransform(wide / 2 - 105, 0));
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x0A)), null, Geometry.Parse("M-10,0 H220 C212,0 210,3 210,10 V34 C210,48 202,56 188,56 H22 C8,56 0,48 0,34 V10 C0,3 -2,0 -10,0 Z"));
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)), null, new Point(30, 28), 7, 7);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xE0, 0xF5, 0xF5, 0xF7)), null, new Rect(72, 23, 66, 10), 5, 5);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x80, 0xF5, 0xF5, 0xF7)), null, new Rect(166, 23, 22, 10), 5, 5);
        dc.Pop();
    }
    File.WriteAllBytes(Path.Combine(folder, "samping.png"), Encode(drawing, (int)wide, (int)high));
}

static byte[] Png(int size)
{
    // Pada ukuran kecil tepinya dirapatkan ke piksel dan tandanya diperbesar supaya tetap terbaca.
    bool small = size <= 24;
    double edge = small ? 0 : Math.Round(size * 0.05), side = size - 2 * edge, wide = Math.Round(side * (small ? 0.72 : 0.6)), high = wide * 16 / 30;
    var mark = Geometry.Parse("M0,0 H30 V3 H27 C25,3 24,4 24,6 V9 C24,13.5 21,16 17,16 H13 C9,16 6,13.5 6,9 V6 C6,4 5,3 3,3 H0 Z").Clone();
    mark.Transform = new MatrixTransform(wide / 30, 0, 0, wide / 30, Math.Round((size - wide) / 2), Math.Round((size - high) / 2));
    var drawing = new DrawingVisual();
    using (var dc = drawing.RenderOpen())
    {
        dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x32, 0x32, 0x3A), Color.FromRgb(0x14, 0x14, 0x18), 90), null, new Rect(edge, edge, side, side), side * 0.25, side * 0.25);
        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)), null, mark);
    }
    return Encode(drawing, size, size);
}

static byte[] Encode(DrawingVisual drawing, int width, int height)
{
    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
    bitmap.Render(drawing);
    var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
    using var memory = new MemoryStream();
    encoder.Save(memory);
    return memory.ToArray();
}
