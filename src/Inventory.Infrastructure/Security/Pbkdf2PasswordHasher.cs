using System.Globalization;
using System.Security.Cryptography;
using Inventory.Application.Modules.Identity;

namespace Inventory.Infrastructure.Security;

/// <summary>
/// PBKDF2-HMAC-SHA512 with a random 128-bit salt (ADR-19: salted, iterated, framework-grade),
/// using only the .NET base class library. Stored format:
/// <c>PBKDF2-SHA512$&lt;iterations&gt;$&lt;salt base64&gt;$&lt;hash base64&gt;</c>. Hashes made with
/// fewer iterations than the current setting verify as <see cref="PasswordCheck.SuccessRehashNeeded"/>.
/// </summary>
internal sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    /// <summary>OWASP Password Storage Cheat Sheet recommendation for PBKDF2-HMAC-SHA512.</summary>
    public const int DefaultIterations = 210_000;

    private const string Scheme = "PBKDF2-SHA512";
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int MinimumIterations = 1_000;

    private readonly int _iterations;

    public Pbkdf2PasswordHasher()
        : this(DefaultIterations)
    {
    }

    /// <summary>Lower iteration counts are for tests only.</summary>
    internal Pbkdf2PasswordHasher(int iterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, MinimumIterations);
        _iterations = iterations;
    }

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(password, salt, _iterations);
        return string.Join('$', Scheme, _iterations.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public PasswordCheck Verify(string hash, string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var parts = hash?.Split('$');
        if (parts is not [Scheme, var iterationText, var saltText, var hashText]
            || !int.TryParse(iterationText, NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
            || iterations < MinimumIterations)
        {
            return PasswordCheck.Failed;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(saltText);
            expected = Convert.FromBase64String(hashText);
        }
        catch (FormatException)
        {
            return PasswordCheck.Failed;
        }

        if (expected.Length != HashBytes)
        {
            return PasswordCheck.Failed;
        }

        var actual = Derive(password, salt, iterations);
        if (!CryptographicOperations.FixedTimeEquals(actual, expected))
        {
            return PasswordCheck.Failed;
        }

        return iterations < _iterations ? PasswordCheck.SuccessRehashNeeded : PasswordCheck.Success;
    }

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, HashBytes);
}
