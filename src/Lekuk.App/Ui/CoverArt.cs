using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lekuk.App.Ui;

/// <summary>Sampul lagu yang berganti dengan memudar, bukan melompat.</summary>
public sealed class CoverArt : Grid
{
    private readonly ImageBrush _new = new() { Stretch = Stretch.UniformToFill }, _old = new() { Stretch = Stretch.UniformToFill };
    private readonly Border _front, _back;

    public CoverArt()
    {
        // Gambar tidak pernah ikut dibalik di bahasa yang dibaca dari kanan.
        (FlowDirection, IsHitTestVisible) = (FlowDirection.LeftToRight, false);
        (_back, _front) = (new() { Background = _old }, new() { Background = _new });
        Children.Add(_back);
        Children.Add(_front);
    }

    public CornerRadius CornerRadius
    {
        get => _front.CornerRadius;
        set => _front.CornerRadius = _back.CornerRadius = value;
    }

    public ImageSource? Source
    {
        get => _new.ImageSource;
        set
        {
            var before = _new.ImageSource;
            if (ReferenceEquals(before, value)) return;
            _new.ImageSource = value;
            if (!IsVisible || !Motion.IsOn || before is null && value is null)
            {
                _old.ImageSource = null;
                _front.BeginAnimation(OpacityProperty, null);
                return;
            }
            _old.ImageSource = before;
            // Tanpa sampul baru, yang lama memudar dan memperlihatkan ikon di belakangnya.
            if (value is null) _back.Play(OpacityProperty, 0, 260, from: 1, done: Settle);
            else
            {
                _back.BeginAnimation(OpacityProperty, null);
                _front.Play(OpacityProperty, 1, 340, from: 0, done: Settle);
            }

            void Settle() { if (ReferenceEquals(_new.ImageSource, value)) _old.ImageSource = null; }
        }
    }
}
