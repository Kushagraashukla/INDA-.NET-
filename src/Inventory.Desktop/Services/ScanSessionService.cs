using System.Security.Cryptography;
using System.Text;

namespace Inventory.Desktop.Services;

public enum ScanOperation
{
    Issue,
    Return,
}

/// <summary>What happened to a payload a phone submitted.</summary>
public enum ScanSubmitResult
{
    /// <summary>Valid token, valid code: the desktop workflow receives the Asset ID.</summary>
    Accepted,

    /// <summary>A bare Asset ID without a token (the plain "open this weapon" scan, not part of a workflow).</summary>
    NoSession,

    /// <summary>Unknown token, wrong user, or a malformed payload or code.</summary>
    Invalid,

    Expired,

    /// <summary>This session already delivered its scan; a new scan needs a new session.</summary>
    AlreadyUsed,
}

/// <summary>One scan session: opaque token, one user, one operation, one soldier, short life, one scan.</summary>
public sealed class ScanSession(string token, ScanOperation operation, Guid userId, Guid? soldierId, DateTimeOffset expiresAt)
{
    public string Token { get; } = token;

    public ScanOperation Operation { get; } = operation;

    public Guid UserId { get; } = userId;

    public Guid? SoldierId { get; } = soldierId;

    public DateTimeOffset ExpiresAt { get; } = expiresAt;

    public bool Used { get; internal set; }
}

/// <summary>
/// The desktop side of "Scan &amp; Issue" and "Scan &amp; Return". A session is created for the signed-in user and one operation; its token is
/// random and unguessable, lives a few minutes, accepts exactly one scan and dies on sign-out or cancel. The token is only a pairing secret: it
/// never authorises an issue or return (the user confirms on the desktop and the API re-checks everything).
/// </summary>
public sealed class ScanSessionService(TimeProvider clock, UserSession user)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(3);
    public const int MaxAssetIdLength = 64;
    public const int MinAssetIdLength = 3;

    private readonly Lock _gate = new();
    private ScanSession? _current;

    /// <summary>Raised (on the calling thread) with the session and the Asset ID of an accepted scan.</summary>
    public event EventHandler<(ScanSession Session, string AssetId)>? Scanned;

    /// <summary>Raised after a new session has started (so it can be announced to the connected phone).</summary>
    public event EventHandler<ScanSession>? Opened;

    /// <summary>Raised when <see cref="Cable"/> changes (always on the UI thread).</summary>
    public event EventHandler? CableChanged;

    /// <summary>Whether a phone is plugged in by USB cable (shown beside the scan buttons).</summary>
    public CableState Cable
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                CableChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public ScanSession? Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>Starts a new session, ending any earlier one (only one scan is ever awaited).</summary>
    public ScanSession Open(ScanOperation operation, Guid? soldierId)
    {
        var userId = user.UserId ?? throw new InvalidOperationException("Sign in first.");
        var session = new ScanSession(NewToken(), operation, userId, soldierId, clock.GetUtcNow() + Lifetime);
        lock (_gate)
        {
            _current = session;
        }

        Opened?.Invoke(this, session);
        return session;
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _current = null;
        }
    }

    /// <summary>The text of the pairing barcode (Code 128): <c>INDA:token:I|R</c>. The phone scans it to join this session.</summary>
    public string PairingCode(ScanSession session) =>
        $"INDA:{session.Token}:{(session.Operation == ScanOperation.Issue ? "I" : "R")}";

    /// <summary>A payload from the phone: <c>token|assetId</c>. A bare Asset ID (no token) is reported as <see cref="ScanSubmitResult.NoSession"/>.</summary>
    public ScanSubmitResult Submit(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return ScanSubmitResult.Invalid;
        }

        var parts = payload.Split('|');
        if (parts.Length == 1)
        {
            // A bare Asset ID while this user has a scan waiting (Scan & Issue / Return) is that scan; otherwise it just opens the weapon record.
            // The phone is already paired over the encrypted Bluetooth link, so it does not have to carry the token.
            var bare = payload.Trim();
            lock (_gate)
            {
                if (_current is not { Used: false } open || open.UserId != user.UserId || clock.GetUtcNow() > open.ExpiresAt || !IsPlausibleAssetId(bare))
                {
                    return ScanSubmitResult.NoSession;
                }

                open.Used = true;
                Scanned?.Invoke(this, (open, bare));
                return ScanSubmitResult.Accepted;
            }
        }

        if (parts.Length != 2)
        {
            return ScanSubmitResult.Invalid;
        }

        var assetId = parts[1].Trim();
        ScanSession session;
        lock (_gate)
        {
            if (_current is not { } current || !SameToken(current.Token, parts[0]) || user.UserId != current.UserId)
            {
                return ScanSubmitResult.Invalid;
            }

            if (clock.GetUtcNow() > current.ExpiresAt)
            {
                _current = null;
                return ScanSubmitResult.Expired;
            }

            if (current.Used)
            {
                return ScanSubmitResult.AlreadyUsed;
            }

            if (!IsPlausibleAssetId(assetId))
            {
                return ScanSubmitResult.Invalid;
            }

            current.Used = true;
            session = current;
        }

        Scanned?.Invoke(this, (session, assetId));
        return ScanSubmitResult.Accepted;
    }

    /// <summary>The length and character checks only; whether the weapon exists is decided by the register.</summary>
    public static bool IsPlausibleAssetId(string? text) =>
        text is { Length: >= MinAssetIdLength and <= MaxAssetIdLength } && !text.Any(char.IsControl) && text.Trim() == text;

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool SameToken(string expected, string given) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given));
}
