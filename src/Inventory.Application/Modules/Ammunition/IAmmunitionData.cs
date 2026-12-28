using Inventory.Domain.Modules.Ammunition;

namespace Inventory.Application.Modules.Ammunition;

/// <summary>Persistence and read models of the Ammunition Accounts module. <c>Find…</c> methods that feed a change return tracked entities.</summary>
public interface IAmmunitionData
{
    void Add(object entity);

    Task<AmmunitionAccount?> FindAccountAsync(Guid id, CancellationToken cancellationToken);

    Task<AmmunitionAccount?> FindAccountByKeyAsync(Guid unitId, Guid itemTypeId, string lotReference, CancellationToken cancellationToken);

    Task<AmmunitionRequirement?> FindRequirementAsync(Guid id, CancellationToken cancellationToken);

    Task<AmmunitionReconciliation?> FindReconciliationAsync(Guid id, CancellationToken cancellationToken);

    Task<AmmunitionEntry?> FindEntryOfRequirementAsync(Guid requirementId, string kindCode, CancellationToken cancellationToken);

    /// <summary>True when the item type is an active lot-tracked consumable (<c>ItemType.IsAmmunition</c>) in one of the configured ammunition categories or their sub-categories.</summary>
    Task<bool> IsAmmunitionTypeAsync(Guid itemTypeId, IReadOnlyCollection<string> categoryCodes, CancellationToken cancellationToken);

    /// <summary>Sum of the account's entries (receipts, returns and transfers in, less issues and transfers out).</summary>
    Task<int> BalanceAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Requirements of the account that are issued, acknowledged or accounted but not yet reconciled (tracked).</summary>
    Task<IReadOnlyList<AmmunitionRequirement>> OpenRequirementsOfAccountAsync(Guid accountId, CancellationToken cancellationToken);

    Task<int> CountDocumentsAsync(string ownerKind, Guid ownerId, CancellationToken cancellationToken);

    Task<bool> OpenDuplicateRequirementExistsAsync(Guid unitId, Guid itemTypeId, string authorityReference, DateOnly activityDate, int quantity, Guid submittedByUserId, CancellationToken cancellationToken);

    Task<string> NextNumberAsync(string prefix, int year, CancellationToken cancellationToken);

    Task<int> SumEntriesAsync(Guid requirementId, string kindCode, CancellationToken cancellationToken);

    // ---- read models ----
    Task<IReadOnlyList<AmmTypeItem>> TypesAsync(IReadOnlyCollection<string> categoryCodes, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmPerson>> PeopleHoldingAsync(string permissionCode, Guid unitId, IReadOnlyCollection<Guid> unitAncestors, DateOnly date, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmRequirementItem>> RequirementsAsync(IReadOnlyCollection<Guid>? unitScope, CancellationToken cancellationToken);

    Task<AmmRequirementDetail?> RequirementDetailAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmAccountItem>> AccountsAsync(IReadOnlyCollection<Guid>? unitScope, CancellationToken cancellationToken);

    Task<AmmAccountDetail?> AccountDetailAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmReconciliationItem>> ReconciliationsAsync(IReadOnlyCollection<Guid>? unitScope, CancellationToken cancellationToken);

    Task<AmmReconciliationDetail?> ReconciliationDetailAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<AmmEntryItem>> EntriesOfAccountAsync(Guid accountId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> UnitAndDescendantIdsAsync(Guid unitId, CancellationToken cancellationToken);

    Task<AmmOverview> OverviewAsync(IReadOnlyCollection<Guid> unitScope, Guid userId, CancellationToken cancellationToken);

    /// <summary>Number of the open W7 discrepancy of an escalated reconciliation of the account, or null when none is unresolved.</summary>
    Task<string?> OpenDiscrepancyOfAccountAsync(Guid accountId, CancellationToken cancellationToken);
}
