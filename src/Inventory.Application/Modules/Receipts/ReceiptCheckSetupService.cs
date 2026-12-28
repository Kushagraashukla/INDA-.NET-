using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Domain.Modules.Receipts;

namespace Inventory.Application.Modules.Receipts;

/// <summary>
/// The board checks of a unit. The three recommended checks (documents, consignor's authority, physical items) are the starting list; the unit may add,
/// edit and retire checks in Unit Settings. A receipt copies the active list when it is registered, so changing the list never alters a receipt already registered.
/// </summary>
public sealed class ReceiptCheckSetupService(IReceiptData data, IAccessControl access, IUnitOfWork unitOfWork, IClock clock)
{
    public const int MaxChecks = 12;
    public const int MaxTitle = 100;
    public const int MaxDescription = 300;

    private static readonly (string Code, string Title)[] Recommended =
    [
        (ReceiptCheckCodes.Documents, "Documents"),
        (ReceiptCheckCodes.ConsignorAuthority, "Consignor's authority"),
        (ReceiptCheckCodes.PhysicalItems, "Physical items"),
    ];

    /// <summary>The unit's active checks (the recommended three when the unit has not saved a list of its own).</summary>
    public async Task<IReadOnlyList<CheckDefinitionView>> GetAsync(Guid unitId, CancellationToken cancellationToken)
    {
        if (!await HasAsync(PermissionCatalog.SettingsManage, unitId, cancellationToken).ConfigureAwait(false))
        {
            await access.DemandAsync(PermissionCatalog.ReceiptRegister, unitId, cancellationToken).ConfigureAwait(false);
        }

        var saved = await data.DefinitionsAsync(unitId, true, cancellationToken).ConfigureAwait(false);
        return saved.Count > 0
            ? saved.Select(d => new CheckDefinitionView(d.Id, d.CheckCode, d.Title, d.Description, d.IsMandatory, d.SortOrder)).ToList()
            : Recommended.Select((r, i) => new CheckDefinitionView(null, r.Code, r.Title, null, true, i + 1)).ToList();
    }

    public Task SetAsync(SetCheckDefinitions command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await access.DemandAsync(PermissionCatalog.SettingsManage, command.UnitId, ct).ConfigureAwait(false);
            var user = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
            var wanted = command.Checks ?? [];
            Guard.Rule(wanted.Count is >= 1 and <= MaxChecks, "rcp.checks.count", $"A board needs between 1 and {MaxChecks} checks.");
            foreach (var c in wanted)
            {
                var title = Guard.Required(c.Title, "Each check's title");
                Guard.Rule(title.Length <= MaxTitle, "rcp.checks.title", $"A check's title is at most {MaxTitle} characters.");
                Guard.Rule((c.Description?.Trim().Length ?? 0) <= MaxDescription, "rcp.checks.description", $"A check's description is at most {MaxDescription} characters.");
            }

            Guard.Rule(wanted.Select(c => c.Title.Trim().ToUpperInvariant()).Distinct().Count() == wanted.Count, "rcp.checks.duplicate", "Two checks have the same title.");
            Guard.Rule(wanted.Any(c => c.IsMandatory), "rcp.checks.mandatory", "At least one check must be mandatory.");

            await EnsureDefaultsAsync(command.UnitId, user, ct).ConfigureAwait(false);
            var existing = await data.DefinitionsAsync(command.UnitId, false, ct).ConfigureAwait(false);
            Guard.Rule(wanted.Where(c => c.Id is not null).Select(c => c.Id).Distinct().Count() == wanted.Count(c => c.Id is not null), "rcp.checks.duplicate", "A check is listed twice.");
            foreach (var c in wanted.Where(c => c.Id is not null))
            {
                Guard.Rule(existing.Any(e => e.Id == c.Id), "rcp.checks.unknown", "A check in the list does not belong to this unit.");
            }

            var now = clock.UtcNow;
            var order = 0;
            var next = existing.Count(e => e.CheckCode.StartsWith("CUSTOM-", StringComparison.Ordinal)) + 1;
            foreach (var c in wanted)
            {
                order++;
                var title = c.Title.Trim();
                if (c.Id is { } id)
                {
                    var row = existing.First(e => e.Id == id);
                    row.Title = title;
                    row.Description = Guard.Optional(c.Description);
                    row.IsMandatory = c.IsMandatory;
                    row.SortOrder = order;
                    row.IsActive = true;
                }
                else
                {
                    data.Add(new CheckDefinition
                    {
                        UnitId = command.UnitId, CheckCode = $"CUSTOM-{next++:0000}", Title = title, Description = Guard.Optional(c.Description),
                        IsMandatory = c.IsMandatory, SortOrder = order, CreatedByUserId = user, CreatedAt = now,
                    });
                }
            }

            foreach (var gone in existing.Where(e => e.IsActive && wanted.All(c => c.Id != e.Id)))
            {
                gone.IsActive = false;
            }

            await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
            return true;
        }, cancellationToken);
    }

    /// <summary>Gives a unit that has no list yet the three recommended checks. No permission check: callers are already authorized and inside a write transaction.</summary>
    internal async Task EnsureDefaultsAsync(Guid unitId, Guid userId, CancellationToken ct)
    {
        if ((await data.DefinitionsAsync(unitId, false, ct).ConfigureAwait(false)).Count > 0)
        {
            return;
        }

        var order = 0;
        foreach (var (code, title) in Recommended)
        {
            data.Add(new CheckDefinition { UnitId = unitId, CheckCode = code, Title = title, IsMandatory = true, SortOrder = ++order, CreatedByUserId = userId, CreatedAt = clock.UtcNow });
        }

        await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Copies the unit's active checks onto the receipt (called once, when the receipt is registered).</summary>
    internal async Task SnapshotAsync(ExpectedReceipt receipt, Guid userId, CancellationToken ct)
    {
        await EnsureDefaultsAsync(receipt.UnitId, userId, ct).ConfigureAwait(false);
        foreach (var d in await data.DefinitionsAsync(receipt.UnitId, true, ct).ConfigureAwait(false))
        {
            data.Add(new ReceiptCheckDef
            {
                ReceiptId = receipt.Id, DefinitionId = d.Id, CheckCode = d.CheckCode, Title = d.Title, Description = d.Description, IsMandatory = d.IsMandatory, SortOrder = d.SortOrder,
            });
        }
    }

    private async Task<bool> HasAsync(string permission, Guid unitId, CancellationToken ct)
    {
        try
        {
            await access.DemandAsync(permission, unitId, ct).ConfigureAwait(false);
            return true;
        }
        catch (AccessDeniedException)
        {
            return false;
        }
    }
}
