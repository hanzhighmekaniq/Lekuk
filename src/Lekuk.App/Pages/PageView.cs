using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lekuk.Core;

namespace Lekuk.App.Pages;

/// <summary>Dasar setiap halaman notch.</summary>
public abstract class PageView(AppServices app) : UserControl
{
    protected AppServices App { get; } = app;

    /// <summary>Benar selama halaman ini terlihat di notch yang terbuka.</summary>
    public bool IsShown { get; private set; }

    /// <summary>Ukuran notch saat halaman ini terbuka, termasuk baris navigasi.</summary>
    public Size PageSize => new(PageWidth, PageHeight);

    /// <summary>Lebarnya sama untuk semua halaman notch; hanya panel di pojok layar yang memakai lebar lain.</summary>
    protected virtual double PageWidth => NotchRules.PanelWidth;

    /// <summary>Tingginya mengikuti isi.</summary>
    public virtual double PageHeight => 208;

    /// <summary>Halaman minta ukurannya dibaca ulang.</summary>
    public event Action? ResizeRequested;

    public void SetShown(bool shown)
    {
        if (IsShown == shown) return;
        IsShown = shown;
        if (shown) OnShown(); else OnHidden();
    }

    /// <summary>Dipanggil saat tampil dan setiap detik selama tampil.</summary>
    public virtual void Refresh() { }
    protected virtual void OnShown() { }
    /// <summary>Halaman dipilih langsung oleh pengguna, bukan sekadar ikut terbuka.</summary>
    public virtual void OnSelected() { }
    protected virtual void OnHidden() { }

    /// <summary>Menampilkan peringatan milik halaman ini, atau menutupnya bila null.</summary>
    /// <param name="done">Dipanggil setelah pengguna menanggapinya.</param>
    public virtual void Announce(Alert? alert, Action done) { }

    /// <returns>Benar bila Esc sudah dipakai halaman, misalnya untuk membatalkan perubahan.</returns>
    public virtual bool OnEscape() => false;

    /// <summary>Tinggi seluruh isi sebuah bagian, juga yang sedang digulir atau belum tampil.</summary>
    protected static double Tall(UIElement part)
    {
        part.Measure(new Size(NotchRules.PanelWidth - 48, double.PositiveInfinity));
        // Pengukuran ini bukan ukuran yang diberikan induknya, jadi induknya harus mengukur ulang.
        (VisualTreeHelper.GetParent(part) as UIElement)?.InvalidateMeasure();
        return part.DesiredSize.Height;
    }

    protected void RequestResize() => ResizeRequested?.Invoke();
}
