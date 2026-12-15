using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Reconciliation;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP W-19: appointment handover, counted by a completed verification and accepted only by the incoming holder.</summary>
public sealed class KoteHandoverTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_handover_is_counted_by_a_completed_verification_and_accepted_only_by_the_incoming_holder()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.ReceiveAsync(w.Helmets(5));
        var outgoing = w.Core.Rifleman.Id;
        var incoming = w.Core.Signaller.Id;
        var clerk = await w.Host.CreateUserWithGrantAsync("clerk", w.Core.Battalion.Id, true, [PermissionCatalog.ReconciliationRecord, PermissionCatalog.StockView]);
        var incomingUser = await w.Host.CreateUserWithGrantAsync("incoming", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);
        var outgoingUser = await w.Host.CreateUserWithGrantAsync("outgoing", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);
        await using (var context = w.Host.NewContext())
        {
            (await context.Users.SingleAsync(u => u.Id == incomingUser, Ct)).PersonId = incoming;
            (await context.Users.SingleAsync(u => u.Id == outgoingUser, Ct)).PersonId = outgoing;
            await context.SaveChangesAsync(Ct);
        }

        var same = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<HandoverService, Guid>(clerk, s => s.InitiateAsync(w.Core.Battalion.Id, w.Core.Quartermaster.Id, outgoing, outgoing, "Order 9/2026", Ct)));
        Assert.Equal("rec.handover.same_person", same.Code);
        var handoverId = await w.As<HandoverService, Guid>(clerk, s => s.InitiateAsync(w.Core.Battalion.Id, w.Core.Quartermaster.Id, outgoing, incoming, "Order 9/2026", Ct));

        var uncounted = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<HandoverService, bool>(incomingUser, async s => { await s.AcceptAsync(handoverId, null, Ct); return true; }));
        Assert.Equal("rec.handover.state", uncounted.Code);
        var openVerification = await w.Run<ReconciliationService, Guid>(s => s.StartVerificationAsync(w.Core.Battalion.Id, w.Core.Store.Id, w.Now, "Handover count", null, Ct));
        var notDone = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<HandoverService, bool>(clerk, async s => { await s.LinkVerificationAsync(handoverId, openVerification, Ct); return true; }));
        Assert.Equal("rec.handover.verification", notDone.Code);

        await w.Run<ReconciliationService>(s => s.AddMemberAsync(openVerification, w.Core.Signaller.Id, "Incoming holder", Ct));
        await w.Run<ReconciliationService>(s => s.AddMemberAsync(openVerification, w.Core.Rifleman.Id, "Outgoing holder", Ct));
        await w.Run<ReconciliationService, IReadOnlyList<Guid>>(s => s.CompleteVerificationAsync(openVerification, Ct));
        await w.As<HandoverService, bool>(clerk, async s => { await s.LinkVerificationAsync(handoverId, openVerification, Ct); return true; });

        var notIncoming = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<HandoverService, bool>(outgoingUser, async s => { await s.AcceptAsync(handoverId, null, Ct); return true; }));
        Assert.Equal("rec.handover.incoming_only", notIncoming.Code);
        var roleAdmin = await w.Host.CreateUserWithGrantAsync("roleadmin", w.Core.Battalion.Id, true, [PermissionCatalog.RoleManage, PermissionCatalog.StockView]);
        Guid appointmentRole;
        await using (var context = w.Host.NewContext())
        {
            appointmentRole = (await context.UserRoles.SingleAsync(g => g.UserId == outgoingUser, Ct)).RoleId;
        }

        await w.As<AppointmentAccessService, bool>(roleAdmin, async s => { await s.AttachRoleAsync(w.Core.Quartermaster.Id, appointmentRole, Ct); return true; });
        var attachedTwice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<AppointmentAccessService, bool>(roleAdmin, async s => { await s.AttachRoleAsync(w.Core.Quartermaster.Id, appointmentRole, Ct); return true; }));
        Assert.Equal("rec.appointment_role.exists", attachedTwice.Code);
        await w.As<HandoverService, bool>(incomingUser, async s => { await s.AcceptAsync(handoverId, "Counted and correct", Ct); return true; });

        await using (var grants = w.Host.NewContext())
        {
            var outgoingGrant = await grants.UserRoles.SingleAsync(g => g.UserId == outgoingUser && g.RoleId == appointmentRole, Ct);
            Assert.NotNull(outgoingGrant.ValidTo);
            Assert.True(await grants.UserRoles.AnyAsync(g => g.UserId == incomingUser && g.RoleId == appointmentRole && g.ValidTo == null, Ct));
        }

        var listed = await w.As<ListQueries, Page<HandoverListItem>>(clerk, q => q.HandoversAsync(new ListFilter(UnitId: w.Core.Battalion.Id), new PageRequest(), Ct));
        var listedRow = Assert.Single(listed.Items);
        Assert.Equal((HandoverStatuses.Accepted, openVerification), (listedRow.StatusCode, listedRow.VerificationId));

        await using var after = w.Host.NewContext();
        var handover = await after.Handovers.SingleAsync(Ct);
        Assert.Equal((HandoverStatuses.Accepted, openVerification, incomingUser), (handover.StatusCode, handover.VerificationId, handover.DecidedByUserId));
    }
}