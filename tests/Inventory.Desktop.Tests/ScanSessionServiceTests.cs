using Inventory.Desktop.Services;

namespace Inventory.Desktop.Tests;

/// <summary>The pairing between a phone and one desktop workflow: unguessable, short-lived, single-use, one user, one operation.</summary>
public sealed class ScanSessionServiceTests
{
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero));
    private readonly UserSession _user = new();
    private readonly ScanSessionService _service;

    public ScanSessionServiceTests()
    {
        _user.Start(Guid.NewGuid(), "nco", DateTime.UtcNow);
        _service = new ScanSessionService(_clock, _user);
    }

    [Fact]
    public void A_valid_token_delivers_the_asset_id_once()
    {
        var session = _service.Open(ScanOperation.Issue, Guid.NewGuid());
        (ScanSession Session, string AssetId)? received = null;
        _service.Scanned += (_, scan) => received = scan;

        Assert.Equal(ScanSubmitResult.Accepted, _service.Submit($"{session.Token}|RFL/AK4/000033"));

        Assert.Equal("RFL/AK4/000033", received!.Value.AssetId);
        Assert.Same(session, received.Value.Session);
        Assert.Equal(ScanSubmitResult.AlreadyUsed, _service.Submit($"{session.Token}|RFL/AK4/000034"));
    }

    [Theory]
    [InlineData("wrong-token|RFL/AK4/000033")]
    [InlineData("|RFL/AK4/000033")]
    [InlineData("a|b|c")]
    public void An_unknown_token_or_malformed_payload_is_rejected(string payload)
    {
        _service.Open(ScanOperation.Issue, null);
        Assert.Equal(ScanSubmitResult.Invalid, _service.Submit(payload));
    }

    [Fact]
    public void A_token_cannot_be_used_after_it_expires()
    {
        var session = _service.Open(ScanOperation.Return, null);
        _clock.Advance(ScanSessionService.Lifetime + TimeSpan.FromSeconds(1));

        Assert.Equal(ScanSubmitResult.Expired, _service.Submit($"{session.Token}|RFL/AK4/000033"));
        Assert.Null(_service.Current);
        Assert.Equal(ScanSubmitResult.Invalid, _service.Submit($"{session.Token}|RFL/AK4/000033"));
    }

    [Fact]
    public void A_cancelled_session_and_a_replaced_session_no_longer_accept_scans()
    {
        var first = _service.Open(ScanOperation.Issue, null);
        var second = _service.Open(ScanOperation.Issue, null);
        Assert.Equal(ScanSubmitResult.Invalid, _service.Submit($"{first.Token}|RFL/AK4/000033"));

        _service.Cancel();
        Assert.Equal(ScanSubmitResult.Invalid, _service.Submit($"{second.Token}|RFL/AK4/000033"));
    }

    [Fact]
    public void A_session_opened_by_one_user_is_dead_once_another_user_is_signed_in()
    {
        var session = _service.Open(ScanOperation.Issue, null);
        _user.Start(Guid.NewGuid(), "someone.else", DateTime.UtcNow);

        Assert.Equal(ScanSubmitResult.Invalid, _service.Submit($"{session.Token}|RFL/AK4/000033"));
    }

    [Fact]
    public void An_implausible_asset_id_is_refused_and_does_not_use_up_the_session()
    {
        var session = _service.Open(ScanOperation.Issue, null);

        Assert.Equal(ScanSubmitResult.Invalid, _service.Submit($"{session.Token}|"));
        Assert.Equal(ScanSubmitResult.Invalid, _service.Submit($"{session.Token}|{new string('A', 65)}"));
        Assert.Equal(ScanSubmitResult.Accepted, _service.Submit($"{session.Token}|RFL/AK4/000033"));
    }

    [Fact]
    public void A_bare_asset_id_is_the_awaited_scan_only_while_a_session_is_open_and_only_once()
    {
        Assert.Equal(ScanSubmitResult.NoSession, _service.Submit("RFL/AK4/000033"));

        string? got = null;
        _service.Scanned += (_, s) => got = s.AssetId;
        _service.Open(ScanOperation.Issue, null);
        Assert.Equal(ScanSubmitResult.Accepted, _service.Submit("RFL/AK4/000033"));
        Assert.Equal("RFL/AK4/000033", got);
        Assert.Equal(ScanSubmitResult.NoSession, _service.Submit("RFL/AK4/000033"));
    }

    [Fact]
    public void Tokens_are_unpredictable_and_the_pairing_barcode_carries_only_the_token_and_operation()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => _service.Open(ScanOperation.Return, Guid.NewGuid()).Token).ToHashSet();
        Assert.Equal(50, tokens.Count);

        var session = _service.Open(ScanOperation.Issue, Guid.NewGuid());
        Assert.Equal($"INDA:{session.Token}:I", _service.PairingCode(session));
        Assert.Matches("^[A-Za-z0-9_-]{22}$", session.Token);
    }

    [Fact]
    public void Opening_a_session_announces_it_so_the_connected_phone_can_start_its_camera()
    {
        ScanSession? announced = null;
        _service.Opened += (_, s) => announced = s;
        var session = _service.Open(ScanOperation.Return, Guid.NewGuid());
        Assert.Same(session, announced);
    }

    [Fact]
    public void Opening_a_session_requires_a_signed_in_user()
    {
        var anonymous = new ScanSessionService(_clock, new UserSession());
        Assert.Throws<InvalidOperationException>(() => anonymous.Open(ScanOperation.Issue, null));
    }
}

internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

public sealed class PairingBarcodeTests
{
    [Fact]
    public void The_pairing_text_is_drawn_as_a_code128_pattern_that_reads_back_exactly()
    {
        var text = "INDA:Ab3_-xYz0123456789ABcd:I";
        var modules = PairingBarcode.Modules(text);
        Assert.Matches("^[01]+$", modules);

        var width = modules.Length;
        var luminance = new ZXing.RGBLuminanceSource(
            Enumerable.Range(0, 20).SelectMany(_ => modules.SelectMany(c => c == '1' ? new byte[] { 0, 0, 0 } : new byte[] { 255, 255, 255 })).ToArray(),
            width, 20, ZXing.RGBLuminanceSource.BitmapFormat.RGB24);
        var result = new ZXing.OneD.Code128Reader().decode(new ZXing.BinaryBitmap(new ZXing.Common.HybridBinarizer(luminance)));
        Assert.Equal(text, result.Text);
    }
}
