using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Receipts;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Receipts;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Registration of weapons that already exist in a store: NCO submits, JCO verifies, prints, signs by hand and confirms, and only then is stock posted.</summary>
public sealed class WeaponRegistrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Staff(Guid Nco, Guid Jco, Guid Officer);

    private static async Task<Staff> StaffAsync(ServiceTestHost host)
    {
        var w = host.World;
        var nco = await host.CreateUserWithGrantAsync("wr-nco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptEnter]);
        var jco = await host.CreateUserWithGrantAsync("wr-jco", w.Battalion.Id, true, [PermissionCatalog.StockView, PermissionCatalog.ReceiptCustody]);
        var officer = await host.CreateUserWithGrantAsync("wr-officer", w.Battalion.Id, true, [PermissionCatalog.ReportGenerate]);
        await using var seed = host.NewContext();
        seed.AccountingPeriods.Add(new AccountingPeriod { UnitId = w.Battalion.Id, StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 12, 31) });
        await seed.SaveChangesAsync(Ct);
        return new Staff(nco, jco, officer);
    }

    private static SubmitWeaponRegistration Request(ServiceTestHost host, Guid? store = null, string key = "k1", params (string Serial, string Condition)[] lines)
    {
        var w = host.World;
        var items = (lines.Length == 0 ? [("WR-1", "SERVICEABLE"), ("WR-2", "UNSERVICEABLE")] : lines)
            .Select(l => new WeaponRegistrationLineInput(w.Rifle.Id, l.Serial, l.Condition)).ToList();
        return new SubmitWeaponRegistration(w.Battalion.Id, store ?? w.Store.Id, w.Battalion.Id, "Order 12/2026", "V-77", null, items, key);
    }

    private static Task<WeaponRegistrationCreated> Submit(ServiceTestHost host, SubmitWeaponRegistration cmd) =>
        host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.SubmitAsync(cmd, Ct));

    private static Task Run(ServiceTestHost host, Func<WeaponRegistrationService, Task> action) => host.RunAsync<WeaponRegistrationService>(action);

    private static Task<WeaponRegistrationDetail> Detail(ServiceTestHost host, Guid id) =>
        host.RunAsync<WeaponRegistrationQueries, WeaponRegistrationDetail>(q => q.GetAsync(id, Ct));

    private static async Task<string> CodeOf(Func<Task> action) => (await Assert.ThrowsAsync<BusinessRuleException>(action)).Code;

    private static async Task<Guid> ApprovedAsync(ServiceTestHost host, Staff staff, SubmitWeaponRegistration? request = null)
    {
        host.CurrentUser.UserId = staff.Nco;
        var created = await Submit(host, request ?? Request(host));
        host.CurrentUser.UserId = staff.Jco;
        await Run(host, s => s.ApproveAsync(created.Id, new WeaponRegistrationDecision(null), Ct));
        return created.Id;
    }

    private static async Task<(int Items, int Entries, int Holdings)> CountsAsync(ServiceTestHost host)
    {
        await using var c = host.NewContext();
        return (await c.SerializedItems.CountAsync(Ct), await c.LedgerEntries.CountAsync(Ct), await c.Holdings.CountAsync(Ct));
    }

    [Fact]
    public async Task Submitting_records_the_nco_and_adds_no_stock_items_or_ledger_entries()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        var before = await CountsAsync(host);
        host.CurrentUser.UserId = staff.Nco;

        var created = await Submit(host, Request(host));

        Assert.StartsWith("EWR-", created.Number, StringComparison.Ordinal);
        Assert.Equal(before, await CountsAsync(host));
        var detail = await Detail(host, created.Id);
        Assert.Equal(WeaponRegistrationStatuses.PendingVerification, detail.StatusCode);
        Assert.Equal(staff.Nco, detail.SubmittedByUserId);
        Assert.Equal(2, detail.Lines.Count);
        Assert.All(detail.Lines, l => Assert.Null(l.AssetId));
        Assert.Empty(detail.Actions);
    }

    [Fact]
    public async Task Submitting_twice_with_the_same_key_returns_the_first_registration()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        host.CurrentUser.UserId = staff.Nco;

        var first = await Submit(host, Request(host));
        var again = await Submit(host, Request(host));

        Assert.Equal(first.Id, again.Id);
        Assert.True(again.AlreadySubmitted);
        await using var c = host.NewContext();
        Assert.Equal(1, await c.WeaponRegistrations.CountAsync(Ct));
    }

    [Fact]
    public async Task A_duplicate_serial_in_the_batch_or_on_another_open_registration_is_refused()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        host.CurrentUser.UserId = staff.Nco;

        await CodeOf(() => Submit(host, Request(host, null, "a", ("S-1", "SERVICEABLE"), ("S-1", "SERVICEABLE"))));
        await Submit(host, Request(host, null, "b", ("S-1", "SERVICEABLE")));
        await CodeOf(() => Submit(host, Request(host, null, "c", ("S-1", "SERVICEABLE"))));
    }

    [Fact]
    public async Task The_nco_without_entry_permission_cannot_submit()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        host.CurrentUser.UserId = staff.Jco;

        await Assert.ThrowsAsync<AccessDeniedException>(() => Submit(host, Request(host)));
    }

    [Fact]
    public async Task The_submitting_nco_cannot_approve_their_own_registration()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var both = await host.CreateUserWithGrantAsync("wr-both", host.World.Battalion.Id, true, [PermissionCatalog.ReceiptEnter, PermissionCatalog.ReceiptCustody, PermissionCatalog.StockView]);
        await StaffAsync(host);
        host.CurrentUser.UserId = both;
        var created = await Submit(host, Request(host));

        await Assert.ThrowsAnyAsync<Exception>(() => Run(host, s => s.ApproveAsync(created.Id, new WeaponRegistrationDecision(null), Ct)));

        Assert.Equal(WeaponRegistrationStatuses.PendingVerification, (await Detail(host, created.Id)).StatusCode);
    }

    [Fact]
    public async Task Reject_and_return_need_remarks_and_return_allows_correction_and_resubmission()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        host.CurrentUser.UserId = staff.Nco;
        var created = await Submit(host, Request(host));
        host.CurrentUser.UserId = staff.Jco;

        await CodeOf(() => Run(host, s => s.ReturnAsync(created.Id, new WeaponRegistrationDecision(" "), Ct)));
        await CodeOf(() => Run(host, s => s.RejectAsync(created.Id, new WeaponRegistrationDecision(null), Ct)));
        await Run(host, s => s.ReturnAsync(created.Id, new WeaponRegistrationDecision("Serial WR-2 is wrong"), Ct));
        Assert.Equal(WeaponRegistrationStatuses.Returned, (await Detail(host, created.Id)).StatusCode);

        host.CurrentUser.UserId = staff.Nco;
        var fixedLines = new[] { new WeaponRegistrationLineInput(host.World.Rifle.Id, "WR-1", "SERVICEABLE"), new WeaponRegistrationLineInput(host.World.Rifle.Id, "WR-9", "SERVICEABLE") };
        await Run(host, s => s.CorrectAsync(created.Id, new CorrectWeaponRegistration(host.World.Store.Id, host.World.Battalion.Id, "Order 12/2026", "V-77", null, fixedLines), Ct));

        var detail = await Detail(host, created.Id);
        Assert.Equal(WeaponRegistrationStatuses.PendingVerification, detail.StatusCode);
        Assert.Equal(2, detail.Revision);
        Assert.Contains(detail.Lines, l => l.SerialNumber == "WR-9");
        Assert.Contains(detail.Events, e => e.EventCode == WeaponRegistrationEvents.Returned);
        Assert.Contains(detail.Events, e => e.EventCode == WeaponRegistrationEvents.Resubmitted);
    }

    [Fact]
    public async Task Approving_alone_does_not_post_and_posting_needs_the_printed_document_first()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        var before = await CountsAsync(host);
        var id = await ApprovedAsync(host, staff);

        Assert.Equal(before, await CountsAsync(host));
        await CodeOf(() => host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.ConfirmSignedAndPostAsync(id, new ConfirmSignedRegistration(null), Ct)));
        Assert.Equal(before, await CountsAsync(host));
        Assert.Contains(WeaponRegistrationActions.Print, (await Detail(host, id)).Actions);
        Assert.DoesNotContain(WeaponRegistrationActions.ConfirmSigned, (await Detail(host, id)).Actions);
    }

    [Fact]
    public async Task The_document_lists_every_serial_and_carries_no_digital_signature_claim()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        var id = await ApprovedAsync(host, staff);

        var html = await host.RunAsync<WeaponRegistrationService, string>(s => s.GenerateDocumentAsync(id, Ct));

        Assert.Contains("WR-1", html, StringComparison.Ordinal);
        Assert.Contains("WR-2", html, StringComparison.Ordinal);
        Assert.Contains("Order 12/2026", html, StringComparison.Ordinal);
        Assert.Contains("Signature of Kote JCO", html, StringComparison.Ordinal);
        Assert.Contains(WeaponRegistrationActions.ConfirmSigned, (await Detail(host, id)).Actions);
    }

    [Fact]
    public async Task Confirming_the_signed_document_posts_stock_once_with_asset_ids_and_the_recorded_condition()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        var id = await ApprovedAsync(host, staff);
        await host.RunAsync<WeaponRegistrationService, string>(s => s.GenerateDocumentAsync(id, Ct));

        await host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.ConfirmSignedAndPostAsync(id, new ConfirmSignedRegistration("signed"), Ct));
        var again = await host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.ConfirmSignedAndPostAsync(id, new ConfirmSignedRegistration("signed"), Ct));

        Assert.True(again.AlreadySubmitted);
        var detail = await Detail(host, id);
        Assert.Equal(WeaponRegistrationStatuses.Posted, detail.StatusCode);
        Assert.NotNull(detail.PostedAt);
        Assert.NotNull(detail.SignedConfirmedAt);
        Assert.All(detail.Lines, l => { Assert.NotNull(l.AssetId); Assert.True(l.HasBarcode); });
        await using var c = host.NewContext();
        var items = await c.SerializedItems.AsNoTracking().Where(i => i.SerialNumber.StartsWith("WR-")).ToListAsync(Ct);
        Assert.Equal(2, items.Count);
        Assert.Equal("UNSERVICEABLE", items.Single(i => i.SerialNumber == "WR-2").ServiceabilityCode);
        Assert.Equal("SERVICEABLE", items.Single(i => i.SerialNumber == "WR-1").ServiceabilityCode);
        var holdings = await c.Holdings.AsNoTracking().Where(h => h.SerializedItemId != null && items.Select(i => i.Id).Contains(h.SerializedItemId.Value)).ToListAsync(Ct);
        Assert.Equal(2, holdings.Count);
        Assert.All(holdings, h => Assert.Equal(host.World.Store.Id, h.StoreId));
        Assert.Contains(detail.Events, e => e.EventCode == WeaponRegistrationEvents.SignedConfirmed);
        Assert.Contains(detail.Events, e => e.EventCode == WeaponRegistrationEvents.Posted);
    }

    [Fact]
    public async Task A_company_store_receives_stock_directly_without_a_transfer()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        var w = host.World;
        Guid companyStore;
        await using (var seed = host.NewContext())
        {
            var store = new Store { StoreCode = "A_COY_STORE", Name = "Alpha Company Store", UnitId = w.AlphaCompany.Id, LocationId = w.Site.Id, StoreTypeValueId = w.Central.Id, CustodianAppointmentId = w.Quartermaster.Id };
            seed.Stores.Add(store);
            await seed.SaveChangesAsync(Ct);
            companyStore = store.Id;
        }

        var id = await ApprovedAsync(host, staff, Request(host, companyStore, "co", ("CO-1", "SERVICEABLE")));
        await host.RunAsync<WeaponRegistrationService, string>(s => s.GenerateDocumentAsync(id, Ct));
        await host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.ConfirmSignedAndPostAsync(id, new ConfirmSignedRegistration(null), Ct));

        await using var c = host.NewContext();
        var holding = await c.Holdings.AsNoTracking().SingleAsync(h => h.StoreId == companyStore, Ct);
        Assert.Equal(1, holding.Quantity);
        Assert.False(await c.Documents.AnyAsync(d => d.DocumentKindCode == DocumentKinds.Transfer, Ct));
    }

    [Fact]
    public async Task Officers_can_read_but_cannot_decide_or_post_and_the_list_shows_the_history()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        var id = await ApprovedAsync(host, staff);
        host.CurrentUser.UserId = staff.Officer;

        var detail = await Detail(host, id);
        var rows = await host.RunAsync<WeaponRegistrationQueries, IReadOnlyList<WeaponRegistrationRow>>(q => q.ListAsync(host.World.Battalion.Id, Ct));

        Assert.Empty(detail.Actions);
        Assert.Single(rows);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Run(host, s => s.RejectAsync(id, new WeaponRegistrationDecision("no"), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => host.RunAsync<WeaponRegistrationService, WeaponRegistrationCreated>(s => s.ConfirmSignedAndPostAsync(id, new ConfirmSignedRegistration(null), Ct)));
    }

    [Fact]
    public async Task Another_nco_cannot_see_a_registration_they_did_not_submit()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var staff = await StaffAsync(host);
        var other = await host.CreateUserWithGrantAsync("wr-nco2", host.World.Battalion.Id, true, [PermissionCatalog.ReceiptEnter]);
        host.CurrentUser.UserId = staff.Nco;
        var created = await Submit(host, Request(host));
        host.CurrentUser.UserId = other;

        await Assert.ThrowsAnyAsync<Exception>(() => Detail(host, created.Id));
        Assert.Empty(await host.RunAsync<WeaponRegistrationQueries, IReadOnlyList<WeaponRegistrationRow>>(q => q.ListAsync(host.World.Battalion.Id, Ct)));
    }
}
