using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Demands;

namespace Inventory.Application.Modules.Demands;

/// <summary>Read side of W2: indents, issue lines, available serials, handovers, day-close sheets and the printable documents. Read access follows the duty roles.</summary>
public sealed class DutyQueries(
    IDutyData data, IPermanentIssueData soldierData, IOrganizationData organization, IAccessControl access, IAdministrationReader administration, IClock clock)
{
    private static readonly string[] Readers =
    [
        PermissionCatalog.DutyRaise, PermissionCatalog.DutyIssue, PermissionCatalog.DutyVerify, PermissionCatalog.DutyAcknowledge,
        PermissionCatalog.ApprovalDecide, PermissionCatalog.StockView,
    ];

    public async Task<IReadOnlyList<DutyIndentListItem>> IndentsAsync(Guid unitId, string? statusCode, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.ListIndentsAsync(unitId, statusCode, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Soldiers of the unit (and its sub-units) for naming against an indent line or an interim handover; read access follows the duty roles.</summary>
    /// <summary>
    /// The W2 steps that wait for the signed-in user: an approved indent whose lines are still to be prepared (Kote NCO, <c>duty.issue</c>), a prepared issue line
    /// to counter-check and a prepared return to verify (Kote JCO, <c>duty.verify</c>). A step is listed only for a unit where the user holds the permission.
    /// </summary>
    public async Task<IReadOnlyList<DutyTaskRow>> PendingForUserAsync(CancellationToken cancellationToken)
    {
        var rows = new List<DutyTaskRow>();
        var holds = new Dictionary<(string Permission, Guid Unit), bool>();

        async Task<bool> HoldsAsync(string permission, Guid unitId)
        {
            if (!holds.TryGetValue((permission, unitId), out var held))
            {
                try
                {
                    await access.DemandAsync(permission, unitId, cancellationToken).ConfigureAwait(false);
                    held = true;
                }
                catch (AccessDeniedException)
                {
                    held = false;
                }

                holds[(permission, unitId)] = held;
            }

            return held;
        }

        foreach (var indent in await data.ListIndentsAsync(null, DutyIndentStatuses.Approved, null, cancellationToken).ConfigureAwait(false))
        {
            if (!await HoldsAsync(PermissionCatalog.DutyIssue, indent.UnitId).ConfigureAwait(false))
            {
                continue;
            }

            var open = (await data.GetIndentLinesAsync(indent.Id, cancellationToken).ConfigureAwait(false)).Count(l => l.StatusCode == DutyIndentLineStatuses.Open);
            var waiting = (await data.ListIssueLinesAsync(null, [DutyIssueStatuses.Prepared, DutyIssueStatuses.Verified], indent.Id, cancellationToken).ConfigureAwait(false)).Count;
            if (open > waiting)
            {
                rows.Add(new DutyTaskRow(indent.Id, "dmd_duty_indent", indent.IndentNumber, DutyTaskActions.PrepareIssue, indent.UnitId, indent.SubmittedAt ?? indent.CreatedAt, indent.DutyReference));
            }
        }

        foreach (var line in await data.ListIssueLinesAsync(null, [DutyIssueStatuses.Prepared, DutyIssueStatuses.ReturnPrepared], null, cancellationToken).ConfigureAwait(false))
        {
            // A controlled item's return that the Kote JCO has already verified waits for the second person's approval (an approval task), not for the JCO.
            if (line.StatusCode == DutyIssueStatuses.ReturnPrepared && line.ReturnVerifiedAt is not null)
            {
                continue;
            }

            if (await HoldsAsync(PermissionCatalog.DutyVerify, line.UnitId).ConfigureAwait(false))
            {
                var action = line.StatusCode == DutyIssueStatuses.Prepared ? DutyTaskActions.VerifyIssue : DutyTaskActions.VerifyReturn;
                rows.Add(new DutyTaskRow(line.Id, "dmd_duty_issue_line", line.IndentNumber, action, line.UnitId, line.ReturnedAt ?? line.PreparedAt, $"{line.PersonName} - {line.SerialNumber ?? line.ItemName}"));
            }
        }

        // W2 step 7: every duty day that had items issued must be closed by the Kote JCO (each line returned, or kept out with a reason).
        var issued = await data.ListIssueLinesAsync(null, null, null, cancellationToken).ConfigureAwait(false);
        var today = await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        var days = new SortedSet<(Guid Unit, DateOnly Date)>();
        foreach (var line in issued.Where(l => l.IssuedAt is not null))
        {
            var date = await administration.ToLocalDateAsync(line.IssuedAt!.Value, cancellationToken).ConfigureAwait(false);
            if (date <= today)
            {
                days.Add((line.UnitId, date));
            }
        }

        foreach (var (unit, date) in days)
        {
            if (await HoldsAsync(PermissionCatalog.DutyVerify, unit).ConfigureAwait(false)
                && await data.FindDayCloseAsync(unit, date, cancellationToken).ConfigureAwait(false) is null)
            {
                rows.Add(new DutyTaskRow(unit, "dmd_duty_day_close", date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), DutyTaskActions.CloseDay, unit,
                    date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), null));
            }
        }

        return rows;
    }

    public async Task<IReadOnlyList<SoldierListItem>> SoldiersAsync(Guid unitId, string? search, int take, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, cancellationToken).ConfigureAwait(false);
        IReadOnlyCollection<Guid> tree = [unitId, .. await soldierData.GetDescendantUnitIdsAsync(unitId, cancellationToken).ConfigureAwait(false)];
        return await soldierData.GetSoldiersAsync(tree, search, Math.Clamp(take, 1, 200), cancellationToken).ConfigureAwait(false);
    }

    public async Task<DutyIndentDetail> IndentAsync(Guid id, CancellationToken cancellationToken)
    {
        var detail = Guard.Found(await data.GetIndentDetailAsync(id, cancellationToken).ConfigureAwait(false), "Duty indent", id);
        await RequireAnyAsync(detail.Item.UnitId, cancellationToken).ConfigureAwait(false);
        return detail;
    }

    public async Task<IReadOnlyList<DutyIssueLineView>> IssueLinesAsync(Guid unitId, IReadOnlyCollection<string>? statuses, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.ListIssueLinesAsync(unitId, statuses, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Serials (or lots) that may be drawn for an item of an approved indent line.</summary>
    public async Task<(IReadOnlyList<DutyAvailableSerial> Serials, IReadOnlyList<DutyAvailableLot> Lots)> AvailableAsync(Guid indentId, Guid itemTypeId, CancellationToken cancellationToken)
    {
        var indent = Guard.Found(await data.FindIndentAsync(indentId, cancellationToken).ConfigureAwait(false), "Duty indent", indentId);
        await RequireAnyAsync(indent.UnitId, cancellationToken).ConfigureAwait(false);
        return (await data.ListAvailableSerialsAsync(indent.UnitId, itemTypeId, cancellationToken).ConfigureAwait(false),
            await data.ListAvailableLotsAsync(indent.UnitId, itemTypeId, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Serials (or lots) the company can draw for the Company NCO's direct issue: the same availability rules as for an indent line, without an indent.</summary>
    public async Task<(IReadOnlyList<DutyAvailableSerial> Serials, IReadOnlyList<DutyAvailableLot> Lots)> AvailableForUnitAsync(Guid unitId, Guid itemTypeId, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, cancellationToken).ConfigureAwait(false);
        return (await data.ListAvailableSerialsAsync(unitId, itemTypeId, cancellationToken).ConfigureAwait(false),
            await data.ListAvailableLotsAsync(unitId, itemTypeId, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Finds a weapon by the Asset ID on its barcode, within the same scope as the availability list (this unit and its ancestors' stores).</summary>
    public async Task<DutyScannedWeapon?> ScannedWeaponAsync(Guid unitId, string assetId, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, cancellationToken).ConfigureAwait(false);
        var id = assetId?.Trim();
        return string.IsNullOrEmpty(id) || id.Length > 64 ? null : await data.FindScannedWeaponAsync(unitId, id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DutyHandoverView>> HandoversAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.ListHandoversAsync(unitId, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DutyDayCloseView>> DayClosesAsync(Guid unitId, CancellationToken cancellationToken)
    {
        await RequireAnyAsync(unitId, cancellationToken).ConfigureAwait(false);
        return await data.ListDayClosesAsync(unitId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<(DutyDayCloseView Close, IReadOnlyList<DutyIssueLineView> Lines)> DayCloseAsync(Guid id, CancellationToken cancellationToken)
    {
        var close = Guard.Found(await data.GetDayCloseAsync(id, cancellationToken).ConfigureAwait(false), "Day close", id);
        await RequireAnyAsync(close.UnitId, cancellationToken).ConfigureAwait(false);
        return (close, await data.ListDayCloseLinesAsync(id, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Printable document. <paramref name="id"/> is the indent, day-close or handover; the registers take the unit and a date.</summary>
    public async Task<string> DocumentAsync(string kind, Guid? unitId, Guid? id, DateOnly? date, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case DutyDocumentKinds.IndentForm:
                return DutyDocuments.IndentForm(await IndentAsync(id ?? throw Missing("indent"), cancellationToken).ConfigureAwait(false));
            case DutyDocumentKinds.DayCloseSummary:
                var (close, closed) = await DayCloseAsync(id ?? throw Missing("day close"), cancellationToken).ConfigureAwait(false);
                return DutyDocuments.DayCloseSummary(close, closed);
            case DutyDocumentKinds.HandoverRecord:
                var handover = (await data.ListHandoversAsync(null, null, cancellationToken).ConfigureAwait(false)).FirstOrDefault(h => h.Id == id)
                    ?? throw new NotFoundException("Handover", id ?? Guid.Empty);
                var line = Guard.Found(await data.GetIssueLineViewAsync(handover.IssueLineId, cancellationToken).ConfigureAwait(false), "Issue line", handover.IssueLineId);
                await RequireAnyAsync(line.UnitId, cancellationToken).ConfigureAwait(false);
                return DutyDocuments.HandoverRecord(handover, line);
        }

        var unit = unitId ?? throw Missing("unit");
        await RequireAnyAsync(unit, cancellationToken).ConfigureAwait(false);
        var lines = await data.ListIssueLinesAsync(unit, null, null, cancellationToken).ConfigureAwait(false);
        var offset = await administration.GetUtcOffsetAsync(cancellationToken).ConfigureAwait(false);
        var day = date ?? await administration.GetLocalTodayAsync(clock, cancellationToken).ConfigureAwait(false);
        bool On(DateTime? at) => at is { } t && DateOnly.FromDateTime(t + offset) == day;
        var unitName = lines.FirstOrDefault()?.UnitName ?? string.Empty;
        return kind switch
        {
            DutyDocumentKinds.DailySheet => await DailySheetAsync(unit, day, unitName, lines, On, cancellationToken).ConfigureAwait(false),
            DutyDocumentKinds.IssueRegister => DutyDocuments.IssueRegister(unitName, day, lines.Where(l => On(l.IssuedAt) || (l.IssuedAt is null && On(l.PreparedAt))).OrderBy(l => l.PreparedAt).ToList()),
            DutyDocumentKinds.ReturnRegister => DutyDocuments.ReturnRegister(unitName, day, lines.Where(l => On(l.ReturnedAt) || On(l.ReturnVerifiedAt)).OrderBy(l => l.ReturnedAt).ToList()),
            DutyDocumentKinds.Outstanding => DutyDocuments.Outstanding(unitName, lines.Where(l => DutyIssueStatuses.IsOut(l.StatusCode)).OrderBy(l => l.IssuedAt).ToList()),
            DutyDocumentKinds.DamageSummary => DutyDocuments.DamageSummary(unitName, lines.Where(l => l.ReturnConditionCode == "DEFECT_REPORTED" || l.MismatchCount > 0 || l.DiscrepancyNumber is not null).ToList()),
            _ => throw new BusinessRuleException("duty.document.kind", "Unknown document."),
        };
    }

    /// <summary>The day's sheet: the day's own transactions plus any earlier line that this day's approval took over, so nothing approved is missing from the print.</summary>
    private async Task<string> DailySheetAsync(Guid unit, DateOnly day, string unitName, IReadOnlyList<DutyIssueLineView> lines, Func<DateTime?, bool> on, CancellationToken cancellationToken)
    {
        var approval = (await data.ListDayClosesAsync(unit, cancellationToken).ConfigureAwait(false)).FirstOrDefault(c => c.DutyDate == day);
        var taken = approval is null ? [] : await data.ListDayCloseLinesAsync(approval.Id, cancellationToken).ConfigureAwait(false);
        var shown = lines.Where(l => on(l.IssuedAt) || on(l.ReturnedAt) || (l.IssuedAt is null && on(l.PreparedAt) && l.StatusCode is not (DutyIssueStatuses.Rejected or DutyIssueStatuses.Cancelled)))
            .Concat(taken).GroupBy(l => l.Id).Select(g => g.First()).OrderBy(l => l.IssuedAt ?? l.PreparedAt).ToList();
        return DutyDocuments.DailySheet(
            await BattalionNameAsync(unit, cancellationToken).ConfigureAwait(false), (await organization.FindUnitAsync(unit, cancellationToken).ConfigureAwait(false))?.Name ?? unitName, day, shown, approval);
    }

    /// <summary>The name of the topmost unit above the company, for the heading of the sheet.</summary>
    private async Task<string> BattalionNameAsync(Guid unitId, CancellationToken cancellationToken)
    {
        var ancestors = await organization.GetAncestorIdsAsync(unitId, cancellationToken).ConfigureAwait(false);
        var top = ancestors.Count > 0 ? ancestors[^1] : unitId;
        return (await organization.FindUnitAsync(top, cancellationToken).ConfigureAwait(false))?.Name ?? string.Empty;
    }

    private static BusinessRuleException Missing(string what) => new("duty.document.argument", $"Give the {what} for this document.");

    private async Task RequireAnyAsync(Guid unitId, CancellationToken cancellationToken)
    {
        foreach (var permission in Readers)
        {
            try
            {
                await access.DemandAsync(permission, unitId, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (AccessDeniedException)
            {
            }
        }

        throw new AccessDeniedException(PermissionCatalog.DutyRaise);
    }
}
