using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Inventory.Desktop.Services;

/// <summary>Draws a Code 128 module pattern (from the API) as a native WPF bitmap: black bars on white, with the quiet zone a scanner needs.</summary>
public static class BarcodeBitmap
{
    /// <summary>Quiet zone on each side, in modules (the Code 128 minimum is 10).</summary>
    public const int QuietModules = 10;

    public static BitmapSource Render(string modules, int moduleWidth = 3, int height = 90)
    {
        ArgumentException.ThrowIfNullOrEmpty(modules);
        if (modules.Any(c => c is not ('0' or '1')))
        {
            throw new ArgumentException("The pattern may contain only 0 and 1.", nameof(modules));
        }

        var width = (modules.Length + 2 * QuietModules) * moduleWidth;
        var row = new byte[width];
        Array.Fill(row, (byte)255);
        for (var i = 0; i < modules.Length; i++)
        {
            if (modules[i] == '1')
            {
                Array.Fill(row, (byte)0, (QuietModules + i) * moduleWidth, moduleWidth);
            }
        }

        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Buffer.BlockCopy(row, 0, pixels, y * width, width);
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, pixels, width);
        bitmap.Freeze();
        return bitmap;
    }
}
