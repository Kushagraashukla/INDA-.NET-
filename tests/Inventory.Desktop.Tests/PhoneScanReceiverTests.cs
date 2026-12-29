using Inventory.Desktop.Services;
using Windows.Storage.Streams;

namespace Inventory.Desktop.Tests;

/// <summary>What a phone writes over Bluetooth is untrusted: only a short printable Asset ID may reach the app.</summary>
public sealed class PhoneScanReceiverTests
{
    private static IBuffer Buffer(string text)
    {
        var writer = new DataWriter();
        writer.WriteString(text);
        return writer.DetachBuffer();
    }

    [Theory]
    [InlineData("OPT/OPB/000005", "OPT/OPB/000005")]
    [InlineData("  ARM/RIF/000123 \n", "ARM/RIF/000123")]
    public void A_printable_asset_id_is_accepted_and_trimmed(string written, string expected) =>
        Assert.Equal(expected, PhoneScanReceiver.Parse(Buffer(written)));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("OPT/OPB/\u0007000005")]
    public void An_empty_or_control_character_code_is_refused(string written) =>
        Assert.Null(PhoneScanReceiver.Parse(Buffer(written)));

    [Fact]
    public void A_payload_longer_than_a_token_and_an_asset_id_is_refused() =>
        Assert.Null(PhoneScanReceiver.Parse(Buffer(new string('A', 129))));
}
