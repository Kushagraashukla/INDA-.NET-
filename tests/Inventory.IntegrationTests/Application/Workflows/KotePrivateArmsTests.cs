using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Reconciliation;
using Inventory.Application.Queries;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Reconciliation;
using Inventory.Infrastructure.Persistence;
using Inventory.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>Kote SOP W-20: private arms are authorised first; deposits and withdrawals are ordered and append-only.</summary>
public sealed class KotePrivateArmsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_private_arm_is_authorised_by_someone_else_before_it_can_be_deposited_and_movements_are_ordered_and_immutable()
    {
        using var w = await WorkflowWorld.CreateAsync();
        await w.RequireApprovalAsync(ApprovalActions.PrivateArm);
        var custodian = await w.Host.CreateUserWithGrantAsync("pvt", w.Core.Battalion.Id, true, [PermissionCatalog.PrivateArmsRecord, PermissionCatalog.StockView]);
        var outsider = await w.Host.CreateUserWithGrantAsync("outsider", w.Core.Battalion.Id, true, [PermissionCatalog.StockView]);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<PrivateArmsService, Guid>(outsider, s => s.RegisterAsync(w.Core.Battalion.Id, w.Core.Rifleman.Id, "Sporting rifle", "PV-1", "Licence 77", Ct)));
        var armId = await w.As<PrivateArmsService, Guid>(custodian, s => s.RegisterAsync(w.Core.Battalion.Id, w.Core.Rifleman.Id, "Sporting rifle", "PV-1", "Licence 77", Ct));
        var early = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<PrivateArmsService, bool>(custodian, async s => { await s.DepositAsync(armId, null, Ct); return true; }));
        Assert.Equal("pvt.not_authorised", early.Code);

        Guid requestId;
        await using (var context = w.Host.NewContext())
        {
            requestId = (await context.PrivateArms.SingleAsync(Ct)).ApprovalRequestId!.Value;
        }

        await Assert.ThrowsAnyAsync<Exception>(() => w.As<ApprovalService, string>(custodian, s => s.DecideAsync(requestId, true, null, Ct)));
        await w.As<ApprovalService, string>(w.CheckerUserId, s => s.DecideAsync(requestId, true, null, Ct));

        var notDeposited = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<PrivateArmsService, bool>(custodian, async s => { await s.WithdrawAsync(armId, null, Ct); return true; }));
        Assert.Equal("pvt.state", notDeposited.Code);
        await w.As<PrivateArmsService, bool>(custodian, async s => { await s.DepositAsync(armId, "Leave", Ct); return true; });
        var twice = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As<PrivateArmsService, bool>(custodian, async s => { await s.DepositAsync(armId, null, Ct); return true; }));
        Assert.Equal("pvt.state", twice.Code);
        await w.As<PrivateArmsService, bool>(custodian, async s => { await s.WithdrawAsync(armId, "Back from leave", Ct); return true; });

        var listed = await w.As<ListQueries, Page<PrivateArmListItem>>(custodian, q => q.PrivateArmsAsync(new ListFilter(UnitId: w.Core.Battalion.Id), new PageRequest(), Ct));
        var row = Assert.Single(listed.Items);
        Assert.Equal("PV-1", row.SerialNumber);
        Assert.False(row.IsDeposited);
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As<ListQueries, Page<PrivateArmListItem>>(w.CheckerUserId, q => q.PrivateArmsAsync(new ListFilter(UnitId: Guid.NewGuid()), new PageRequest(), Ct)));

        await using var after = w.Host.NewContext();
        Assert.Equal([PrivateArmMovements.Deposit, PrivateArmMovements.Withdraw], await after.PrivateArmMovements.OrderBy(m => m.MovedAt).ThenBy(m => m.Id).Select(m => m.KindCode).ToListAsync(Ct));
        SqliteConstraint.AssertTrigger(
            await Assert.ThrowsAnyAsync<Exception>(() => w.Host.Database.ExecuteAsync("UPDATE rec_private_arm_movement SET remarks = 'edited';", Ct)), SchemaSql.Messages.AppendOnly);
    }
}