namespace Inventory.Domain.Modules.Administration;

/// <summary>
/// Configurable terminology for one key in one language (table <c>adm_term</c>,
/// DATABASE_DESIGN T02; CR-17, CR-18).
/// </summary>
public sealed class Term
{
    /// <summary>GUID v7 primary key.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>For example <c>status.trx.POSTED</c>. Unique together with <see cref="LanguageCode"/>.</summary>
    public required string TermKey { get; set; }

    /// <summary>One of <see cref="TermLanguages"/> (provisional decision PD-09).</summary>
    public required string LanguageCode { get; set; }

    public required string TermText { get; set; }

    /// <summary>Optimistic-concurrency token, incremented on every update.</summary>
    public long RowVersion { get; set; } = 1;
}
