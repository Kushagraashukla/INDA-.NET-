using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Receipts;

namespace Inventory.Application.Modules.Receipts;

/// <summary>Receipt list and workspace. Readable by those who view the unit's stock or work on receipts there; actions are worked out per user.</summary>
public sealed class ReceiptQueries(IReceiptData data, IIdentityData identity, IAccessControl access, IClock clock)
{
    private static readonly string[] ReadPermissions =
        [PermissionCatalog.StockView, PermissionCatalog.ReceiptRegister, PermissionCatalog.ReceiptEnter, PermissionCatalog.ReceiptAccept, PermissionCatalog.ReceiptCustody];

    public async Task<IReadOnlyList<ReceiptListItem>> ListAsync(ReceiptListFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await DemandReadAsync(filter.UnitId, cancellationToken).ConfigureAwait(false);
        return await data.ListAsync(filter, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ReceiptDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.DetailAsync(id, cancellationToken).ConfigureAwait(false), "Receipt", id);
        await DemandReadAsync(detail.UnitId, cancellationToken).ConfigureAwait(false);
        var user = await access.GetActiveUserIdAsync(cancellationToken).ConfigureAwait(false);
        var person = (await identity.FindUserAsync(user, cancellationToken).ConfigureAwait(false))?.PersonId;
        var canRegister = await HasAsync(PermissionCatalog.ReceiptRegister, detail.UnitId, cancellationToken).ConfigureAwait(false);
        var canEnter = await HasAsync(PermissionCatalog.ReceiptEnter, detail.UnitId, cancellationToken).ConfigureAwait(false);
        var isMember = person is not null && detail.Members.Any(m => m.PersonId == person);

        var blockers = new List<string>();
        var actions = new List<string>();
        var open = detail.StatusCode == ReceiptStatuses.Expected;
        if (open && detail.Board is null)
        {
            blockers.Add("NO_BOARD");
            if (canRegister)
            {
                actions.Add(ReceiptActions.AssignBoard);
            }
        }

        var sheet = detail.CheckSheet ?? [];
        var pending = detail.Pending ?? [];
        if (open && detail.Board is not null)
        {
            if (sheet.SelectMany(c => c.Decisions).Any(d => d.ResultCode == ReceiptCheckResults.Fail))
            {
                blockers.Add("CHECK_FAILED");
            }

            foreach (var p in pending)
            {
                blockers.Add($"PENDING|{p.MemberName} ({p.Roles}): {string.Join(", ", p.MissingChecks)}");
            }

            if (isMember)
            {
                actions.Add(ReceiptActions.RecordCheck);
                if (blockers.Count == 0 && sheet.Count > 0)
                {
                    actions.Add(ReceiptActions.Certify);
                }
            }
        }

        if (detail.StatusCode == ReceiptStatuses.Certified && canEnter)
        {
            actions.Add(ReceiptActions.PrepareVoucher);
            if (detail.DocumentId is not null)
            {
                actions.Add(ReceiptActions.CompleteVoucher);
            }
        }

        if (detail.StatusCode == ReceiptStatuses.Drafted && detail.AcceptedAt is null && await HasAsync(PermissionCatalog.ReceiptAccept, detail.UnitId, cancellationToken).ConfigureAwait(false))
        {
            actions.Add(ReceiptActions.Accept);
        }

        if (detail.StatusCode == ReceiptStatuses.Drafted && detail.AcceptedAt is not null && detail.CustodyAt is null
            && await HasAsync(PermissionCatalog.ReceiptCustody, detail.UnitId, cancellationToken).ConfigureAwait(false))
        {
            actions.Add(ReceiptActions.TakeCustody);
        }

        if (canRegister && (detail.StatusCode is ReceiptStatuses.Expected or ReceiptStatuses.Certified || (detail.StatusCode == ReceiptStatuses.Drafted && detail.AcceptedAt is null)))
        {
            actions.Add(ReceiptActions.Cancel);
        }

        var mine = sheet.Select(c => c with { Decisions = c.Decisions.Select(d => d with { IsMine = person is not null && d.PersonId == person }).ToList() }).ToList();
        var canAttach = canRegister && ReceiptDocumentService.IsOpenForAttachments(detail.StatusCode, detail.AcceptedAt);
        var attachments = (detail.Attachments ?? []).Select(a => a with { CanRemove = canAttach }).ToList();
        return detail with { Blockers = blockers, Actions = actions, CheckSheet = mine, Attachments = attachments };
    }

    /// <summary>One attachment's bytes, for anyone who may read the receipt (a removed document is gone).</summary>
    public async Task<ReceiptAttachmentFile> GetAttachmentAsync(Guid receiptId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var receipt = Guard.Found(await data.FindAsync(receiptId, cancellationToken).ConfigureAwait(false), "Receipt", receiptId);
        await DemandReadAsync(receipt.UnitId, cancellationToken).ConfigureAwait(false);
        var file = Guard.Found(await data.FindAttachmentAsync(receiptId, attachmentId, cancellationToken).ConfigureAwait(false), "Document", attachmentId);
        Guard.Rule(file.RemovedAt is null, "rcp.attachment.removed", "This document has been removed.");
        return new ReceiptAttachmentFile(file.FileName, file.ContentType, file.Content, file.Sha256);
    }

    /// <summary>The voucher with expected-against-entered quantities. <c>CanEdit</c> is true for the Kote NCO while the receipt waits for the voucher.</summary>
    public async Task<ReceiptVoucherView> GetVoucherAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.DetailAsync(id, cancellationToken).ConfigureAwait(false), "Receipt", id);
        await DemandReadAsync(detail.UnitId, cancellationToken).ConfigureAwait(false);
        var view = await data.VoucherAsync(id, cancellationToken).ConfigureAwait(false);
        var canEdit = detail.StatusCode == ReceiptStatuses.Certified && await HasAsync(PermissionCatalog.ReceiptEnter, detail.UnitId, cancellationToken).ConfigureAwait(false);
        return view with { CanEdit = canEdit };
    }

    /// <summary>The board in force today for the unit (null when none), for the Unit Settings page.</summary>
    public async Task<BoardSettingView?> CurrentBoardAsync(Guid unitId, CancellationToken cancellationToken)
    {
        if (!await HasAsync(PermissionCatalog.SettingsManage, unitId, cancellationToken).ConfigureAwait(false))
        {
            await DemandReadAsync(unitId, cancellationToken).ConfigureAwait(false);
        }

        var setting = await data.EffectiveSettingAsync(unitId, DateOnly.FromDateTime(clock.UtcNow), cancellationToken).ConfigureAwait(false);
        return setting is null ? null : await data.SettingViewAsync(setting.Id, cancellationToken).ConfigureAwait(false);
    }

    private async Task DemandReadAsync(Guid unitId, CancellationToken ct)
    {
        foreach (var permission in ReadPermissions)
        {
            if (await HasAsync(permission, unitId, ct).ConfigureAwait(false))
            {
                return;
            }
        }

        await access.DemandAsync(PermissionCatalog.StockView, unitId, ct).ConfigureAwait(false);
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
