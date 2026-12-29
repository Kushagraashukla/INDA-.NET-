using System.Windows.Media;
using Inventory.Desktop.Services;
using Inventory.Infrastructure.Barcodes;
using ZXing;
using ZXing.Common;

namespace Inventory.Desktop.Tests;

/// <summary>The WPF bitmap drawn from the API's Code 128 pattern must decode back to the exact Asset ID.</summary>
public sealed class BarcodeBitmapTests
{
    [Theory]
    [InlineData("RFL/INS/000001")]
    [InlineData("ARM/RIF/000123")]
    public void The_wpf_bitmap_decodes_to_the_exact_asset_id(string assetId)
    {
        var barcode = new ZXingCode128Encoder().Encode(assetId);

        var bitmap = BarcodeBitmap.Render(barcode.Modules);

        Assert.Equal(PixelFormats.Gray8, bitmap.Format);
        Assert.True(bitmap.IsFrozen);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth, 0);
        var source = new RGBLuminanceSource(pixels, bitmap.PixelWidth, bitmap.PixelHeight, RGBLuminanceSource.BitmapFormat.Gray8);
        var hints = new Dictionary<DecodeHintType, object> { [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { BarcodeFormat.CODE_128 } };

        var result = new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints);

        Assert.Equal(assetId, result?.Text);
    }

    [Fact]
    public void A_pattern_with_other_characters_is_refused()
    {
        Assert.Throws<ArgumentException>(() => BarcodeBitmap.Render("10x1"));
        Assert.Throws<ArgumentException>(() => BarcodeBitmap.Render(string.Empty));
    }
}
