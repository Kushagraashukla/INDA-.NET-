using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Assignments;
using Inventory.Application.Modules.Inventory;
using Inventory.Application.Modules.Transactions;
using Inventory.Domain.Modules.Administration;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Inventory;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// Operational test world on top of <see cref="ServiceTestHost"/>: an open January 2026 period for
/// the battalion, a second (company) store with its own custodian, a checker user whose role is the
/// approver of every action configured to need approval, a cartridge lot and helpers to post documents.
/// By default no action needs approval; tests switch actions to the checker with <see cref="RequireApprovalAsync"/>.
/// </summary>
internal sealed class WorkflowWorld : IDisposable
{
    private WorkflowWorld(ServiceTestHost host) => Host = host;

    public ServiceTestHost Host { get; }

    public Store CompanyStore { get; private set; } = null!;

    public Appointment CompanyQuartermaster { get; private set; } = null!;

    public Lot CartridgeLot { get; private set; } = null!;

    public Guid CheckerUserId { get; private set; }

    public Guid CheckerRoleId { get; private set; }

    public Guid PeriodId { get; private set; }

    public LookupValue DefectCondition { get; private set; } = null!;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Clock of the test host: 2026-01-15T06:00Z. Effective times default to one hour earlier.</summary>
    public DateTime Now => Host.Clock.UtcNow;

    public DateTime Earlier => Now.AddHours(-1);

    public Guid AdminUserId => Host.AdminUserId;

    public Persistence.Core.CoreWorld Core => Host.World;

    public static async Task<WorkflowWorld> CreateAsync()
    {
        var world = new WorkflowWorld(await ServiceTestHost.CreateAsync());
        await world.SeedAsync();
        return world;
    }

    private async Task SeedAsync()
    {
        CheckerUserId = await Host.CreateUserWithGrantAsync("checker", Core.Battalion.Id, includeSubunits: true, [PermissionCatalog.ApprovalDecide]);
        await using var context = Host.NewContext();
        CheckerRoleId = await context.Roles.Where(r => r.RoleCode == "ROLE_CHECKER").Select(r => r.Id).SingleAsync(Ct);

        CompanyQuartermaster = new Appointment { UnitId = Core.AlphaCompany.Id, AppointmentCode = "COY_QM", Title = "Company QM" };
        CompanyStore = new Store
        {
            StoreCode = "A_COY_STORE", Name = "A Coy Store", UnitId = Core.AlphaCompany.Id, LocationId = Core.Site.Id, StoreTypeValueId = Core.Central.Id, CustodianAppointmentId = CompanyQuartermaster.Id,
        };
        CartridgeLot = new Lot { ItemTypeId = Core.Cartridge.Id, LotNumber = "LOT-1" };
        var conditions = new LookupList { ListCode = "RETURN_CONDITION", Name = "Return condition" };
        DefectCondition = new LookupValue { LookupListId = conditions.Id, ValueCode = "DEFECT_REPORTED", Name = "Defect reported" };
        var period = new AccountingPeriod { UnitId = Core.Battalion.Id, StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2026, 1, 31) };
        PeriodId = period.Id;
        context.AddRange(CompanyQuartermaster, CompanyStore, CartridgeLot, conditions, DefectCondition, period);

        // The core "Rifle" is controlled; the workflow tests are about other rules, so safeguards are off here
        // (ControlledAndSoldierTests switches them on).
        context.Settings.Add(new Domain.Modules.Administration.Setting
        {
            SettingKey = Inventory.Application.Modules.Administration.SettingKeys.ControlledItemSafeguards, SettingValue = "false",
            ValueTypeCode = Domain.Modules.Administration.SettingValueTypes.Boolean,
        });

        // Likewise the record controls of the Kote SOP (authority/voucher references, acknowledgement): the
        // KoteRecordControlsTests switch them on.
        foreach (var key in new[] { Inventory.Application.Modules.Administration.SettingKeys.RequireReferences, Inventory.Application.Modules.Administration.SettingKeys.RequireAcknowledgement, Inventory.Application.Modules.Administration.SettingKeys.RequireWriteOffBasis, Inventory.Application.Modules.Administration.SettingKeys.SeparateAmmunitionAccount })
        {
            context.Settings.Add(new Domain.Modules.Administration.Setting { SettingKey = key, SettingValue = "false", ValueTypeCode = Domain.Modules.Administration.SettingValueTypes.Boolean });
        }

        // Installation-wide: nothing needs approval unless a test says so.
        foreach (var action in DocumentKinds.All.Select(DocumentKinds.ActionCode).Concat([ApprovalActions.Inspection, ApprovalActions.Resolution]))
        {
            context.Add(new ApprovalRule { ActionCode = action, RequiresApproval = false, EffectiveFrom = new DateOnly(2026, 1, 1) });
        }

