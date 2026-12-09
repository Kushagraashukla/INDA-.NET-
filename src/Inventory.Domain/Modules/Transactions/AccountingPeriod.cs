namespace Inventory.Domain.Modules.Transactions;

/// <summary>Accounting/reporting period of a unit's books (table <c>trx_accounting_period</c>, T31).</summary>
public sealed class AccountingPeriod
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UnitId { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public string StatusCode { get; set; } = PeriodStatuses.Open;

    public DateTime? ClosedAt { get; set; }

    public Guid? ClosedByUserId { get; set; }

    public long RowVersion { get; set; } = 1;

    public bool Covers(DateOnly date) => StartDate <= date && date <= EndDate;
}
