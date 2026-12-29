using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Demands;
using Inventory.Domain.Modules.Demands;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// W6 end to end on a real migrated SQLite file, through the REGISTERED access gate: every step is run by a user who holds only that step's
/// permission (Quartermaster raises and accounts, CO approves, Kote NCO prepares and receives, Kote JCO verifies).
/// </summary>
public sealed class TransferWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World(WorkflowWorld w, Guid qm, Guid co, Guid nco, Guid jco, Guid stranger) : IDisposable
    {
        public WorkflowWorld W { get; } = w;
        public Guid Qm { get; } = qm;
        public Guid Co { get; } = co;
        public Guid Nco { get; } = nco;
        public Guid Jco { get; } = jco;
        public Guid Stranger { get; } = stranger;
        public Guid From => W.Core.Store.Id;
        public Guid To => W.CompanyStore.Id;

        public void Dispose() => W.Dispose();

        public Task<T> As<T>(Guid user, Func<TransferService, Task<T>> action) => W.As(user, action);

        public async Task<Guid> RaiseAsync(bool temporary = false, DateOnly? returnOn = null, int helmets = 5, Guid? rifleItemType = null) =>
            (await As(Qm, s => s.CreateAsync(
                new CreateTransferRequest(From, To, "Order 14/2026", "Hav Singh", temporary, returnOn, null,
                    [new NewTransferLine(rifleItemType ?? W.Core.Helmet.Id, rifleItemType is null ? helmets : 1)]), Ct))).Id;

        public Task ApproveAsync(Guid id) => As(Co, s => s.DecideAsync(new DecideTransfer(id, true, null), Ct));

        public async Task PrepareAsync(Guid id, Guid? serial = null)
        {
            var view = await As(Nco, s => s.GetAsync(id, Ct));
            await As(Nco, s => s.PrepareAsync(new PrepareTransfer(id, [.. view.Lines.Select(l => new TransferLineChoice(l.Id, serial, null))]), Ct));
        }

        public Task VerifyAsync(Guid id) => As(Jco, s => s.VerifyAsync(id, Ct));

        public Task SignAsync(Guid id) => As(Nco, s => s.CarrierSignAsync(new CarrierSignTransfer(id, "Gate pass 77"), Ct));

        public async Task RunToInTransitAsync(Guid id, Guid? serial = null)
        {
            await ApproveAsync(id);
            await PrepareAsync(id, serial);
            await VerifyAsync(id);
            await SignAsync(id);
        }

        public Task<TransferRequestView> ViewAsync(Guid id) => As(Qm, s => s.GetAsync(id, Ct));

        public async Task<int> QuantityAtAsync(Guid itemTypeId, Guid storeId, string? presence = null)
        {
            await using var context = W.Host.NewContext();
            var rows = await context.Holdings.AsNoTracking().Where(h => h.ItemTypeId == itemTypeId && h.StoreId == storeId).ToListAsync(Ct);
            return rows.Where(h => presence is null || h.PresenceCode == presence).Sum(h => h.Quantity);
        }
    }

    private static async Task<World> CreateAsync()
    {
        var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(40));
        var bn = w.Core.Battalion.Id;
        var qm = await w.Host.CreateUserWithGrantAsync("trf.qm", bn, true, [PermissionCatalog.TransferRaise, PermissionCatalog.TransferAccount, PermissionCatalog.StockView]);
        var co = await w.Host.CreateUserWithGrantAsync("trf.co", bn, true, [PermissionCatalog.TransferApprove]);
        var nco = await w.Host.CreateUserWithGrantAsync("trf.nco", bn, true, [PermissionCatalog.TransferPrepare, PermissionCatalog.TransferReceive, PermissionCatalog.DocumentCreate, PermissionCatalog.StockView]);
        var jco = await w.Host.CreateUserWithGrantAsync("trf.jco", bn, true, [PermissionCatalog.TransferVerify, PermissionCatalog.StockView]);
        var stranger = await w.Host.CreateUserWithGrantAsync("trf.none", bn, true, [PermissionCatalog.StockView]);
        return new World(w, qm, co, nco, jco, stranger);
    }

    [Fact]
    public async Task The_full_transfer_moves_stock_only_when_the_carrier_signs_and_closes_on_the_account_entry()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();
        var raised = await e.ViewAsync(id);
        Assert.Equal(TransferRequestStatuses.Raised, raised.StatusCode);
        Assert.StartsWith("TRF-2026-", raised.TransferNumber, StringComparison.Ordinal);

        await e.ApproveAsync(id);
        Assert.Equal(TransferRequestStatuses.Approved, (await e.ViewAsync(id)).StatusCode);

        await e.PrepareAsync(id);
        var prepared = await e.ViewAsync(id);
        Assert.Equal(TransferRequestStatuses.Prepared, prepared.StatusCode);
        Assert.NotNull(prepared.DispatchDocumentId);
        Assert.Equal(40, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From));   // the voucher alone moves nothing

        await e.VerifyAsync(id);
        Assert.Equal(TransferRequestStatuses.Verified, (await e.ViewAsync(id)).StatusCode);
        Assert.Equal(40, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From));

        await e.SignAsync(id);
        var transit = await e.ViewAsync(id);
        Assert.Equal(TransferRequestStatuses.InTransit, transit.StatusCode);
        Assert.NotNull(transit.CarrierSignedAt);
        // The stock stays in the sending store, marked IN_TRANSIT, until the consignee's receipt takes it in.
        Assert.Equal(35, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From, HoldingPresences.InStore));
        Assert.Equal(5, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From, HoldingPresences.InTransit));
        Assert.Equal(0, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.To));

        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(id, "Capt Rao"), Ct));
        var received = await e.ViewAsync(id);
        Assert.Equal(TransferRequestStatuses.Transferred, received.StatusCode);
        Assert.Equal("Capt Rao", received.ConsigneeName);
        Assert.NotNull(received.ReceiptDocumentId);
        Assert.Equal(5, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.To, HoldingPresences.InStore));
        Assert.Equal(0, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From, HoldingPresences.InTransit));
        Assert.Equal(35, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From));

        await e.As(e.Qm, s => s.AccountAsync(id, Ct));
        var closed = await e.ViewAsync(id);
        Assert.Equal(TransferRequestStatuses.Closed, closed.StatusCode);
        Assert.NotNull(closed.AccountedAt);
    }

    [Fact]
    public async Task The_raiser_cannot_approve_their_own_transfer()
    {
        using var e = await CreateAsync();
        var both = await e.W.Host.CreateUserWithGrantAsync("trf.both", e.W.Core.Battalion.Id, true, [PermissionCatalog.TransferRaise, PermissionCatalog.TransferApprove]);
        var id = (await e.As(both, s => s.CreateAsync(new CreateTransferRequest(e.From, e.To, "Order 1", "Hav", false, null, null, [new NewTransferLine(e.W.Core.Helmet.Id, 2)]), Ct))).Id;

        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(both, s => s.DecideAsync(new DecideTransfer(id, true, null), Ct)));
        Assert.Equal(TransferRequestStatuses.Raised, (await e.ViewAsync(id)).StatusCode);
    }

    [Fact]
    public async Task The_preparer_cannot_verify_their_own_voucher()
    {
        using var e = await CreateAsync();
        var both = await e.W.Host.CreateUserWithGrantAsync("trf.prep.ver", e.W.Core.Battalion.Id, true,
            [PermissionCatalog.TransferPrepare, PermissionCatalog.TransferVerify, PermissionCatalog.DocumentCreate, PermissionCatalog.StockView]);
        var id = await e.RaiseAsync();
        await e.ApproveAsync(id);
        var view = await e.ViewAsync(id);
        await e.As(both, s => s.PrepareAsync(new PrepareTransfer(id, [.. view.Lines.Select(l => new TransferLineChoice(l.Id, null, null))]), Ct));

        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(both, s => s.VerifyAsync(id, Ct)));
        Assert.Equal(TransferRequestStatuses.Prepared, (await e.ViewAsync(id)).StatusCode);
    }

    [Fact]
    public async Task Steps_cannot_be_skipped_or_run_by_someone_without_the_permission()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();

        await Assert.ThrowsAsync<BusinessRuleException>(() => e.SignAsync(id));                                   // not yet approved, prepared or verified
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.VerifyAsync(id));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.As(e.Stranger, s => s.DecideAsync(new DecideTransfer(id, true, null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.As(e.Stranger, s => s.CreateAsync(new CreateTransferRequest(e.From, e.To, "o", "c", false, null, null, [new NewTransferLine(e.W.Core.Helmet.Id, 1)]), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.As(e.Qm, s => s.DecideAsync(new DecideTransfer(id, true, null), Ct)));   // the QM holds no approve permission
        Assert.Equal(TransferRequestStatuses.Raised, (await e.ViewAsync(id)).StatusCode);
    }

    [Fact]
    public async Task A_new_transfer_needs_authority_a_carrier_and_a_future_end_date_when_temporary()
    {
        using var e = await CreateAsync();
        var line = new[] { new NewTransferLine(e.W.Core.Helmet.Id, 1) };
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Qm, s => s.CreateAsync(new CreateTransferRequest(e.From, e.To, " ", "c", false, null, null, line), Ct)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Qm, s => s.CreateAsync(new CreateTransferRequest(e.From, e.To, "o", " ", false, null, null, line), Ct)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Qm, s => s.CreateAsync(new CreateTransferRequest(e.From, e.To, "o", "c", true, null, null, line), Ct)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Qm, s => s.CreateAsync(new CreateTransferRequest(e.From, e.To, "o", "c", true, new DateOnly(2026, 1, 1), null, line), Ct)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Qm, s => s.CreateAsync(new CreateTransferRequest(e.From, e.From, "o", "c", false, null, null, line), Ct)));
    }

    [Fact]
    public async Task A_serial_cannot_be_on_two_open_transfers()
    {
        using var e = await CreateAsync();
        var rifle = await e.W.RegisterRifleAsync("TRF-RFL-1");
        await e.W.ReceiveAsync(e.W.Rifle(rifle));
        var first = await e.RaiseAsync(rifleItemType: e.W.Core.Rifle.Id);
        var second = await e.RaiseAsync(rifleItemType: e.W.Core.Rifle.Id);
        await e.ApproveAsync(first);
        await e.ApproveAsync(second);
        await e.PrepareAsync(first, rifle);

        await Assert.ThrowsAsync<BusinessRuleException>(() => e.PrepareAsync(second, rifle));
        var available = await e.As(e.Nco, s => s.AvailableAsync(second, (e.ViewAsync(second).Result).Lines[0].Id, Ct));
        Assert.DoesNotContain(available, a => a.SerializedItemId == rifle);
    }

    [Fact]
    public async Task A_serial_in_an_open_repair_flow_is_not_offered_and_cannot_go_on_a_transfer()
    {
        using var e = await CreateAsync();
        var rifle = await e.W.RegisterRifleAsync("TRF-RFL-RPR");
        await e.W.ReceiveAsync(e.W.Rifle(rifle));
        await using (var context = e.W.Host.NewContext())
        {
            context.Add(new Inventory.Domain.Modules.Maintenance.RepairFlow
            {
                SerializedItemId = rifle, StageCode = "PLACEHOLDER_STAGE", OpenedAt = e.W.Now, OpenedByUserId = e.W.AdminUserId,
            });
            await context.SaveChangesAsync(Ct);
        }

        var id = await e.RaiseAsync(rifleItemType: e.W.Core.Rifle.Id);
        await e.ApproveAsync(id);
        var available = await e.As(e.Nco, s => s.AvailableAsync(id, (e.ViewAsync(id).Result).Lines[0].Id, Ct));
        Assert.DoesNotContain(available, a => a.SerializedItemId == rifle);
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.PrepareAsync(id, rifle));
    }

    [Fact]
    public async Task Ammunition_cannot_share_a_transfer_with_arms_and_is_prepared_only_by_the_ammunition_account_holder()
    {
        using var e = await CreateAsync();
        await e.W.ReceiveAsync(e.W.Cartridges(50));
        await SetSettingAsync(e, Inventory.Application.Modules.Administration.SettingKeys.SeparateAmmunitionAccount, "true");
        var mixed = new CreateTransferRequest(e.From, e.To, "Order 14/2026", "Hav Singh", false, null, null,
            [new NewTransferLine(e.W.Core.Helmet.Id, 2), new NewTransferLine(e.W.Core.Cartridge.Id, 10)]);
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Qm, s => s.CreateAsync(mixed, Ct)));
        Assert.Equal("trf.request.mixed_account", refused.Code);

        var ammo = new CreateTransferRequest(e.From, e.To, "Order 14/2026", "Hav Singh", false, null, null, [new NewTransferLine(e.W.Core.Cartridge.Id, 10)]);
        var id = (await e.As(e.Qm, s => s.CreateAsync(ammo, Ct))).Id;
        await e.ApproveAsync(id);
        var view = await e.As(e.Nco, s => s.GetAsync(id, Ct));
        var choices = view.Lines.Select(l => new TransferLineChoice(l.Id, null, e.W.CartridgeLot.Id)).ToList();
        await Assert.ThrowsAsync<AccessDeniedException>(() => e.As(e.Nco, s => s.PrepareAsync(new PrepareTransfer(id, choices), Ct)));

        var custodian = await e.W.Host.CreateUserWithGrantAsync("trf.ammo", e.W.Core.Battalion.Id, true,
            [PermissionCatalog.TransferPrepare, PermissionCatalog.AmmunitionAccount, PermissionCatalog.DocumentCreate, PermissionCatalog.StockView]);
        var done = await e.As(custodian, s => s.PrepareAsync(new PrepareTransfer(id, choices), Ct));
        Assert.Equal(TransferRequestStatuses.Prepared, done.StatusCode);
    }

    private static async Task<DateTime?> BroughtBackAsync(World e, Guid id)
    {
        await using var context = e.W.Host.NewContext();
        return (await context.TransferRequests.AsNoTracking().SingleAsync(x => x.Id == id, Ct)).BroughtBackAt;
    }

    [Fact]
    public async Task A_temporary_transfer_is_marked_brought_back_only_when_the_return_transfer_is_accounted()
    {
        using var e = await CreateAsync();
        var original = await e.RaiseAsync(temporary: true, returnOn: new DateOnly(2027, 6, 1));
        await e.RunToInTransitAsync(original);
        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(original, "Capt Rao"), Ct));
        await e.As(e.Qm, s => s.AccountAsync(original, Ct));

        // Not the opposite direction: refused.
        var wrong = new CreateTransferRequest(e.From, e.To, "Order 15/2026", "Hav Singh", false, null, null, [new NewTransferLine(e.W.Core.Helmet.Id, 5)], original);
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Qm, s => s.CreateAsync(wrong, Ct)));

        var back = (await e.As(e.Qm, s => s.CreateAsync(
            new CreateTransferRequest(e.To, e.From, "Order 15/2026", "Hav Singh", false, null, null, [new NewTransferLine(e.W.Core.Helmet.Id, 5)], original), Ct))).Id;
        Assert.Null(await BroughtBackAsync(e, original));
        // W4 link: items that arrived against a dispatch cannot move onward until the unit's acceptance policy for quantity-only items is set.
        var gated = await Assert.ThrowsAsync<BusinessRuleException>(() => e.RunToInTransitAsync(back));
        Assert.Equal("mnt.acceptance.quantity_policy", gated.Code);
        await SetSettingAsync(e, Inventory.Application.Modules.Administration.SettingKeys.TechnicalAcceptanceQuantityPolicy, Inventory.Application.Modules.Maintenance.QuantityAcceptancePolicies.NotApplicable);
        await e.SignAsync(back);
        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(back, "Hav Singh"), Ct));
        Assert.Null(await BroughtBackAsync(e, original));   // not yet: the account entry has not been made
        await e.As(e.Qm, s => s.AccountAsync(back, Ct));

        Assert.NotNull(await BroughtBackAsync(e, original));
        Assert.Equal(40, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From, HoldingPresences.InStore));
    }

    [Fact]
    public async Task A_serialized_item_moves_with_the_transfer_and_arrives_present()
    {
        using var e = await CreateAsync();
        var rifle = await e.W.RegisterRifleAsync("TRF-RFL-2");
        await e.W.ReceiveAsync(e.W.Rifle(rifle));
        var id = await e.RaiseAsync(rifleItemType: e.W.Core.Rifle.Id);
        await e.RunToInTransitAsync(id, rifle);
        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(id, "Capt Rao"), Ct));

        await using var context = e.W.Host.NewContext();
        var holding = await context.Holdings.AsNoTracking().SingleAsync(h => h.SerializedItemId == rifle, Ct);
        Assert.Equal(e.To, holding.StoreId);
        Assert.Equal(HoldingPresences.InStore, holding.PresenceCode);
    }

    [Fact]
    public async Task Lost_in_transit_opens_a_missing_item_discrepancy_for_each_line()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();
        await e.RunToInTransitAsync(id);

        var result = await e.As(e.Jco, s => s.ReportLostAsync(new TransferReasonCommand(id, "Vehicle ambushed on the road"), Ct));

        Assert.Equal(TransferRequestStatuses.LostInTransit, result.StatusCode);
        Assert.NotNull(result.DiscrepancyNumbers);
        Assert.Single(result.DiscrepancyNumbers!);
        await using var context = e.W.Host.NewContext();
        var discrepancy = await context.Discrepancies.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(DiscrepancyTypes.MissingItem, discrepancy.DiscrepancyTypeCode);
        await Assert.ThrowsAsync<BusinessRuleException>(() => e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(id, "Capt Rao"), Ct)));
    }

    [Fact]
    public async Task Returned_to_the_Kote_puts_the_stock_back_at_the_sending_store()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();
        await e.RunToInTransitAsync(id);
        Assert.Equal(5, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From, HoldingPresences.InTransit));

        await e.As(e.Nco, s => s.ReturnToKoteAsync(new TransferReasonCommand(id, "Consignee refused delivery"), Ct));

        Assert.Equal(TransferRequestStatuses.ReturnedToKote, (await e.ViewAsync(id)).StatusCode);
        Assert.Equal(40, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From, HoldingPresences.InStore));
        Assert.Equal(0, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.From, HoldingPresences.InTransit));
        Assert.Equal(0, await e.QuantityAtAsync(e.W.Core.Helmet.Id, e.To));
    }

    [Fact]
    public async Task A_temporary_transfer_is_flagged_overdue_after_its_end_date()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync(temporary: true, returnOn: new DateOnly(2026, 2, 1));
        await e.RunToInTransitAsync(id);
        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(id, "Capt Rao"), Ct));

        Assert.False((await e.ViewAsync(id)).IsOverdue);
        e.W.Host.Clock.UtcNow = new DateTime(2026, 2, 5, 6, 0, 0, DateTimeKind.Utc);
        Assert.True((await e.ViewAsync(id)).IsOverdue);
        var overdue = await e.As(e.Qm, s => s.ListAsync(new TransferFilter(e.W.Core.Battalion.Id), Ct));
        Assert.True(Assert.Single(overdue).IsOverdue);
    }

    [Fact]
    public async Task The_three_prints_carry_the_transfer_number_and_the_pending_list_names_open_transfers()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync(temporary: true, returnOn: new DateOnly(2026, 3, 1));
        await e.ApproveAsync(id);
        await e.PrepareAsync(id);
        var number = (await e.ViewAsync(id)).TransferNumber;

        var voucher = await e.W.Host.RunAsync<TransferQueries, string>(q => q.DocumentAsync(TransferDocumentKinds.DispatchVoucher, id, Ct));
        var record = await e.W.Host.RunAsync<TransferQueries, string>(q => q.DocumentAsync(TransferDocumentKinds.TemporaryRecord, id, Ct));
        var pending = await e.W.Host.RunAsync<TransferQueries, string>(q => q.DocumentAsync(TransferDocumentKinds.PendingList, e.W.Core.Battalion.Id, Ct));

        Assert.Contains(number, voucher, StringComparison.Ordinal);
        Assert.Contains(number, record, StringComparison.Ordinal);
        Assert.Contains(number, pending, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_transfer_dispatch_cannot_be_received_through_the_general_dispatch_route()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();
        await e.RunToInTransitAsync(id);
        var dispatch = (await e.ViewAsync(id)).DispatchDocumentId!.Value;

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            e.W.As<Inventory.Application.Modules.Transactions.DocumentService, Inventory.Application.Modules.Transactions.DocumentCreated>(
                e.Nco, s => s.CreateDispatchReceiptAsync(new Inventory.Application.Modules.Transactions.CreateDispatchReceipt(dispatch, e.W.Now), Ct)));
        Assert.Contains("transfer desk", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(TransferRequestStatuses.InTransit, (await e.ViewAsync(id)).StatusCode);   // still waiting for the consignee's acknowledgement
    }

    [Fact]
    public async Task The_prints_show_readable_status_words_not_stored_codes()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();
        await e.RunToInTransitAsync(id);
        await e.As(e.Jco, s => s.ReportLostAsync(new TransferReasonCommand(id, "Vehicle ambushed"), Ct));

        var pending = await e.W.Host.RunAsync<TransferQueries, string>(q => q.DocumentAsync(TransferDocumentKinds.PendingList, e.W.Core.Battalion.Id, Ct));
        var voucher = await e.W.Host.RunAsync<TransferQueries, string>(q => q.DocumentAsync(TransferDocumentKinds.DispatchVoucher, id, Ct));

        Assert.Contains("Lost in transit", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("LOST_IN_TRANSIT", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("LOST_IN_TRANSIT", voucher, StringComparison.Ordinal);
    }

    private static Task<IReadOnlyList<Inventory.Application.Queries.WorkTask>> TasksOfAsync(World e, Guid user) =>
        e.W.As<Inventory.Application.Queries.WorkflowQueries, IReadOnlyList<Inventory.Application.Queries.WorkTask>>(user, q => q.TasksAsync(Ct));

    [Fact]
    public async Task Each_role_is_given_the_transfer_task_for_its_own_step()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();

        Assert.Contains(await TasksOfAsync(e, e.Co), t => t.Kind == "TRANSFER" && t.SubjectId == id && t.ActionCode == "APPROVE");
        Assert.DoesNotContain(await TasksOfAsync(e, e.Nco), t => t.Kind == "TRANSFER");   // nothing for the Kote NCO until it is approved

        await e.ApproveAsync(id);
        Assert.Contains(await TasksOfAsync(e, e.Nco), t => t.Kind == "TRANSFER" && t.ActionCode == "PREPARE");
        await e.PrepareAsync(id);
        Assert.Contains(await TasksOfAsync(e, e.Jco), t => t.Kind == "TRANSFER" && t.ActionCode == "VERIFY");
        await e.VerifyAsync(id);
        Assert.Contains(await TasksOfAsync(e, e.Nco), t => t.Kind == "TRANSFER" && t.ActionCode == "CARRIER");
        await e.SignAsync(id);
        Assert.Contains(await TasksOfAsync(e, e.Nco), t => t.Kind == "TRANSFER" && t.ActionCode == "RECEIVE");
        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(id, "Capt Rao"), Ct));
        Assert.Contains(await TasksOfAsync(e, e.Qm), t => t.Kind == "TRANSFER" && t.ActionCode == "ACCOUNT");
        await e.As(e.Qm, s => s.AccountAsync(id, Ct));
        Assert.DoesNotContain(await TasksOfAsync(e, e.Qm), t => t.Kind == "TRANSFER");
    }

    [Fact]
    public async Task The_Quartermaster_is_alerted_to_an_overdue_temporary_transfer_and_to_a_missing_acknowledgement()
    {
        using var e = await CreateAsync();
        await using (var context = e.W.Host.NewContext())
        {
            context.Settings.Add(new Inventory.Domain.Modules.Administration.Setting
            {
                SettingKey = Inventory.Application.Modules.Administration.SettingKeys.TransferAckDays, SettingValue = "3",
                ValueTypeCode = Inventory.Domain.Modules.Administration.SettingValueTypes.String,
            });
            await context.SaveChangesAsync(Ct);
        }

        var silent = await e.RaiseAsync();
        await e.RunToInTransitAsync(silent);
        var temporary = await e.RaiseAsync(temporary: true, returnOn: new DateOnly(2026, 2, 1));
        await e.RunToInTransitAsync(temporary);
        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(temporary, "Capt Rao"), Ct));

        Assert.DoesNotContain(await TasksOfAsync(e, e.Qm), t => t.ActionCode is "OVERDUE" or "NO_ACK");   // nothing is late yet
        e.W.Host.Clock.UtcNow = new DateTime(2026, 2, 10, 6, 0, 0, DateTimeKind.Utc);

        var tasks = await TasksOfAsync(e, e.Qm);
        Assert.Contains(tasks, t => t.SubjectId == silent && t.ActionCode == "NO_ACK");
        Assert.Contains(tasks, t => t.SubjectId == temporary && t.ActionCode == "OVERDUE");
        Assert.True((await e.ViewAsync(silent)).AckOverdue);
    }

    private static async Task SetSettingAsync(World e, string key, string value)
    {
        await using var context = e.W.Host.NewContext();
        var row = await context.Settings.SingleOrDefaultAsync(s => s.SettingKey == key, Ct);
        if (row is null)
        {
            context.Settings.Add(new Inventory.Domain.Modules.Administration.Setting { SettingKey = key, SettingValue = value, ValueTypeCode = Inventory.Domain.Modules.Administration.SettingValueTypes.String });
        }
        else
        {
            row.SettingValue = value;
        }

        await context.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task The_sweep_opens_one_discrepancy_per_line_for_a_late_acknowledgement_only_when_both_settings_allow_it()
    {
        using var e = await CreateAsync();
        var id = await e.RaiseAsync();
        await e.RunToInTransitAsync(id);
        e.W.Host.Clock.UtcNow = new DateTime(2026, 2, 10, 6, 0, 0, DateTimeKind.Utc);
        await using (var periodContext = e.W.Host.NewContext())
        {
            periodContext.Add(new AccountingPeriod { UnitId = e.W.Core.Battalion.Id, StartDate = new DateOnly(2026, 2, 1), EndDate = new DateOnly(2026, 2, 28) });
            await periodContext.SaveChangesAsync(Ct);
        }

        // Nothing is configured: nothing happens, however late.
        Assert.Equal(0, await e.W.Host.RunAsync<TransferService, int>(s => s.SweepAcknowledgementsAsync(Ct)));

        await SetSettingAsync(e, Inventory.Application.Modules.Administration.SettingKeys.TransferAckDays, "3");
        Assert.Equal(0, await e.W.Host.RunAsync<TransferService, int>(s => s.SweepAcknowledgementsAsync(Ct)));   // days alone are not enough

        await SetSettingAsync(e, Inventory.Application.Modules.Administration.SettingKeys.TransferAckAutoDiscrepancy, "true");
        Assert.Equal(1, await e.W.Host.RunAsync<TransferService, int>(s => s.SweepAcknowledgementsAsync(Ct)));
        Assert.Equal(0, await e.W.Host.RunAsync<TransferService, int>(s => s.SweepAcknowledgementsAsync(Ct)));   // once only

        await using var context = e.W.Host.NewContext();
        Assert.Equal(1, await context.Discrepancies.CountAsync(Ct));
        Assert.Equal(TransferRequestStatuses.InTransit, (await e.ViewAsync(id)).StatusCode);   // a late acknowledgement can still arrive
        await e.As(e.Nco, s => s.ReceiveAsync(new ReceiveTransfer(id, "Capt Rao"), Ct));
        Assert.Equal(TransferRequestStatuses.Transferred, (await e.ViewAsync(id)).StatusCode);
    }

    [Fact]
    public async Task The_sweep_leaves_a_transfer_alone_that_is_not_yet_late()
    {
        using var e = await CreateAsync();
        await SetSettingAsync(e, Inventory.Application.Modules.Administration.SettingKeys.TransferAckDays, "3");
        await SetSettingAsync(e, Inventory.Application.Modules.Administration.SettingKeys.TransferAckAutoDiscrepancy, "true");
        var id = await e.RaiseAsync();
        await e.RunToInTransitAsync(id);
        e.W.Host.Clock.UtcNow = new DateTime(2026, 1, 17, 6, 0, 0, DateTimeKind.Utc);   // two days after the carrier signed

        Assert.Equal(0, await e.W.Host.RunAsync<TransferService, int>(s => s.SweepAcknowledgementsAsync(Ct)));
    }
}