        await context.SaveChangesAsync(Ct);
    }

    /// <summary>A battalion-scoped rule (more specific than the installation-wide default) requiring one checker step.</summary>
    public async Task RequireApprovalAsync(string actionCode, int steps = 1, bool allowPriorStepApprover = false)
    {
        await using var context = Host.NewContext();
        var rule = new ApprovalRule { ActionCode = actionCode, ScopeUnitId = Core.Battalion.Id, RequiresApproval = true, EffectiveFrom = new DateOnly(2026, 1, 1) };
        context.Add(rule);
        for (var i = 1; i <= steps; i++)
        {
            context.Add(new ApprovalRuleStep { RuleId = rule.Id, StepNo = i, RequiredRoleId = CheckerRoleId, AllowPriorStepApprover = allowPriorStepApprover });
        }

        await context.SaveChangesAsync(Ct);
    }

    public Task<T> As<TService, T>(Guid userId, Func<TService, Task<T>> action)
        where TService : notnull
    {
        Host.CurrentUser.UserId = userId;
        return RunRestoringAsync(action);
    }

    public Task<T> Run<TService, T>(Func<TService, Task<T>> action)
        where TService : notnull => Host.RunAsync(action);

    public Task Run<TService>(Func<TService, Task> action)
        where TService : notnull => Host.RunAsync(action);

    public async Task<Guid> RegisterRifleAsync(string serial) =>
        await Host.RunAsync<CatalogueService, Guid>(s => s.RegisterSerializedItemAsync(Core.Rifle.Id, serial, null, Ct));

    /// <summary>Creates and submits a document; returns its id (posted at once when no approval applies).</summary>
    public async Task<Guid> PostAsync(CreateDocument command)
    {
        var created = await Host.RunAsync<DocumentService, DocumentCreated>(s => s.CreateAsync(command, Ct));
        await Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.DocumentId, Ct));
        return created.DocumentId;
    }

    /// <summary>Receipt into the battalion store, owned by the battalion.</summary>
    public Task<Guid> ReceiveAsync(params DocumentLineInput[] lines) =>
        PostAsync(new CreateDocument(DocumentKinds.Receipt, Core.Battalion.Id, Earlier, lines, ToStoreId: Core.Store.Id, OwnerUnitId: Core.Battalion.Id));

    public async Task<AssignmentCreated> IssueToRiflemanAsync(params DocumentLineInput[] lines)
    {
        var created = await Host.RunAsync<AssignmentService, AssignmentCreated>(s => s.IssueAsync(
            new IssueOnAssignment(Core.Battalion.Id, Core.Store.Id, Core.Rifleman.Id, null, Earlier, new DateOnly(2026, 1, 15), lines), Ct));
        await Host.RunAsync<DocumentService, SubmissionResult>(s => s.SubmitAsync(created.IssueDocumentId, Ct));
        return created;
    }

    public DocumentLineInput Helmets(int quantity) => new(Core.Helmet.Id, quantity);

    public DocumentLineInput Rifle(Guid serialId) => new(Core.Rifle.Id, 1, serialId);

    public DocumentLineInput Cartridges(int quantity) => new(Core.Cartridge.Id, quantity, LotId: CartridgeLot.Id);

    public async Task<List<Holding>> HoldingsAsync(Guid itemTypeId)
    {
        await using var context = Host.NewContext();
        return await context.Holdings.AsNoTracking().Where(h => h.ItemTypeId == itemTypeId).ToListAsync(Ct);
    }

    public async Task<List<LedgerEntry>> LedgerAsync(Guid documentId)
    {
        await using var context = Host.NewContext();
        return await context.LedgerEntries.AsNoTracking().Where(e => e.DocumentId == documentId).OrderBy(e => e.EntrySeq).ToListAsync(Ct);
    }

    public async Task<TransactionDocument> DocumentAsync(Guid documentId)
    {
        await using var context = Host.NewContext();
        return await context.Documents.AsNoTracking().SingleAsync(d => d.Id == documentId, Ct);
    }

    public async Task<List<DocumentLine>> LinesAsync(Guid documentId)
    {
        await using var context = Host.NewContext();
        return await context.DocumentLines.AsNoTracking().Where(l => l.DocumentId == documentId).OrderBy(l => l.LineNo).ToListAsync(Ct);
    }

    public void Dispose() => Host.Dispose();

    private async Task<T> RunRestoringAsync<TService, T>(Func<TService, Task<T>> action)
        where TService : notnull
    {
        try
        {
            return await Host.RunAsync(action);
        }
        finally
        {
            Host.CurrentUser.UserId = Host.AdminUserId;
        }
    }
}
