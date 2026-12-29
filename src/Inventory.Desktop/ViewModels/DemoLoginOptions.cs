namespace Inventory.Desktop.ViewModels;

/// <summary>
/// Demonstration-only quick sign-in (config section <c>DemoLogin</c>). When enabled the sign-in screen offers a list of demo
/// accounts and signs in with the shared demo password, so nobody types it. The API still checks the password; nothing on the
/// server is bypassed. Keep <c>Enabled</c> false in any real delivery.
/// </summary>
public sealed class DemoLoginOptions
{
    public bool Enabled { get; set; }

    public string Password { get; set; } = string.Empty;

    public List<DemoAccount> Accounts { get; set; } = [];
}

public sealed record DemoAccount(string Username, string Label)
{
    public override string ToString() => Label;
}
