using System.Security.Cryptography;
using System.Text;
using Inventory.Application.Installation;

namespace Inventory.Infrastructure.Security;

/// <summary>
/// One-time setup secret kept in a file next to the database (the protected data folder of the
/// single local installation). Created by the host only while setup is pending; deleted when setup
/// succeeds. Comparison is constant-time. The secret never leaves the machine.
/// </summary>
internal sealed class FileInstallationSecret(string filePath) : IInstallationSecret
{
    public string FilePath => filePath;

    /// <summary>Creates the secret file if it does not exist yet.</summary>
    public void EnsureCreated()
    {
        if (File.Exists(filePath))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_'));
    }

    public bool Verify(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !File.Exists(filePath))
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(File.ReadAllText(filePath).Trim());
        var actual = Encoding.UTF8.GetBytes(token.Trim());
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public void Consume()
    {
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
    }
}
