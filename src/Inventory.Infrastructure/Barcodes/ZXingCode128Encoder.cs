using System.Text;
using Inventory.Application.Modules.Inventory;
using ZXing;
using ZXing.Common;
using ZXing.OneD;

namespace Inventory.Infrastructure.Barcodes;

/// <summary>Code 128 encoding with ZXing.Net (managed, offline). Produces the bar pattern only; drawing is the client's job.</summary>
public sealed class ZXingCode128Encoder : IBarcodeEncoder
{
    public Code128Barcode Encode(string payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        if (payload.Any(c => c is < ' ' or > '~'))
        {
            throw new ArgumentException("A Code 128 payload here must be printable ASCII.", nameof(payload));
        }

        // width/height 0: ZXing returns the minimal one-row pattern, one module per column, including its own 10-module quiet zones.
        // Code 128 starts and ends with a bar, so trimming the outer spaces leaves the bare symbol; the client draws the quiet zone.
        var matrix = new Code128Writer().encode(payload, BarcodeFormat.CODE_128, 0, 0, null);
        var row = new StringBuilder(matrix.Width);
        for (var x = 0; x < matrix.Width; x++)
        {
            row.Append(matrix[x, 0] ? '1' : '0');
        }

        return new Code128Barcode(payload, row.ToString().Trim('0'));
    }
}
