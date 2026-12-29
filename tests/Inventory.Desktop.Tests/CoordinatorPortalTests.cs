using System.IO;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;
using Inventory.Desktop.ViewModels.Pages;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Inventory.Desktop.Tests;

/// <summary>
/// The Inspection &amp; Verification page driven through its view model against the real API, hosted in-process over a disposable SQLite
/// file: the coordinator creates a schedule and assigns, the inspector answers the checklist and records an observation, the reviewing
/// authority returns and then accepts the report, the action owner closes the action, the reviewing authority verifies it and closes the
/// inspection. Each person sees only what their permissions allow. These drive the screens' view models, not pixels.
/// </summary>
[Collection(SharedUiState.Name)]
public sealed class CoordinatorPortalTests : IDisposable
{
    private const string AdminPassword = "Admin-Pass-2026";
    private const string UserPassword = "Temp-Pass-2026";
    private const string OwnPassword = "Own-Pass-2026!";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "inv-desktop-tests", Guid.NewGuid().ToString("N"));
    private readonly Factory _factory;

    public CoordinatorPortalTests()
    {
        Directory.CreateDirectory(_folder);
        _factory = new Factory(Path.Combine(_folder, "inventory.db"));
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

    private async Task<(ClientWorld Admin, UnitListItem Unit)> SetUpAsync()
    {
        var admin = new ClientWorld(_factory.CreateClient());
        var token = (await File.ReadAllTextAsync(Path.Combine(_folder, "setup-token.txt"), Ct)).Trim();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await admin.Api.SetUpAsync(new InitialSetup(token, "HQ", "Headquarters", "DEMO", "Demonstration Unit", "admin", "Demo Administrator",
            AdminPassword, today.AddDays(-30), today.AddDays(60)), Ct);
        var login = await admin.Api.SignInAsync("admin", AdminPassword, Ct);
        admin.ApiSession.Start(login.Token!);
        var unit = Assert.Single(await admin.Api.UnitsAsync(Ct));
        return (admin, unit);
    }

    /// <summary>Test setup only: the appointment orders an administrator would record. The product seeds none.</summary>
    private async Task RecordAuthorityAsync(ClientWorld admin, string responsibility, string roleCode)
    {
        var role = (await admin.Api.RolesAsync(new ListQuery(Take: 200), Ct)).Items.Single(r => r.RoleCode == roleCode);
        await admin.Api.RecordVerAuthorityAsync(
            new RecordVerAuthority(responsibility, null, null, null, role.Id, null, "DESKTOP-TEST-ORDER/2026", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30), null), Ct);
    }

    /// <summary>Test setup only: no seeded role holds the documents-check permission, so the fixture creates one and records the appointment order for it.</summary>
    private async Task<ClientWorld> InitialAuthorityAsync(ClientWorld admin, UnitListItem unit)
    {
        var role = await admin.Api.CreateRoleAsync(new CreateRole("INITIAL_AUTH", "Initial Authority", null), Ct);
        await admin.Api.GrantPermissionAsync(role.Id, "ver.precheck", Ct);
        await admin.Api.GrantPermissionAsync(role.Id, "inv.stock.view", Ct);
        await RecordAuthorityAsync(admin, "INITIAL_AUTHORITY", "INITIAL_AUTH");
        return await PersonAsync(admin, unit, "ia", "INITIAL_AUTH");
    }

    /// <summary>The Initial Authority answers every documents item as compliant and hands the inspection to the inspector.</summary>
    private static async Task CheckDocumentsAsync(ClientWorld initialAuthority, ClientWorld coordinator, Guid occurrence)
    {
        var detail = await coordinator.Api.VerOccurrenceAsync(occurrence, Ct);
        var documents = detail.Responses.Where(r => r.CategoryCode == "DOCUMENTATION").Select(r => new VerResponseInput(r.Id, "COMPLIANT", null)).ToList();
        await initialAuthority.Api.VerSavePreliminaryAsync(occurrence, documents, null, Ct);
        await initialAuthority.Api.VerSubmitPreliminaryAsync(occurrence, Ct);
    }

    private async Task<ClientWorld> PersonAsync(ClientWorld admin, UnitListItem unit, string username, string roleCode)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var role = (await admin.Api.RolesAsync(new ListQuery(Take: 200), Ct)).Items.Single(r => r.RoleCode == roleCode);
        var user = await admin.Api.CreateUserAsync(new CreateUser(username, username, UserPassword, null), Ct);
        await admin.Api.GrantRoleAsync(new GrantRole(user.Id, role.Id, unit.Id, true, today.AddDays(-30), null), Ct);

        var client = new ClientWorld(_factory.CreateClient());
        var login = await client.Api.SignInAsync(username, UserPassword, Ct);
        client.ApiSession.Start(login.Token!);
        await client.Api.ChangePasswordAsync(UserPassword, OwnPassword, Ct);
        var capabilities = CapabilityProbe.Resolve(await client.Api.MeAsync(Ct), unit, [unit]);
        client.Session.Start(login.UserId, username, DateTime.UtcNow);
        client.Session.Units.Add(unit);
        client.Session.SetContext(unit, capabilities);
        return client;
    }

    private static async Task<CoordinatorViewModel> OpenAsync(ClientWorld person, PageKey key, object? parameter = null)
    {
        var page = new CoordinatorViewModel(person.Context) { Key = key };
        await page.OnNavigatedToAsync(parameter, Ct);
        await page.WhenIdleAsync();
        Assert.Equal(ViewState.Ready, page.State);
        return page;
    }

    private async Task RecordAuthorityEndingAsync(ClientWorld admin, string responsibility, string roleCode, DateOnly from, DateOnly to)
    {
        var role = (await admin.Api.RolesAsync(new ListQuery(Take: 200), Ct)).Items.Single(r => r.RoleCode == roleCode);
        await admin.Api.RecordVerAuthorityAsync(new RecordVerAuthority(responsibility, null, null, null, role.Id, null, "DESKTOP-TEST-ORDER/2026", from, to), Ct);
    }

    private static async Task ChooseTypeAsync(CoordinatorViewModel page, string typeCode)
    {
        page.NewType = page.Types.Single(t => t.TypeCode == typeCode);
        await page.WhenIdleAsync(); // the eligible inspectors for the type are asked of the server
    }

    private static void FillRoutine(CoordinatorViewModel page, string scope)
    {
        page.NewFrequency = page.FrequencyOptions.Single(f => f.Code == "MONTHLY");
        page.NewStart = DateTime.UtcNow.Date;
        page.NewScope = scope;
        page.NewLead = "0";
    }

    private static IReadOnlyList<PageKey> NavFor(ClientWorld person) =>
        [.. NavigationCatalog.Groups.SelectMany(g => g.Items).Where(i => i.IsAvailable(person.Session)).Select(i => i.Key)];

    private static readonly PageKey[] CoordinatorKeys =
        [PageKey.CoordOverview, PageKey.CoordGenerate, PageKey.CoordHistory, PageKey.CoordAwaiting, PageKey.CoordInProgress, PageKey.CoordReview, PageKey.CoordReturned, PageKey.CoordExceptions];

    private static async Task GenerateRoutineAsync(CoordinatorViewModel page, string scope)
    {
        page.NewType = page.Types.Single(t => t.TypeCode == "VER_ROUTINE_ADMIN");
        page.NewFrequency = page.FrequencyOptions.Single(f => f.Code == "MONTHLY");
        page.NewStart = DateTime.UtcNow.Date;
        page.NewScope = scope;
        page.NewLead = "0";
        await page.GenerateInspectionCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task My_tasks_and_inspection_requests_show_each_person_only_their_own_work_and_open_the_record()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinator = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var inspector = await PersonAsync(admin, unit, "insp", "KOTE_JCO");
        var reviewer = await PersonAsync(admin, unit, "twoic", "BN_2IC");
        var initialAuthority = await InitialAuthorityAsync(admin, unit);
        await RecordAuthorityAsync(admin, "INSPECTOR", "KOTE_JCO");
        await RecordAuthorityAsync(admin, "REVIEWER", "BN_2IC");

        // generated without choosing an inspector: the coordinator has the task, nobody else has anything
        var generate = await OpenAsync(coordinator, PageKey.CoordGenerate);
        await ChooseTypeAsync(generate, "VER_ROUTINE_ADMIN");
        FillRoutine(generate, "Battalion HQ registers");
        await generate.GenerateInspectionCommand.ExecuteAsync(null);
        var overview = await OpenAsync(coordinator, PageKey.CoordOverview);
        var assign = Assert.Single(overview.MyTasks.Rows);
        Assert.Equal("Assign an inspector", assign.Next);
        Assert.Equal("You can act now", assign.Status);
        Assert.Equal(generate.Generated.Single().Number, assign.Number);
        Assert.Equal(("Routine administrative review"), assign.TypeName);
        Assert.Equal(("Awaiting assignment"), assign.Stage);
        Assert.Equal((PageKey.CoordAwaiting, (object?)assign.Task.SubjectId), InspectionTaskRoute.For(assign.Task, true));

        var inspectorRequests = new InspectionRequestsViewModel(inspector.Context) { Key = PageKey.InspectionRequests };
        await inspectorRequests.OnNavigatedToAsync(null, Ct);
        Assert.Empty(inspectorRequests.Tasks.Rows);
        Assert.True(inspectorRequests.Tasks.IsEmpty);

        // assigned: the chosen inspector gets it, the coordinator's task is gone, the reviewing authority still has nothing
        var queue = await coordinator.Api.VerOccurrencesAsync(unit.Id, "queue", null, Ct);
        var inspectorUser = (await coordinator.Api.VerCandidatesAsync(queue.Single().Id, Ct)).Single();
        await coordinator.Api.VerAssignTeamAsync(queue.Single().Id, initialAuthority.Session.UserId!.Value, inspectorUser.UserId, reviewer.Session.UserId!.Value, Ct);
        await CheckDocumentsAsync(initialAuthority, coordinator, queue.Single().Id); // the inspector gets it once the documents are checked
        await overview.OnNavigatedToAsync(null, Ct);
        Assert.Empty(overview.MyTasks.Rows);
        await inspectorRequests.OnNavigatedToAsync(null, Ct);
        var start = Assert.Single(inspectorRequests.Tasks.Rows);
        Assert.Equal(("Start the inspection", "You can act now", "Assigned"), (start.Next, start.Status, start.Stage));
        Assert.Equal(assign.Number, start.Number);
        var reviewerRequests = new InspectionRequestsViewModel(reviewer.Context) { Key = PageKey.InspectionRequests };
        await reviewerRequests.OnNavigatedToAsync(null, Ct);
        Assert.Empty(reviewerRequests.Tasks.Rows);

        // the task opens the workbench on that very inspection, with its details
        var (key, parameter) = InspectionTaskRoute.For(start.Task, false);
        Assert.Equal(PageKey.Verification, key);
        var workbench = new VerificationViewModel(inspector.Context) { Key = PageKey.Verification };
        await workbench.OnNavigatedToAsync(parameter, Ct);
        await workbench.WhenIdleAsync();
        Assert.Equal(start.Task.SubjectId, workbench.Detail?.Occurrence.Id);
        Assert.Equal("mine", workbench.SelectedView?.Key);

        // the inspector's sidebar carries the shared requests page; the coordinator portal does not need it
        Assert.Contains(PageKey.InspectionRequests, NavFor(inspector));
        Assert.DoesNotContain(PageKey.InspectionRequests, NavFor(coordinator));
        Assert.Contains(PageKey.InspectionRequests, NavFor(reviewer));

        // it is also in the ordinary pending-work list (Home), for the inspector only
        Assert.Contains(await inspector.Api.TasksAsync(Ct), t => t.Kind == "INSPECTION" && t.ActionCode == "START");
        Assert.DoesNotContain(await reviewer.Api.TasksAsync(Ct), t => t.Kind.StartsWith("INSPECTION", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_coordinator_portal_has_its_own_sidebar_and_other_roles_keep_theirs()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinator = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var inspector = await PersonAsync(admin, unit, "insp", "KOTE_JCO");
        var owner = await PersonAsync(admin, unit, "armr", "ARMOURER");

        var coordinatorNav = NavFor(coordinator);
        foreach (var key in CoordinatorKeys.Where(k => k != PageKey.CoordOverview))
        {
            Assert.Contains(key, coordinatorNav);
        }

        Assert.Contains(PageKey.CoordOverview, coordinatorNav);
        Assert.DoesNotContain(PageKey.Verification, coordinatorNav); // the generic page is replaced, not shown twice
        Assert.DoesNotContain(PageKey.Workspace, coordinatorNav);

        foreach (var person in new[] { inspector, owner })
        {
            var nav = NavFor(person);
            Assert.Empty(nav.Intersect(CoordinatorKeys));
        }

        Assert.Contains(PageKey.Verification, NavFor(inspector));
    }

    [Fact]
    public async Task Generate_inspection_validates_then_saves_the_schedule_and_never_duplicates_it()
    {
        var (admin, unit) = await SetUpAsync();
        var client = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var page = await OpenAsync(client, PageKey.CoordGenerate);

        await page.GenerateInspectionCommand.ExecuteAsync(null); // nothing filled in
        Assert.NotNull(page.Problem);
        Assert.Empty(await client.Api.VerSchedulesAsync(unit.Id, Ct));

        page.NewType = page.Types.Single(t => t.TypeCode == "VER_ROUTINE_ADMIN");
        page.NewFrequency = page.FrequencyOptions.Single(f => f.Code == "MONTHLY");
        page.NewStart = DateTime.UtcNow.Date;
        page.NewScope = "Battalion HQ registers";
        page.UseStandingAppointment = true; // an appointment is then required
        await page.GenerateInspectionCommand.ExecuteAsync(null);
        Assert.NotNull(page.Problem);
        Assert.Empty(await client.Api.VerSchedulesAsync(unit.Id, Ct));
        page.UseStandingAppointment = false;

        await GenerateRoutineAsync(page, "Battalion HQ registers");
        Assert.Null(page.Problem);
        Assert.Null(page.ActionMessage);
        Assert.True(page.HasResult);
        Assert.Single(await client.Api.VerSchedulesAsync(unit.Id, Ct));
        var first = Assert.Single(page.Generated);
        Assert.Equal("AWAITING_ASSIGNMENT", first.Item.StatusCode);
        Assert.Contains(first.Number, page.ResultText); // the persisted number, not a guess
        Assert.Contains("Inspector assignment is pending", page.ResultText);
        Assert.Equal("Inspection Coordinator", Assert.Single(page.NextSteps).Who);

        // the very same schedule again: reused, and no second inspection is created
        await GenerateRoutineAsync(page, "  battalion hq registers ");
        Assert.Null(page.ActionMessage);
        Assert.Single(await client.Api.VerSchedulesAsync(unit.Id, Ct));
        var occurrences = await client.Api.VerOccurrenceHistoryAsync(unit.Id, null, null, null, null, null, null, Ct);
        Assert.Single(occurrences);
        Assert.Contains("no duplicate", page.ResultText);

        // a different scope is a different schedule
        await GenerateRoutineAsync(page, "Alpha Company accounts");
        Assert.Equal(2, (await client.Api.VerSchedulesAsync(unit.Id, Ct)).Count);
    }

    [Fact]
    public async Task Awaiting_assignment_lists_the_new_inspection_and_assigning_moves_it_to_in_progress()
    {
        var (admin, unit) = await SetUpAsync();
        var client = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        await PersonAsync(admin, unit, "insp", "KOTE_JCO");
        await PersonAsync(admin, unit, "twoic", "BN_2IC");
        var documentsChecker = await InitialAuthorityAsync(admin, unit);
        var generate = await OpenAsync(client, PageKey.CoordGenerate);
        await GenerateRoutineAsync(generate, "Battalion HQ registers");

        // nobody is authorised yet: the server offers no inspector and refuses to assign
        var awaiting = await OpenAsync(client, PageKey.CoordAwaiting, generate.Generated.Single().Item.Id);
        await awaiting.WhenIdleAsync();
        var row = Assert.Single(awaiting.Rows);
        Assert.Equal(row.Item.Id, awaiting.SelectedRow?.Item.Id); // opened straight from the generate result
        Assert.True(awaiting.CanAssign);
        Assert.Empty(awaiting.Candidates);
        Assert.True(awaiting.NoCandidates);

        await RecordAuthorityAsync(admin, "INSPECTOR", "KOTE_JCO");
        await RecordAuthorityAsync(admin, "REVIEWER", "BN_2IC");
        awaiting = await OpenAsync(client, PageKey.CoordAwaiting, row.Item.Id);
        await awaiting.WhenIdleAsync();
        awaiting.DetailInitialAuthority = awaiting.DetailInitialAuthorities.Single(c => c.Username == "ia");
        awaiting.SelectedCandidate = awaiting.Candidates.Single(c => c.Username == "insp");
        awaiting.DetailReviewer = awaiting.DetailReviewers.Single(c => c.Username == "twoic");
        await awaiting.AssignCommand.ExecuteAsync(null);
        Assert.Null(awaiting.ActionMessage);
        Assert.Empty(awaiting.Rows);
        await CheckDocumentsAsync(documentsChecker, client, row.Item.Id);

        var progress = await OpenAsync(client, PageKey.CoordInProgress);
        var assigned = Assert.Single(progress.Rows);
        Assert.Equal("ASSIGNED", assigned.Item.StatusCode);
        Assert.Equal("insp", (await client.Api.VerCandidatesAsync(assigned.Item.Id, Ct)).Single().Username);

        // changing a held assignment needs a reason
        progress.SelectedRow = assigned;
        await progress.WhenIdleAsync();
        progress.SelectedCandidate = progress.Candidates.Single();
        await progress.AssignCommand.ExecuteAsync(null);
        Assert.NotNull(progress.Problem);
    }

    [Fact]
    public async Task History_filters_narrow_the_list_and_the_overview_counts_stages()
    {
        var (admin, unit) = await SetUpAsync();
        var client = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var generate = await OpenAsync(client, PageKey.CoordGenerate);
        await GenerateRoutineAsync(generate, "Battalion HQ registers");

        var overview = await OpenAsync(client, PageKey.CoordOverview);
        Assert.Equal(1, overview.CountAwaiting);
        Assert.Single(overview.Recent);

        var history = await OpenAsync(client, PageKey.CoordHistory);
        Assert.Single(history.Rows);
        history.FilterStatus = history.StatusOptions.Single(s => s.Code == "CLOSED");
        await history.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Empty(history.Rows);
        await history.ClearFiltersCommand.ExecuteAsync(null);
        Assert.Single(history.Rows);
        history.Search = "no-such-inspection";
        await history.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Empty(history.Rows);
        history.Search = null;
        history.FilterFrom = DateTime.UtcNow.Date.AddDays(5);
        history.FilterTo = DateTime.UtcNow.Date;
        await history.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.NotNull(history.Problem); // end before start is refused on screen
    }

    [Fact]
    public async Task The_coordinator_cannot_record_authority_so_exceptions_are_only_resolved_here()
    {
        var (admin, unit) = await SetUpAsync();
        var client = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var role = (await admin.Api.RolesAsync(new ListQuery(Take: 200), Ct)).Items.Single(r => r.RoleCode == "KOTE_JCO");

        var refused = await Assert.ThrowsAsync<ApiException>(() => client.Api.RecordVerAuthorityAsync(
            new RecordVerAuthority("INSPECTOR", null, null, null, role.Id, null, "SELF-GRANTED/2026", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1), null), Ct));
        Assert.Equal(ApiErrorKind.Forbidden, refused.Kind);
        Assert.Empty(await admin.Api.VerAuthoritiesAsync(Ct));

        var exceptions = await OpenAsync(client, PageKey.CoordExceptions);
        Assert.Empty(exceptions.ExceptionRows);
        Assert.True(exceptions.ExceptionsIsEmpty);
    }

    [Fact]
    public async Task An_authorised_inspector_is_chosen_in_the_form_and_assigned_with_the_generation_then_the_form_is_fresh()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinator = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var inspectorClient = await PersonAsync(admin, unit, "insp", "KOTE_JCO");
        await PersonAsync(admin, unit, "twoic", "BN_2IC");
        var documentsChecker = await InitialAuthorityAsync(admin, unit);
        await RecordAuthorityAsync(admin, "INSPECTOR", "KOTE_JCO");
        await RecordAuthorityAsync(admin, "REVIEWER", "BN_2IC");
        var page = await OpenAsync(coordinator, PageKey.CoordGenerate);

        await ChooseTypeAsync(page, "VER_ROUTINE_ADMIN");
        Assert.Equal(["insp"], page.InspectorChoices.Select(c => c.Username)); // only the authorised inspector is offered
        Assert.False(page.NoInspectorAvailable);
        FillRoutine(page, "Battalion HQ registers");
        page.SelectedInitialAuthority = page.InitialAuthorityChoices.Single();
        page.SelectedReviewer = page.ReviewerChoices.Single();
        page.SelectedInspector = page.InspectorChoices.Single();
        page.MoreOptionsOpen = true;
        await page.GenerateInspectionCommand.ExecuteAsync(null);

        Assert.Null(page.ActionMessage);
        Assert.Null(page.ResultProblem);
        var row = Assert.Single(page.Generated);
        var persisted = Assert.Single(await coordinator.Api.VerOccurrencesAsync(unit.Id, "all", null, Ct));
        Assert.Equal(persisted.OccurrenceNumber, row.Number); // the number shown is the stored one
        Assert.Equal("DOCUMENTATION_CHECK", persisted.StatusCode); // the whole team is named; the documents are checked before the inspector starts
        await CheckDocumentsAsync(documentsChecker, coordinator, persisted.Id);
        Assert.Contains(persisted.OccurrenceNumber, page.ResultText);
        Assert.Contains("assigned to", page.ResultText);
        Assert.Contains("Assigned by you", row.Assignment);
        var step = Assert.Single(page.NextSteps);
        Assert.Contains("(Inspector)", step.Who);
        Assert.Contains("My inspections", step.Portal);
        Assert.Contains("Start inspection", step.Action);
        Assert.Contains(persisted.OccurrenceNumber, step.Action);
        Assert.Contains("Next:", coordinator.Feed.Current?.Next);

        // the form is fresh for the next inspection
        Assert.Null(page.NewType);
        Assert.Null(page.NewFrequency);
        Assert.Null(page.NewStart);
        Assert.Null(page.NewScope);
        Assert.Null(page.SelectedInspector);
        Assert.False(page.UseStandingAppointment);
        Assert.False(page.MoreOptionsOpen);
        Assert.Empty(page.InspectorChoices);

        // the assigned inspector sees it under My inspections
        var mine = await inspectorClient.Api.VerOccurrencesAsync(unit.Id, "mine", null, Ct);
        Assert.Equal(persisted.OccurrenceNumber, Assert.Single(mine).OccurrenceNumber);

        // the same submission again creates neither a second inspection nor a second assignment
        await ChooseTypeAsync(page, "VER_ROUTINE_ADMIN");
        FillRoutine(page, "Battalion HQ registers");
        page.SelectedInspector = page.InspectorChoices.Single();
        await page.GenerateInspectionCommand.ExecuteAsync(null);
        Assert.Single(await coordinator.Api.VerOccurrencesAsync(unit.Id, "all", null, Ct));
        Assert.Single(await coordinator.Api.VerSchedulesAsync(unit.Id, Ct));
        Assert.Contains("no duplicate", page.ResultText);
    }

    [Fact]
    public async Task Without_an_eligible_inspector_the_inspection_is_generated_and_waits_for_assignment()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinator = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        await PersonAsync(admin, unit, "insp", "KOTE_JCO");
        // authority that has already ended is not authority today
        await RecordAuthorityEndingAsync(admin, "INSPECTOR", "KOTE_JCO", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30), DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1));
        var page = await OpenAsync(coordinator, PageKey.CoordGenerate);

        await ChooseTypeAsync(page, "VER_ROUTINE_ADMIN");
        Assert.Empty(page.InspectorChoices);
        Assert.True(page.NoInspectorAvailable);
        FillRoutine(page, "Battalion HQ registers");
        await page.GenerateInspectionCommand.ExecuteAsync(null);

        var row = Assert.Single(page.Generated);
        Assert.Equal("AWAITING_ASSIGNMENT", row.Item.StatusCode);
        Assert.Equal("Awaiting assignment", row.Assignment);
        Assert.Contains("assignment is pending", page.ResultText);
        var step = Assert.Single(page.NextSteps);
        Assert.Equal("Inspection Coordinator", step.Who);
        Assert.Contains("Awaiting Assignment", step.Portal);
        Assert.Contains(row.Number, step.Action);
        Assert.True(page.ResultHasAwaiting);
    }

    [Fact]
    public async Task An_inspector_who_is_not_authorised_is_refused_by_the_server_and_the_inspection_still_waits()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinator = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var outsider = await PersonAsync(admin, unit, "armr", "ARMOURER"); // holds no inspector authority
        var page = await OpenAsync(coordinator, PageKey.CoordGenerate);
        await ChooseTypeAsync(page, "VER_ROUTINE_ADMIN");
        FillRoutine(page, "Battalion HQ registers");
        page.SelectedInspector = new VerCandidate(outsider.Session.UserId!.Value, "armr", "armr"); // forced past the list

        await page.GenerateInspectionCommand.ExecuteAsync(null);

        var persisted = Assert.Single(await coordinator.Api.VerOccurrencesAsync(unit.Id, "all", null, Ct));
        Assert.Equal("AWAITING_ASSIGNMENT", persisted.StatusCode);
        Assert.Null(persisted.AssignedInspectorUserId);
        Assert.False(string.IsNullOrWhiteSpace(page.ResultProblem));
        Assert.Contains(persisted.OccurrenceNumber, page.ResultProblem);
        Assert.Contains("Awaiting Assignment", Assert.Single(page.NextSteps).Portal);
    }

    [Fact]
    public async Task A_refused_submission_keeps_what_was_typed_and_shows_the_reason()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinator = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        await PersonAsync(admin, unit, "insp", "KOTE_JCO");
        await RecordAuthorityAsync(admin, "INSPECTOR", "KOTE_JCO");
        var page = await OpenAsync(coordinator, PageKey.CoordGenerate);
        await ChooseTypeAsync(page, "VER_ROUTINE_ADMIN");
        FillRoutine(page, "Battalion HQ registers");
        page.UseStandingAppointment = true;
        page.NewAppointment = new AppointmentListItem(Guid.NewGuid(), unit.Id, "NO-SUCH", "No such appointment", true); // the server does not know it

        await page.GenerateInspectionCommand.ExecuteAsync(null);

        Assert.NotNull(page.ActionMessage); // the server's own reason is shown
        Assert.False(page.HasResult);
        Assert.Equal("VER_ROUTINE_ADMIN", page.NewType?.TypeCode);
        Assert.Equal("MONTHLY", page.NewFrequency?.Code);
        Assert.Equal("Battalion HQ registers", page.NewScope);
        Assert.True(page.UseStandingAppointment);
        Assert.Equal("NO-SUCH", page.NewAppointment?.AppointmentCode);
        Assert.Empty(await coordinator.Api.VerSchedulesAsync(unit.Id, Ct));
        Assert.Empty(await coordinator.Api.VerOccurrencesAsync(unit.Id, "all", null, Ct));

        // a form the client itself refuses keeps its values too, including the chosen inspector
        page.UseStandingAppointment = false;
        page.SelectedInspector = page.InspectorChoices.Single();
        page.NewScope = "  ";
        await page.GenerateInspectionCommand.ExecuteAsync(null);
        Assert.NotNull(page.Problem);
        Assert.Equal("insp", page.SelectedInspector?.Username);
        Assert.Equal("MONTHLY", page.NewFrequency?.Code);
    }

    private sealed class Factory(string databaseFile) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Database:Path", databaseFile);
            builder.UseSetting("Database:AllowCreate", "true");
            builder.UseSetting("Database:ApplyMigrations", "true");
            builder.UseSetting("Backup:Automatic", "false");
            builder.UseSetting("Verification:AutomaticGeneration", "false");
        }
    }
}
