using System.Text;
using ZXing;
using ZXing.OneD;

namespace Inventory.Desktop.Services;

/// <summary>Encodes the pairing text as a Code 128 module pattern (<c>1</c> = bar), drawn by <see cref="BarcodeBitmap"/> like every other barcode.</summary>
public static class PairingBarcode
{
    public static string Modules(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        var row = new Code128Writer().encode(text, BarcodeFormat.CODE_128, 0, 1);
        var sb = new StringBuilder(row.Width);
        for (var x = 0; x < row.Width; x++)
        {
            sb.Append(row[x, 0] ? '1' : '0');
        }

        return sb.ToString();
    }
}
