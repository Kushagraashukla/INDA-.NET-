namespace Inventory.Application.Modules.Identity;

/// <summary>Result of checking a password against a stored hash.</summary>
public enum PasswordCheck
{
    Failed,
    Success,

    /// <summary>Correct, but the hash uses outdated parameters and should be replaced.</summary>
    SuccessRehashNeeded,
}

/// <summary>Salted, iterated password hashing (ADR-19). Plaintext passwords are never stored.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    PasswordCheck Verify(string hash, string password);
}
