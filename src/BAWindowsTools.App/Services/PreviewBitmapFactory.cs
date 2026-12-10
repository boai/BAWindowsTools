using System.Runtime.InteropServices;

using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BAWindowsTools.App.Services;

public static class PreviewBitmapFactory
{
    public static WriteableBitmap Create(FilePreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (!preview.HasImage || preview.BgraPixels is null)
        {
            throw new ArgumentException("预览不包含图片像素。", nameof(preview));
        }

        var bitmap = new WriteableBitmap(
            new PixelSize(preview.Width, preview.Height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Unpremul);

        using var buffer = bitmap.Lock();
        var rowBytes = preview.Width * 4;
        for (var y = 0; y < preview.Height; y++)
        {
            Marshal.Copy(
                preview.BgraPixels,
                y * rowBytes,
                IntPtr.Add(buffer.Address, y * buffer.RowBytes),
                rowBytes);
        }

        return bitmap;
    }
}
