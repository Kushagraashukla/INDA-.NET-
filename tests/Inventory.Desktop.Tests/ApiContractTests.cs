using System.IO;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;
using Inventory.Desktop.ViewModels.Pages;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Inventory.Desktop.Tests;

/// <summary>
/// The desktop client against the real API, hosted in-process over a real SQLite file (ADR-17):
/// first-time setup, sign-in, mandatory password change, capability discovery, a receipt made by a
/// maker through the Receive view model, the maker–checker rule, and the approval by a checker
/// through the Approvals view model. Proves the client's contracts match the API, not just stubs.
/// </summary>
[Collection(SharedUiState.Name)]
public sealed class ApiContractTests : IDisposable
{
    private const string AdminPassword = "Admin-Pass-2026";
    private const string UserPassword = "Temp-Pass-2026";
    private const string OwnPassword = "Own-Pass-2026!";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "inv-desktop-tests", Guid.NewGuid().ToString("N"));
    private readonly ApiFactory _factory;

    public ApiContractTests()
    {
        Directory.CreateDirectory(_folder);
        _factory = new ApiFactory(Path.Combine(_folder, "inventory.db"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _factory.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // a locked temp file is left for the OS to clean
        }
    }

    private ClientWorld NewClient() => new(_factory.CreateClient());

    [Fact]
    public async Task Setup_sign_in_receipt_and_maker_checker_approval_work_end_to_end()
    {
        // ---- First-time setup through the client contracts
        var admin = NewClient();
        Assert.True((await admin.Api.SetupStatusAsync(Ct)).SetupPending);
        var token = (await File.ReadAllTextAsync(Path.Combine(_folder, "setup-token.txt"), Ct)).Trim();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var setup = await admin.Api.SetUpAsync(new InitialSetup(token, "HQ", "Headquarters", "DEMO", "Demonstration Unit", "admin", "Demo Administrator",
            AdminPassword, today.AddDays(-30), today.AddDays(60)), Ct);
        Assert.False((await admin.Api.SetupStatusAsync(Ct)).SetupPending);

        // ---- Administrator: sign in, discover access, create reference data
        var adminLogin = await admin.Api.SignInAsync("admin", AdminPassword, Ct);
        admin.ApiSession.Start(adminLogin.Token!);
        var unit = Assert.Single(await admin.Api.UnitsAsync(Ct));
        Assert.Equal(setup.RootUnitId, unit.Id);
        var adminCaps = CapabilityProbe.Resolve(await admin.Api.MeAsync(Ct), unit, [unit]);
        Assert.Contains(Capability.UserManage, adminCaps);
        Assert.Contains(Capability.StockView, adminCaps);
        Assert.DoesNotContain(Capability.ApprovalDecide, adminCaps); // the setup administrator is not a checker

        var location = await admin.Api.CreateLocationAsync(new CreateLocation("LOC-1", "Main Building", null, unit.Id), Ct);
        var custodian = await admin.Client.PostAsync<IdResponse>("api/organization/appointments", new { unitId = unit.Id, appointmentCode = "QM", title = "Quartermaster (demo)" }, Ct);
        var store = await admin.Api.CreateStoreAsync(new CreateStore("MAIN", "Main Store", unit.Id, location.Id, null, custodian.Id), Ct);
        var category = await admin.Client.PostAsync<IdResponse>("api/catalogue/categories", new { categoryCode = "GEN", name = "General stores", sortOrder = 10 }, Ct);
        var each = (await admin.Api.LookupsAsync(Ct)).Single(l => l.ListCode == "UNIT_OF_MEASURE").Values.Single(v => v.ValueCode == "EA");
        var helmet = await admin.Client.PostAsync<IdResponse>("api/catalogue/item-types", new
        {
            categoryId = category.Id, itemCode = "HLM-01", nomenclature = "Helmet, combat (demo)", trackingModeCode = "QUANTITY",
            isLotTracked = false, isConsumable = false, requiresCaseReturn = false, unitOfMeasureValueId = each.Id, isControlled = false,
        }, Ct);

        var role = await admin.Api.CreateRoleAsync(new CreateRole("STOREKEEPER", "Storekeeper (demo)", null), Ct);
        foreach (var permission in new[] { "trx.document.create", "trx.document.post", "inv.stock.view", "asg.manage", "per.manage", "apr.decide" })
        {
            await admin.Api.GrantPermissionAsync(role.Id, permission, Ct);
        }

        var approverRole = (await admin.Api.RolesAsync(new ListQuery(Take: 50), Ct)).Items.Single(r => r.RoleCode == "APPROVER");
        var viewerRole = await admin.Api.CreateRoleAsync(new CreateRole("VIEWER", "Stock viewer (demo)", null), Ct);
        await admin.Api.GrantPermissionAsync(viewerRole.Id, "inv.stock.view", Ct);

        var maker = await admin.Api.CreateUserAsync(new CreateUser("maker", "Demo Maker", UserPassword, null), Ct);
        var checker = await admin.Api.CreateUserAsync(new CreateUser("checker", "Demo Checker", UserPassword, null), Ct);
        var receivingId = (await admin.Api.RegisterPersonAsync(new RegisterPerson("DEMO-0001", "Receiving Authority (Demo)", null, null, null, null), Ct)).Id;
        await admin.Api.GrantRoleAsync(new GrantRole(maker.Id, role.Id, unit.Id, true, today.AddDays(-30), null), Ct);
        await admin.Api.GrantRoleAsync(new GrantRole(checker.Id, approverRole.Id, unit.Id, true, today.AddDays(-30), null), Ct);
        await admin.Api.GrantRoleAsync(new GrantRole(checker.Id, viewerRole.Id, unit.Id, true, today.AddDays(-30), null), Ct);

        // ---- Maker: first sign-in requires a password change before any work
        var makerClient = NewClient();
        var makerLogin = await makerClient.Api.SignInAsync("maker", UserPassword, Ct);
        Assert.True(makerLogin.MustChangePassword);
        makerClient.ApiSession.Start(makerLogin.Token!);
        var blocked = await Assert.ThrowsAsync<ApiException>(() => makerClient.Api.DocumentsAsync(new ListQuery(Take: 1, UnitId: unit.Id), Ct));
        Assert.Equal("idn.password.change_required", blocked.Code);
        await makerClient.Api.ChangePasswordAsync(UserPassword, OwnPassword, Ct);

        var makerCaps = CapabilityProbe.Resolve(await makerClient.Api.MeAsync(Ct), unit, [unit]);
        Assert.Contains(Capability.StockView, makerCaps);
        Assert.Contains(Capability.ApprovalDecide, makerCaps);
        Assert.DoesNotContain(Capability.UserManage, makerCaps);
        makerClient.Session.Start(makerLogin.UserId, "maker", DateTime.UtcNow);
        makerClient.Session.Units.Add(unit);
        makerClient.Session.SetContext(unit, makerCaps);
        await makerClient.Reference.LoadAsync(Ct);

        // ---- Maker records a receipt through the Receive screen's view model
        var receive = new ReceiveViewModel(makerClient.Context)
        {
            ToStore = makerClient.Reference.Stores.Single(s => s.Id == store.Id),
            OwnerUnit = unit,
            SourceReference = "CRV-DEMO-001",
            AuthorityReference = "Supply order 12/2026",
            Custodian = new PersonListItem(receivingId, "DEMO-0001", "Receiving Authority (Demo)", null, "ACTIVE", null),
        };
        receive.Lines[0].Item = makerClient.Reference.ItemTypes.Single(i => i.Id == helmet.Id);
        receive.Lines[0].Quantity = "10";
        receive.ReviewCommand.Execute(null);
        Assert.Equal(WorkflowStep.Review, receive.Step);
        await receive.SubmitCommand.ExecuteAsync(null);
        Assert.True(receive.Step == WorkflowStep.Done, receive.ActionMessage?.Title);
        Assert.Equal("SUBMITTED", receive.ResultStatus); // the seeded rule requires an approver

        // ---- Maker sees the request but may not decide it (screen and API agree)
        var makerApprovals = new ApprovalsViewModel(makerClient.Context);
        await makerApprovals.OnNavigatedToAsync(null, Ct);
        await WaitUntilAsync(() => makerApprovals.EligibilityKnown);
        Assert.False(makerApprovals.CanDecide);
        var own = await Assert.ThrowsAsync<ApiException>(() => makerClient.Api.DecideAsync(makerApprovals.Selected!.Request.Id, true, null, Ct));
        Assert.Equal("apr.maker_checker", own.Code);

        // ---- Checker approves through the Approvals screen's view model
        var checkerClient = NewClient();
        var checkerLogin = await checkerClient.Api.SignInAsync("checker", UserPassword, Ct);
        checkerClient.ApiSession.Start(checkerLogin.Token!);
        await checkerClient.Api.ChangePasswordAsync(UserPassword, OwnPassword, Ct);
        var checkerCaps = CapabilityProbe.Resolve(await checkerClient.Api.MeAsync(Ct), unit, [unit]);
        checkerClient.Session.Start(checkerLogin.UserId, "checker", DateTime.UtcNow);
        checkerClient.Session.Units.Add(unit);
        checkerClient.Session.SetContext(unit, checkerCaps);
        await checkerClient.Reference.LoadAsync(Ct);

        var approvals = new ApprovalsViewModel(checkerClient.Context);
        await approvals.OnNavigatedToAsync(null, Ct);
        await WaitUntilAsync(() => approvals.EligibilityKnown);
        Assert.True(approvals.CanDecide, approvals.DecisionBlockedReason);
        Assert.Equal(10, Assert.Single(approvals.SubjectLines).Quantity);
        await approvals.ApproveCommand.ExecuteAsync(null);
        Assert.Null(approvals.ActionMessage); // no error
        Assert.Equal(MessageSeverity.Success, checkerClient.Feed.Current?.Severity);

        // ---- The receipt is now recorded and the stock is visible
        var document = await checkerClient.Api.DocumentAsync(receive.ResultDocumentId!.Value, Ct);
        Assert.Equal("POSTED", document.Document.StatusCode);
        var position = await makerClient.Api.StoreStockPositionAsync(store.Id, Ct);
        Assert.Equal(10, Assert.Single(position).InStore);
        var holdings = await makerClient.Api.StoreHoldingsAsync(store.Id, Ct);
        Assert.Equal(unit.Id, Assert.Single(holdings).OwnerUnitId);
    }

    [Fact]
    public async Task Serial_receipt_stock_check_and_inspection_work_through_the_screens_against_the_real_api()
    {
        // ---- Setup (administrator) through the API
        var admin = NewClient();
        var token = (await File.ReadAllTextAsync(Path.Combine(_folder, "setup-token.txt"), Ct)).Trim();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await admin.Api.SetUpAsync(new InitialSetup(token, "HQ", "Headquarters", "DEMO", "Demonstration Unit", "admin", "Demo Administrator", AdminPassword, today.AddDays(-30), today.AddDays(60)), Ct);
        admin.ApiSession.Start((await admin.Api.SignInAsync("admin", AdminPassword, Ct)).Token!);
        var unit = Assert.Single(await admin.Api.UnitsAsync(Ct));
        var location = await admin.Api.CreateLocationAsync(new CreateLocation("LOC-1", "Main Building", null, unit.Id), Ct);
        var custodian = await admin.Client.PostAsync<IdResponse>("api/organization/appointments", new { unitId = unit.Id, appointmentCode = "QM", title = "Quartermaster" }, Ct);
        var store = await admin.Api.CreateStoreAsync(new CreateStore("MAIN", "Main Store", unit.Id, location.Id, null, custodian.Id), Ct);
        var category = await admin.Api.CreateCategoryAsync(new CreateItemCategory("OPT", "Optics", null, null, 10), Ct);
        var each = (await admin.Api.LookupsAsync(Ct)).Single(l => l.ListCode == "UNIT_OF_MEASURE").Values.Single(v => v.ValueCode == "EA");
        var binocular = await admin.Api.CreateItemTypeAsync(new CreateItemType(category.Id, "BIN-1", "Binocular (demo)", null, null, "SERIALIZED", false, false, false, each.Id, false), Ct);
        var inspectionType = await admin.Client.PostAsync<IdResponse>("api/maintenance/inspection-types", new { typeCode = "OPT", name = "Optics check", frequencyMonths = 6 }, Ct);
        var template = await admin.Client.PostAsync<IdResponse>("api/maintenance/templates", new { templateCode = "OPT-1", inspectionTypeId = inspectionType.Id, name = "Optics checklist" }, Ct);
        await admin.Client.PostAsync<IdResponse>($"api/maintenance/templates/{template.Id}/items", new { parameterText = "Lenses clean", responseTypeCode = "PASS_FAIL", isMandatory = true }, Ct);
        await admin.Client.PostAsync($"api/maintenance/templates/{template.Id}/activate", new { effectiveFrom = today.AddDays(-1) }, Ct);
        await admin.Client.PostAsync<IdResponse>("api/maintenance/schedules", new { inspectionTypeId = inspectionType.Id, unitId = unit.Id, storeId = store.Id, nextDueDate = today.AddDays(-2) }, Ct);
        var noApproval = (await admin.Api.ApprovalRulesAsync(Ct)).Select(r => r.ActionCode).Distinct().ToList();
        foreach (var action in noApproval)
        {
            await admin.Api.CreateApprovalRuleAsync(new CreateApprovalRule(action, null, true, false, today.AddDays(-30), []), Ct); // demo: post at once
        }

        var role = await admin.Api.CreateRoleAsync(new CreateRole("STOREKEEPER", "Storekeeper", null), Ct);
        foreach (var permission in new[] { "trx.document.create", "trx.document.post", "inv.stock.view", "asg.manage", "per.manage", "mnt.record", "rec.record" })
        {
            await admin.Api.GrantPermissionAsync(role.Id, permission, Ct); // deliberately no inv.catalogue.manage
        }

        var keeper = await admin.Api.CreateUserAsync(new CreateUser("keeper", "Demo Keeper", UserPassword, null), Ct);
        var receivingId = (await admin.Api.RegisterPersonAsync(new RegisterPerson("DEMO-0001", "Receiving Authority (Demo)", null, null, null, null), Ct)).Id;
        await admin.Api.GrantRoleAsync(new GrantRole(keeper.Id, role.Id, unit.Id, true, today.AddDays(-30), null), Ct);

        // ---- Storekeeper signs in; access comes from /session/me
        var client = NewClient();
        var login = await client.Api.SignInAsync("keeper", UserPassword, Ct);
        client.ApiSession.Start(login.Token!);
        await client.Api.ChangePasswordAsync(UserPassword, OwnPassword, Ct);
        var profile = await client.Api.MeAsync(Ct);
        Assert.Equal("Demo Keeper", profile.DisplayName);
        var caps = CapabilityProbe.Resolve(profile, unit, [unit]);
        Assert.Contains(Capability.RecordStock, caps);
        Assert.Contains(Capability.MaintenanceView, caps);
        Assert.DoesNotContain(Capability.CatalogueManage, caps);
        client.Session.Start(login.UserId, "keeper", DateTime.UtcNow);
        client.Session.Profile = profile;
        client.Session.Units.Add(unit);
        client.Session.SetContext(unit, caps);
        await client.Reference.LoadAsync(Ct);

        // ---- Receive two new serial numbers without catalogue permission
        var receive = new ReceiveViewModel(client.Context)
        {
            ToStore = client.Reference.Stores.Single(), OwnerUnit = unit, SourceReference = "CRV-DEMO-002", AuthorityReference = "Supply order 13/2026",
            Custodian = new PersonListItem(receivingId, "DEMO-0001", "Receiving Authority (Demo)", null, "ACTIVE", null),
        };
        receive.Lines[0].Item = client.Reference.ItemTypes.Single(i => i.Id == binocular.Id);
        receive.Lines[0].Serials = "BN-501\nBN-502";
        receive.ReviewCommand.Execute(null);
        await receive.SubmitCommand.ExecuteAsync(null);
        Assert.True(receive.Step == WorkflowStep.Done, receive.ActionMessage?.Title);
        Assert.Equal("POSTED", receive.ResultStatus);
        client.Reference.ForgetSerials();

        // ---- Stock check: one serial present, one missing → one difference
        var count = new StockCountViewModel(client.Context);
        await count.OnNavigatedToAsync(null, Ct);
        await count.StartCommand.ExecuteAsync(null);
        Assert.True(count.IsOpen, count.ActionMessage?.Title);
        count.Item = client.Reference.ItemTypes.Single(i => i.Id == binocular.Id);
        await WaitUntilAsync(() => count.Serials.Count == 2);
        count.Serial = count.Serials.Single(s => s.Serial == "BN-501");
        count.CountedQuantity = "1";
        await count.RecordCountCommand.ExecuteAsync(null);
        count.Serial = count.Serials.Single(s => s.Serial == "BN-502");
        count.CountedQuantity = "0";
        await count.RecordCountCommand.ExecuteAsync(null);
        Assert.Equal(2, count.Counts.Count);
        Assert.Equal(1, count.Counts.Count(c => !c.Matches));
        await count.CompleteCommand.ExecuteAsync(null);
        var discrepancies = await client.Api.DiscrepanciesAsync(new ListQuery(UnitId: unit.Id, Status: "OPEN"), Ct);
        Assert.Equal(-1, Assert.Single(discrepancies.Items).QuantityDifference);

        // ---- Inspections: the overdue schedule is listed; an inspection is recorded with its checklist
        var inspections = new InspectionsViewModel(client.Context);
        await inspections.OnNavigatedToAsync(null, Ct);
        Assert.True(Assert.Single(inspections.Upcoming).IsOverdue);
        var inspection = new InspectionViewModel(client.Context);
        await inspection.OnNavigatedToAsync(inspections.Upcoming[0].Schedule, Ct);
        Assert.NotNull(inspection.Template);
        await inspection.CreateCommand.ExecuteAsync(null);
        Assert.True(inspection.CanEdit, inspection.ActionMessage?.Title ?? inspection.FormError);
        inspection.SelectedEquipment = inspection.Equipment.First(e => e.Serial == "BN-501");
        inspection.Answers.Single().Code = "PASS";
        await inspection.RecordItemCommand.ExecuteAsync(null);
        Assert.Single(inspection.Items);
        await inspection.SubmitCommand.ExecuteAsync(null);
        Assert.Equal("APPROVED", inspection.Status);
        var schedules = await client.Api.SchedulesAsync(unit.Id, Ct);
        Assert.True(schedules.Single().NextDueDate > today); // advanced by the API on approval
    }

    [Fact]
    public async Task The_client_reads_problem_details_and_health_from_the_real_api()
    {
        var client = NewClient();

        Assert.Equal("Healthy", (await client.Api.HealthAsync(Ct)).Status);
        var unauthenticated = await Assert.ThrowsAsync<ApiException>(() => client.Api.UnitsAsync(Ct));
        var badSignIn = await Assert.ThrowsAsync<ApiException>(() => client.Api.SignInAsync("nobody", "wrong-password", Ct));

        Assert.Equal(ApiErrorKind.Unauthorized, unauthenticated.Kind);
        Assert.Equal(ApiErrorKind.Unauthorized, badSignIn.Kind);
        Assert.False(string.IsNullOrEmpty(badSignIn.Title));
        Assert.DoesNotContain(" at ", badSignIn.Title, StringComparison.Ordinal);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, Ct);
        }

        Assert.True(condition(), "condition not reached");
    }

    private sealed class ApiFactory(string databaseFile) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Database:Path", databaseFile);
            builder.UseSetting("Database:AllowCreate", "true");
            builder.UseSetting("Database:ApplyMigrations", "true");
            builder.UseSetting("Backup:Automatic", "false");
        }
    }
}
