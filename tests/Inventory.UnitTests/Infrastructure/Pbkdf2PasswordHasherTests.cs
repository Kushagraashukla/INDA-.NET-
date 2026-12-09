using Inventory.Application.Modules.Identity;
using Inventory.Infrastructure.Security;

namespace Inventory.UnitTests.Infrastructure;

public sealed class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new(2_000);

    [Fact]
    public void Hash_is_salted_and_never_contains_the_password()
    {
        var first = _hasher.Hash("Secret-Pass-1");
        var second = _hasher.Hash("Secret-Pass-1");

        Assert.NotEqual(first, second);
        Assert.DoesNotContain("Secret-Pass-1", first, StringComparison.Ordinal);
        Assert.Matches(@"^PBKDF2-SHA512\$2000\$[A-Za-z0-9+/=]{24}\$[A-Za-z0-9+/=]{44}$", first);
    }

    [Fact]
    public void Correct_password_verifies_and_a_wrong_one_fails()
    {
        var hash = _hasher.Hash("Secret-Pass-1");

        Assert.Equal(PasswordCheck.Success, _hasher.Verify(hash, "Secret-Pass-1"));
        Assert.Equal(PasswordCheck.Failed, _hasher.Verify(hash, "secret-pass-1"));
    }

    [Fact]
    public void Hash_with_fewer_iterations_asks_for_a_rehash()
    {
        var weak = new Pbkdf2PasswordHasher(1_000).Hash("Secret-Pass-1");

        Assert.Equal(PasswordCheck.SuccessRehashNeeded, _hasher.Verify(weak, "Secret-Pass-1"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plaintext")]
    [InlineData("PBKDF2-SHA512$abc$AAAA$AAAA")]
    [InlineData("PBKDF2-SHA512$10$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("PBKDF2-SHA512$2000$not-base64$AAAA")]
    [InlineData("MD5$2000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    public void Malformed_or_foreign_hashes_fail_without_throwing(string stored)
    {
        Assert.Equal(PasswordCheck.Failed, _hasher.Verify(stored, "Secret-Pass-1"));
    }

    [Fact]
    public void Production_hasher_uses_the_recommended_iteration_count()
    {
        var hash = new Pbkdf2PasswordHasher().Hash("Secret-Pass-1");

        Assert.StartsWith($"PBKDF2-SHA512${Pbkdf2PasswordHasher.DefaultIterations}$", hash, StringComparison.Ordinal);
        Assert.True(Pbkdf2PasswordHasher.DefaultIterations >= 210_000);
    }
}
