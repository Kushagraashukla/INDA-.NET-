namespace Inventory.Application.Modules.Inventory;

/// <summary>Read-only port for the Individual Weapon Register and record.</summary>
public interface IWeaponData
{
    /// <summary>Owner unit of the item's current holding, else of its latest ledger entry; null if it never entered stock.</summary>
    Task<Guid?> ScopeUnitAsync(Guid serializedItemId, CancellationToken cancellationToken);

    /// <summary>True when the item is held in a store of <paramref name="viewingUnitId"/> or of a unit above it (a company reading what its battalion holds for it).</summary>
    Task<bool> HeldWithinScopeOfAsync(Guid serializedItemId, Guid viewingUnitId, CancellationToken cancellationToken);

    /// <summary>The record without holder periods and audit (those are derived/guarded by the caller); null if unknown.</summary>
    Task<WeaponRecord?> GetAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WeaponAuditEntry>> AuditAsync(Guid serializedItemId, CancellationToken cancellationToken);

    Task<IReadOnlyList<WeaponRow>> ListAsync(Guid ownerUnitId, string? text, Guid? itemTypeId, CancellationToken cancellationToken);
}
