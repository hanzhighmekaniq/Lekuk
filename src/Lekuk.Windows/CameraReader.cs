using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace Lekuk.Windows;

public enum CameraState { Off, Starting, Running, NoCamera, Denied, Busy }

/// <param name="Pixels">BGRA, baris demi baris dari atas.</param>
public sealed record CameraFrame(int Width, int Height, byte[] Pixels);

/// <summary>Membaca gambar kamera hanya di memori. Kamera menyala sejak <see cref="StartAsync"/> sampai <see cref="StopAsync"/>.</summary>
public sealed class CameraReader(Action<CameraFrame> arrived)
{
    private readonly SemaphoreSlim _gate = new(1);
    private MediaCapture? _capture;
    private MediaFrameReader? _reader;

    public async Task<CameraState> StartAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_reader is not null) return CameraState.Running;
            var groups = await MediaFrameSourceGroup.FindAllAsync();
            var pick = groups.SelectMany(g => g.SourceInfos.Select(i => (Group: g, Info: i)))
                .Where(x => x.Info.SourceKind == MediaFrameSourceKind.Color && x.Info.MediaStreamType is MediaStreamType.VideoPreview or MediaStreamType.VideoRecord)
                .OrderBy(x => x.Info.MediaStreamType == MediaStreamType.VideoPreview ? 0 : 1).FirstOrDefault();
            if (pick.Info is null) return CameraState.NoCamera;
            try { return await OpenAsync(pick.Group, pick.Info, MediaCaptureSharingMode.ExclusiveControl); }
            catch (UnauthorizedAccessException) { Release(); return CameraState.Denied; }
            catch (Exception)
            {
                // Kamera yang sedang dipakai aplikasi lain kadang masih bisa dibaca bersama.
                Release();
                try { return await OpenAsync(pick.Group, pick.Info, MediaCaptureSharingMode.SharedReadOnly); }
                catch (UnauthorizedAccessException) { Release(); return CameraState.Denied; }
                catch (Exception) { Release(); return CameraState.Busy; }
            }
        }
        finally { _gate.Release(); }
    }

    public async Task StopAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_reader is { } reader) { reader.FrameArrived -= OnFrame; await reader.StopAsync(); }
            Release();
        }
        finally { _gate.Release(); }
    }

    private async Task<CameraState> OpenAsync(MediaFrameSourceGroup group, MediaFrameSourceInfo info, MediaCaptureSharingMode sharing)
    {
        _capture = new();
        await _capture.InitializeAsync(new()
        {
            SourceGroup = group, SharingMode = sharing, MemoryPreference = MediaCaptureMemoryPreference.Cpu, StreamingCaptureMode = StreamingCaptureMode.Video,
        });
        var source = _capture.FrameSources[info.Id];
        if (sharing == MediaCaptureSharingMode.ExclusiveControl)
        {
            // Resolusi kecil sudah cukup untuk membaca warna dan jauh lebih hemat.
            var format = source.SupportedFormats.Where(f => f.VideoFormat.Width >= 480 && f.FrameRate is { Denominator: > 0 } r && r.Numerator / r.Denominator is >= 10 and <= 31)
                .OrderBy(f => f.VideoFormat.Width * f.VideoFormat.Height).ThenBy(f => f.Subtype == MediaEncodingSubtypes.Nv12 ? 0 : 1).FirstOrDefault();
            if (format is not null) await source.SetFormatAsync(format);
        }
        _reader = await _capture.CreateFrameReaderAsync(source, MediaEncodingSubtypes.Argb32);
        _reader.FrameArrived += OnFrame;
        if (await _reader.StartAsync() == MediaFrameReaderStartStatus.Success) return CameraState.Running;
        throw new InvalidOperationException("Kamera tidak mau memulai.");
    }

    private void OnFrame(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        using var frame = sender.TryAcquireLatestFrame();
        if (frame?.VideoMediaFrame?.SoftwareBitmap is not { } bitmap) return;
        try
        {
            if (bitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || bitmap.BitmapAlphaMode == BitmapAlphaMode.Straight)
            {
                var converted = SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                bitmap.Dispose();
                bitmap = converted;
            }
            var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyToBuffer(pixels.AsBuffer());
            arrived(new(bitmap.PixelWidth, bitmap.PixelHeight, pixels));
        }
        finally { bitmap.Dispose(); }
    }

    private void Release()
    {
        _reader?.Dispose();
        _capture?.Dispose();
        (_reader, _capture) = (null, null);
    }
}
