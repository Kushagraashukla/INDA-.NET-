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
public sealed class VerificationJourneyTests : IDisposable
{
    private const string AdminPassword = "Admin-Pass-2026";
    private const string UserPassword = "Temp-Pass-2026";
    private const string OwnPassword = "Own-Pass-2026!";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "inv-desktop-tests", Guid.NewGuid().ToString("N"));
    private readonly Factory _factory;

    public VerificationJourneyTests()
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

    private static async Task<VerificationViewModel> OpenAsync(ClientWorld person)
    {
        var page = new VerificationViewModel(person.Context);
        await page.OnNavigatedToAsync(null, Ct);
        await page.WhenIdleAsync();
        Assert.Equal(ViewState.Ready, page.State);
        return page;
    }

    private static async Task ShowAsync(VerificationViewModel page, string key)
    {
        var view = page.Views.Single(v => v.Key == key);
        if (page.SelectedView == view)
        {
            await page.SearchCommand.ExecuteAsync(null); // already showing it: read it again, as the Search button does
        }
        else
        {
            page.SelectedView = view;
        }

        await page.WhenIdleAsync();
    }

    private static async Task SelectAsync(VerificationViewModel page, string number)
    {
        page.SelectedOccurrence = page.Occurrences.Single(o => o.Number == number);
        await page.WhenIdleAsync();
        Assert.NotNull(page.Detail);
    }

    [Fact]
    public async Task Each_person_sees_only_the_lists_and_buttons_their_permissions_allow()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinator = await OpenAsync(await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR"));
        var inspector = await OpenAsync(await PersonAsync(admin, unit, "insp", "ARMOURER"));

        Assert.Contains(coordinator.Views, v => v.Key == "queue");
        Assert.Contains(coordinator.Views, v => v.Key == "schedules");
        Assert.DoesNotContain(coordinator.Views, v => v.Key == "mine"); // the coordinator assigns; he does not inspect
        Assert.DoesNotContain(coordinator.Views, v => v.Key == "review");
        Assert.Equal(["mine", "obs-mine"], inspector.Views.Select(v => v.Key));
        Assert.False(inspector.IsCoordinator);
        Assert.False(inspector.IsReviewer);
        Assert.Equal(8, coordinator.Types.Count); // the eight inspection types
    }

    [Fact]
    public async Task The_whole_journey_runs_through_the_screens_to_a_verified_closure()
    {
        var (admin, unit) = await SetUpAsync();
        var coordinatorClient = await PersonAsync(admin, unit, "coord", "INSPECTION_COORDINATOR");
        var inspectorClient = await PersonAsync(admin, unit, "insp", "KOTE_JCO");
        var reviewerClient = await PersonAsync(admin, unit, "rev", "BN_2IC");
        var ownerClient = await PersonAsync(admin, unit, "armr", "ARMOURER");
        var initialAuthorityClient = await InitialAuthorityAsync(admin, unit);
        await RecordAuthorityAsync(admin, "INSPECTOR", "KOTE_JCO");
        await RecordAuthorityAsync(admin, "REVIEWER", "BN_2IC");
        await RecordAuthorityAsync(admin, "VERIFIER", "BN_2IC");
        await RecordAuthorityAsync(admin, "ACTION_OWNER", "ARMOURER");

        // ---- Coordinator: create a monthly schedule and generate what is due
        var coordinator = await OpenAsync(coordinatorClient);
        coordinator.NewType = coordinator.Types.Single(t => t.TypeCode == "VER_ROUTINE_ADMIN");
        coordinator.NewFrequency = coordinator.FrequencyOptions.Single(f => f.Code == "MONTHLY");
        coordinator.NewStart = DateTime.UtcNow.Date;
        coordinator.NewScope = "Battalion HQ registers";
        coordinator.NewPolicy = coordinator.PolicyOptions.Single(p => p.Code == "COORDINATOR");
        coordinator.NewLead = "0";
        await coordinator.CreateScheduleCommand.ExecuteAsync(null);
        Assert.Null(coordinator.ActionMessage);
        Assert.Equal(MessageSeverity.Success, coordinatorClient.Feed.Current?.Severity);
        await coordinator.GenerateCommand.ExecuteAsync(null);
        Assert.Null(coordinator.ActionMessage);

        await ShowAsync(coordinator, "queue");
        var number = Assert.Single(coordinator.Occurrences).Number;
        await SelectAsync(coordinator, number);
        Assert.True(coordinator.CanAssign);
        Assert.False(coordinator.CanStart); // assigning and inspecting are different people
        coordinator.SelectedInitialAuthority = coordinator.InitialAuthorities.Single(c => c.Username == "ia");
        coordinator.SelectedCandidate = coordinator.Candidates.Single(c => c.Username == "insp");
        coordinator.SelectedReviewer = coordinator.Reviewers.Single(c => c.Username == "rev");
        await coordinator.AssignCommand.ExecuteAsync(null);
        Assert.Null(coordinator.ActionMessage);

        // ---- Initial Authority: checks the documents first; only then does the inspector get it
        await CheckDocumentsAsync(initialAuthorityClient, coordinatorClient, (await coordinatorClient.Api.VerOccurrencesAsync(unit.Id, "all", null, Ct)).Single().Id);

        // ---- Inspector: starts, answers the checklist, records an observation, submits
        var inspector = await OpenAsync(inspectorClient);
        await ShowAsync(inspector, "mine");
        await SelectAsync(inspector, number);
        Assert.True(inspector.CanStart);
        await inspector.StartCommand.ExecuteAsync(null);
        Assert.Null(inspector.ActionMessage);
        Assert.True(inspector.CanEdit);
        Assert.NotEmpty(inspector.Checklist);
        foreach (var row in inspector.Checklist.Where(r => !r.IsDocuments)) // the documents items were checked by the Initial Authority
        {
            row.ResponseCode = "COMPLIANT";
        }

        var failed = inspector.Checklist.First(r => !r.IsDocuments);
        failed.ResponseCode = "NON_COMPLIANT";
        failed.Remarks = "Register not authenticated";
        inspector.SelectedChecklist = failed;
        Assert.True(inspector.CanObserve);
        await inspector.ToggleContextCommand.ExecuteAsync(null);
        Assert.True(inspector.ContextVisible);
        Assert.NotEmpty(inspector.ContextSections); // the View Records panel reads live records, with notes where a record does not exist
        inspector.ObservationText = "Register pages not authenticated by the officer";
        inspector.ObservationSeverity = inspector.SeverityOptions.Single(s => s.Code == "HIGH");
        inspector.ObservationOwner = inspector.People.Single(p => p.Username == "armr");
        inspector.ObservationTarget = DateTime.UtcNow.Date.AddDays(14);
        await inspector.RecordObservationCommand.ExecuteAsync(null);
        Assert.Null(inspector.ActionMessage);
        Assert.Single(inspector.DetailObservations);
        await inspector.SubmitCommand.ExecuteAsync(null);
        Assert.Null(inspector.ActionMessage);
        Assert.Equal("SUBMITTED", inspector.Detail!.Occurrence.StatusCode);
        Assert.False(inspector.CanEdit); // submitted: the answers are locked

        // ---- Reviewing authority: the inspector cannot review his own report; the reviewer returns it, then accepts
        var inspectorSelf = await OpenAsync(inspectorClient);
        await ShowAsync(inspectorSelf, "mine");
        Assert.Empty(inspectorSelf.Occurrences); // no longer his to work on
        var reviewer = await OpenAsync(reviewerClient);
        await ShowAsync(reviewer, "review");
        await SelectAsync(reviewer, number);
        Assert.True(reviewer.CanStartReview);
        await reviewer.StartReviewCommand.ExecuteAsync(null);
        Assert.Null(reviewer.ActionMessage);
        Assert.True(reviewer.CanDecide);
        await reviewer.ReturnReportCommand.ExecuteAsync(null); // no reason given: refused on the screen, nothing sent
        Assert.Equal("UNDER_REVIEW", reviewer.Detail!.Occurrence.StatusCode);
        reviewer.Reason = "Item 1 needs the register page number";
        await reviewer.ReturnReportCommand.ExecuteAsync(null);
        Assert.Null(reviewer.ActionMessage);
        Assert.Equal("RETURNED", reviewer.Detail!.Occurrence.StatusCode);

        var corrected = await OpenAsync(inspectorClient);
        await ShowAsync(corrected, "mine");
        await SelectAsync(corrected, number);
        Assert.True(corrected.CanStart); // returned for correction: resumed by the same inspector
        await corrected.StartCommand.ExecuteAsync(null);
        await corrected.SubmitCommand.ExecuteAsync(null);
        Assert.Null(corrected.ActionMessage);

        await ShowAsync(reviewer, "review");
        await SelectAsync(reviewer, number);
        await reviewer.StartReviewCommand.ExecuteAsync(null);
        await reviewer.AcceptReportCommand.ExecuteAsync(null);
        Assert.Null(reviewer.ActionMessage);
        Assert.Equal("ACCEPTED", reviewer.Detail!.Occurrence.StatusCode);
        await reviewer.CloseInspectionCommand.ExecuteAsync(null); // an open corrective action blocks closing
        Assert.NotNull(reviewer.ActionMessage);
        Assert.Equal("ACCEPTED", reviewer.Detail!.Occurrence.StatusCode);

        // ---- Action owner: works the action and submits evidence
        var owner = await OpenAsync(ownerClient);
        await ShowAsync(owner, "obs-mine");
        var action = Assert.Single(owner.ObservationList);
        owner.SelectedObservation = action;
        Assert.True(owner.CanStartAction);
        await owner.StartActionCommand.ExecuteAsync(null);
        Assert.Null(owner.ActionMessage);
        owner.SelectedObservation = owner.ObservationList.Single();
        await owner.SubmitClosureCommand.ExecuteAsync(null); // no evidence: refused on the screen
        Assert.NotNull(owner.Problem);
        owner.Evidence = "Register page 14 authenticated";
        owner.Remarks = "Register authenticated by the officer";
        await owner.SubmitClosureCommand.ExecuteAsync(null);
        Assert.Null(owner.ActionMessage);
        Assert.Equal("SUBMITTED_FOR_CLOSURE", owner.ObservationList.Single().Item.StatusCode);
        Assert.False(owner.CanVerify); // the owner can never verify his own work

        // ---- Reviewing authority verifies the closure independently and closes the inspection
        await ShowAsync(reviewer, "obs-open");
        reviewer.SelectedObservation = reviewer.ObservationList.Single();
        Assert.True(reviewer.CanVerify);
        await reviewer.VerifyClosureCommand.ExecuteAsync(null);
        Assert.Null(reviewer.ActionMessage);
        await ShowAsync(reviewer, "review");
        Assert.Empty(reviewer.Occurrences);
        await ShowAsync(inspector, "all");
        await SelectAsync(inspector, number);
        Assert.True(inspector.CanClose); // the assigned inspector closes it, not the reviewing authority
        await inspector.CloseInspectionCommand.ExecuteAsync(null);
        Assert.Null(inspector.ActionMessage);
        Assert.Equal("CLOSED", inspector.Detail!.Occurrence.StatusCode);
        Assert.Contains(inspector.History, h => h.Item.ActionCode == "CLOSED");

        // ---- The register and report show it from the stored records
        await ShowAsync(reviewer, "report");
        var line = Assert.Single(reviewer.ReportLines);
        Assert.Equal("CLOSED", line.Row.StatusCode);
        Assert.Equal(1, line.Row.NonCompliant);
        Assert.Equal(0, line.Row.OpenObservations);
    }

    [Fact]
    public async Task A_person_without_the_permission_gets_a_plain_refusal_from_the_server()
    {
        var (admin, unit) = await SetUpAsync();
        var inspectorClient = await PersonAsync(admin, unit, "insp", "ARMOURER");

        // the screen would not offer this, so call the API as a client that ignores the screen would
        var refused = await Assert.ThrowsAsync<ApiException>(() => inspectorClient.Api.VerGenerateAsync(unit.Id, Ct));

        Assert.Equal(ApiErrorKind.Forbidden, refused.Kind);
        var viewOnly = await OpenAsync(inspectorClient);
        Assert.False(viewOnly.CanAssign);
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
