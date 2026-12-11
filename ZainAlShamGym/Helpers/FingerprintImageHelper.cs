using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ZainAlShamGym.Helpers;

public static class FingerprintImageHelper
{
    public static BitmapSource? ToBitmapSource(byte[]? grayscalePixels, int width, int height)
    {
        if (grayscalePixels is null || grayscalePixels.Length == 0 || width <= 0 || height <= 0)
        {
            return null;
        }

        var expectedLength = width * height;
        if (grayscalePixels.Length < expectedLength)
        {
            return null;
        }

        var bitmap = BitmapSource.Create(
            pixelWidth: width,
            pixelHeight: height,
            dpiX: 96,
            dpiY: 96,
            pixelFormat: PixelFormats.Gray8,
            palette: null,
            pixels: grayscalePixels,
            stride: width);

        bitmap.Freeze();
        return bitmap;
    }
}
