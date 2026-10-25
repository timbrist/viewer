using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ZXing;

namespace OpenIPC.Viewer.App.Services;

// Decode with SkiaSharp (already used by the viewer) and pass a plain RGBA
// buffer to ZXing. Keeping this adapter binding-free avoids pulling a second
// image stack into the application solely for QR import.
public static class QrImageDecoder
{
    public static Task<string?> DecodeAsync(string imagePath, CancellationToken ct = default) =>
        Task.Run(() => Decode(imagePath, ct), ct);

    private static string? Decode(string imagePath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var image = SKBitmap.Decode(imagePath)
            ?? throw new InvalidDataException($"Unsupported or invalid image: {imagePath}");
        using var rgba = image.Copy(SKColorType.Rgba8888)
            ?? throw new InvalidDataException($"Could not convert image to RGBA: {imagePath}");
        ct.ThrowIfCancellationRequested();

        var reader = new BarcodeReaderGeneric();
        var result = reader.Decode(
            rgba.Bytes,
            rgba.Width,
            rgba.Height,
            RGBLuminanceSource.BitmapFormat.RGBA32);
        return result?.Text;
    }
}
