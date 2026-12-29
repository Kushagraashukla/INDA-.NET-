using Inventory.Application.Common.Errors;
using Inventory.Application.Installation;
using Inventory.Application.Modules.Inspections;
using Inventory.Domain.Modules.Identity;
using Inventory.Domain.Modules.Inspections;
using Inventory.Domain.Modules.Maintenance;
using Inventory.Domain.Modules.Organization;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application.Workflows;

/// <summary>
/// Inspection &amp; Verification against the real migrated schema (triggers, constraints) with the seeded roles: the coordinator assigns,
/// the inspector inspects, a different reviewing authority decides, and every observation is carried to an independently verified closure.
/// </summary>
public sealed class VerificationWorkflowTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class World : IDisposable
    {
        public ServiceTestHost Host { get; private set; } = null!;

        public Guid Unit => Host.World.Battalion.Id;

        public Guid Coordinator { get; private set; }

        public Guid Inspector { get; private set; }

        public Guid Inspector2 { get; private set; }

        public Guid Reviewer { get; private set; }

        public Guid InitialAuth { get; private set; }

        public Guid Owner { get; private set; }

        public Guid Outsider { get; private set; }

        public DateOnly Today => DateOnly.FromDateTime(Host.Clock.UtcNow);

        public Dictionary<string, Guid> Types { get; } = [];

        public static async Task<World> CreateAsync()
        {
            var host = await ServiceTestHost.CreateAsync();
            await host.RunAsync<SystemSeeder>(s => s.SeedAsync(Ct));
            var w = new World { Host = host };
            w.Coordinator = await w.UserAsync("coord", "INSPECTION_COORDINATOR");
            w.Inspector = await w.UserAsync("kotejco", "KOTE_JCO");
            w.Inspector2 = await w.UserAsync("kotejco2", "KOTE_JCO");
            w.Reviewer = await w.UserAsync("twoic", "BN_2IC");
            w.Owner = await w.UserAsync("storeman", "STOREMAN");
            w.Outsider = await w.UserAsync("outsider", "SOLDIER");
            await using var context = host.NewContext();
            foreach (var type in await context.InspectionTypes.Where(t => t.TypeCode.StartsWith("VER_")).ToListAsync(Ct))
            {
                w.Types[type.TypeCode] = type.Id;
            }

            // Test fixture only: the authority configuration an administrator would record from approved orders. The software seeds none.
            w.InspectorAuthority = await w.RecordAsync(VerificationResponsibilities.Inspector, "KOTE_JCO");
            w.InitialAuth = await host.CreateUserWithGrantAsync("initial", host.World.Battalion.Id, true, [Inventory.Application.Common.Security.PermissionCatalog.VerificationPrecheck, Inventory.Application.Common.Security.PermissionCatalog.StockView]);
            await w.RecordAsync(VerificationResponsibilities.InitialAuthority, "ROLE_INITIAL");
            await w.RecordAsync(VerificationResponsibilities.Inspector, "BN_CO");
            await w.RecordAsync(VerificationResponsibilities.Reviewer, "BN_2IC");
            await w.RecordAsync(VerificationResponsibilities.ActionOwner, "STOREMAN");
            await w.RecordAsync(VerificationResponsibilities.Verifier, "BN_2IC");
            return w;
        }

        public Guid InspectorAuthority { get; private set; }

        public async Task<Guid> RecordAsync(string responsibility, string roleCode, Guid? typeId = null, Guid? unitId = null, string? category = null, DateOnly? from = null, DateOnly? to = null)
        {
            Guid roleId;
            await using (var context = Host.NewContext())
            {
                roleId = (await context.Roles.SingleAsync(r => r.RoleCode == roleCode, Ct)).Id;
            }

            return await As(Host.AdminUserId, s => s.RecordAuthorityAsync(
                new RecordAuthority(responsibility, typeId, unitId, category, roleId, null, "TEST-ORDER/2026", from ?? ServiceTestHost.GrantStart, to), Ct));
        }

        public Task<Guid> RecordAppointmentAsync(string responsibility, Guid appointmentId, Guid? typeId = null, DateOnly? to = null) =>
            As(Host.AdminUserId, s => s.RecordAuthorityAsync(
                new RecordAuthority(responsibility, typeId, null, null, null, appointmentId, "TEST-APPT-ORDER/2026", ServiceTestHost.GrantStart, to), Ct));

        public async Task<Guid> UserAsync(string username, string roleCode, Guid? scope = null, DateOnly? validTo = null, Guid? personId = null)
        {
            await using var context = Host.NewContext();
            var role = await context.Roles.SingleAsync(r => r.RoleCode == roleCode, Ct);
            var user = new User
            {
                Username = username, DisplayName = username, PasswordHash = Host.Hasher.Hash(ServiceTestHost.AdminPassword), MustChangePassword = false,
                CreatedAt = Host.Clock.UtcNow, PersonId = personId,
            };
            context.Add(user);
            context.Add(new UserRole { UserId = user.Id, RoleId = role.Id, ScopeUnitId = scope ?? Unit, IncludeSubunits = true, ValidFrom = ServiceTestHost.GrantStart, ValidTo = validTo });
            await context.SaveChangesAsync(Ct);
            return user.Id;
        }

        public async Task<T> As<T>(Guid user, Func<VerificationService, Task<T>> action)
        {
            Host.CurrentUser.UserId = user;
            return await Host.RunAsync<VerificationService, T>(action);
        }

        public async Task As(Guid user, Func<VerificationService, Task> action) =>
            await As<int>(user, async s =>
            {
                await action(s);
                return 0;
            });

        public Task<T> Query<T>(Guid user, Func<VerificationQueries, Task<T>> action)
        {
            Host.CurrentUser.UserId = user;
            return Host.RunAsync<VerificationQueries, T>(action);
        }

        public Task<Guid> ScheduleAsync(string typeCode, string frequency, DateOnly? start = null, string policy = VerificationAssignmentPolicies.Coordinator, Guid? appointment = null, int? lead = null) =>
            As(Host.AdminUserId, s => s.CreateScheduleAsync(
                new CreateVerificationSchedule(Types[typeCode], frequency, start ?? Today, Unit, "Battalion HQ registers", appointment, policy, null, lead, "Order 12/2026",
                    policy == VerificationAssignmentPolicies.StandingAppointment ? InitialAuth : null, null, policy == VerificationAssignmentPolicies.StandingAppointment ? Reviewer : null), Ct)); // a standing appointment assigns the whole team itself

        public async Task<Guid> OneOccurrenceAsync(string typeCode = "VER_ROUTINE_ADMIN")
        {
            await ScheduleAsync(typeCode, VerificationFrequencies.Monthly);
            await As(Coordinator, s => s.GenerateNowAsync(Unit, Ct));
            await using var context = Host.NewContext();
            return await context.VerificationOccurrences.Where(o => o.InspectionTypeId == Types[typeCode]).Select(o => o.Id).SingleAsync(Ct);
        }

        /// <summary>
        /// The first assignment is the coordinator's team assignment (initial authority, inspector, reviewing authority) followed by the initial authority's
        /// documentation check, which hands the inspection to the inspector; once a team exists this is a reassignment of the inspector with a reason.
        /// </summary>
        public async Task AssignCompatAsync(Guid occurrence, Guid inspector, string? reason, params int[] nonCompliantDocumentItems)
        {
            string status;
            await using (var context = Host.NewContext())
            {
                status = await context.VerificationOccurrences.Where(o => o.Id == occurrence).Select(o => o.StatusCode).SingleAsync(Ct);
            }

            if (status != OccurrenceStatuses.AwaitingAssignment)
            {
                await As(Coordinator, s => s.AssignAsync(occurrence, inspector, reason, Ct));
                return;
            }

            await As(Coordinator, s => s.AssignTeamAsync(occurrence, new AssignTeam(InitialAuth, inspector, Reviewer), Ct));
            var documents = (await Detail(Coordinator, occurrence)).Responses.Where(r => r.CategoryCode == VerificationCategories.Documentation).ToList();
            await As(InitialAuth, s => s.SavePreliminaryAsync(occurrence, [.. documents.Select(r => nonCompliantDocumentItems.Contains(r.ItemNo) ? new ResponseInput(r.Id, VerificationResponses.NonCompliant, $"Finding on item {r.ItemNo}") : new ResponseInput(r.Id, VerificationResponses.Compliant, null))], null, Ct));
            await As(InitialAuth, s => s.SubmitPreliminaryAsync(occurrence, Ct));
        }

        public Task<VerOccurrenceDetail> Detail(Guid user, Guid occurrence) => Query(user, q => q.DetailAsync(occurrence, Ct));

        /// <summary>Assigns, starts and answers every item compliant except the given items, which are non-compliant with a finding.</summary>
        public async Task<VerOccurrenceDetail> StartAndAnswerAsync(Guid occurrence, Guid inspector, params int[] nonCompliantItems)
        {
            await AssignCompatAsync(occurrence, inspector, null, nonCompliantItems);
            await As(inspector, s => s.StartAsync(occurrence, Ct));
            var detail = await Detail(inspector, occurrence);
            var inputs = detail.Responses.Where(r => r.CategoryCode != VerificationCategories.Documentation).Select(r => nonCompliantItems.Contains(r.ItemNo)
                ? new ResponseInput(r.Id, VerificationResponses.NonCompliant, $"Finding on item {r.ItemNo}")
                : new ResponseInput(r.Id, VerificationResponses.Compliant, null)).ToList();
            await As(inspector, s => s.SaveResponsesAsync(occurrence, inputs, null, Ct));
            return await Detail(inspector, occurrence);
        }

        public Task<Guid> ObserveAsync(Guid occurrence, Guid inspector, VerResponseItem item, Guid? owner, DateOnly? target) =>
            As(inspector, s => s.SaveObservationAsync(new SaveObservation(null, occurrence, item.Id, null, $"Observation on item {item.ItemNo}", VerificationSeverities.High, owner, target, null), Ct));

        public async Task<(Guid Occurrence, Guid Observation)> SubmittedWithOneObservationAsync()
        {
            var occurrence = await OneOccurrenceAsync();
            var detail = await StartAndAnswerAsync(occurrence, Inspector, 3);
            var observation = await ObserveAsync(occurrence, Inspector, detail.Responses.Single(r => r.ItemNo == 3), Owner, Today.AddDays(14));
            await As(Inspector, s => s.SubmitAsync(occurrence, Ct));
            return (occurrence, observation);
        }

        public async Task<List<VerificationEvent>> EventsAsync(Guid occurrence)
        {
            await using var context = Host.NewContext();
            return await context.VerificationEvents.Where(e => e.OccurrenceId == occurrence).OrderBy(e => e.At).ThenBy(e => e.Id).ToListAsync(Ct);
        }

        public void Dispose() => Host.Dispose();
    }

    private static async Task<string> RuleCodeAsync(Task task)
    {
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => task);
        return ex.Code;
    }

    // ---- My Tasks ------------------------------------------------------------------------------------------------------------------
    private static async Task<List<VerTask>> TasksOfAsync(World w, Guid user) => [.. await w.Query(user, q => q.TasksAsync(Ct))];

    [Fact]
    public async Task Tasks_follow_the_inspection_from_person_to_person_and_only_to_those_who_may_act()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();

        // generated: only the coordinator has work (assign); nobody else sees it
        var assign = Assert.Single(await TasksOfAsync(w, w.Coordinator));
        Assert.Equal(("ASSIGN", true, "INSPECTION"), (assign.ActionCode, assign.CanActNow, assign.Kind));
        Assert.Equal(occurrence, assign.SubjectId);
        Assert.Empty(await TasksOfAsync(w, w.Inspector));
        Assert.Empty(await TasksOfAsync(w, w.Reviewer));
        Assert.Empty(await TasksOfAsync(w, w.Outsider));

        // assigned: the chosen inspector gets it, the other inspector does not, the coordinator's task is gone
        await w.AssignCompatAsync(occurrence, w.Inspector, null, 3);
        Assert.Equal("START", Assert.Single(await TasksOfAsync(w, w.Inspector)).ActionCode);
        Assert.Empty(await TasksOfAsync(w, w.Inspector2));
        Assert.Empty(await TasksOfAsync(w, w.Coordinator));

        await w.As(w.Inspector, s => s.StartAsync(occurrence, Ct));
        var detail = await w.Detail(w.Inspector, occurrence);
        var inputs = detail.Responses.Where(r => r.CategoryCode != VerificationCategories.Documentation).Select(r => r.ItemNo == 3
            ? new ResponseInput(r.Id, VerificationResponses.NonCompliant, "Finding on item 3")
            : new ResponseInput(r.Id, VerificationResponses.Compliant, null)).ToList();
        await w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, inputs, null, Ct));
        Assert.Equal("CONTINUE", Assert.Single(await TasksOfAsync(w, w.Inspector)).ActionCode);
        var observation = await w.ObserveAsync(occurrence, w.Inspector, detail.Responses.Single(r => r.ItemNo == 3), w.Owner, w.Today.AddDays(14));

        // submitted: it moves to the reviewing authority; the inspector keeps a read-only follow entry
        await w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct));
        var review = Assert.Single(await TasksOfAsync(w, w.Reviewer));
        Assert.Equal(("REVIEW", true), (review.ActionCode, review.CanActNow));
        var follow = Assert.Single(await TasksOfAsync(w, w.Inspector));
        Assert.Equal(("AWAIT_REVIEW", false), (follow.ActionCode, follow.CanActNow));

        // returned: it reappears for the inspector with the reviewer's remarks
        await w.As(w.Reviewer, s => s.StartReviewAsync(occurrence, Ct));
        Assert.Equal("DECIDE", Assert.Single(await TasksOfAsync(w, w.Reviewer)).ActionCode);
        await w.As(w.Reviewer, s => s.ReturnReportAsync(occurrence, "Item 6 needs a remark", Ct));
        var correct = Assert.Single(await TasksOfAsync(w, w.Inspector));
        Assert.Equal(("CORRECT", true, "Item 6 needs a remark"), (correct.ActionCode, correct.CanActNow, correct.Detail));
        Assert.Empty(await TasksOfAsync(w, w.Reviewer));
        await w.As(w.Inspector, s => s.StartAsync(occurrence, Ct));
        await w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct));

        // accepted with an open corrective action: the owner gets the action; nobody can close yet
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, "Accepted", Ct));
        Assert.Equal("START_ACTION", Assert.Single(await TasksOfAsync(w, w.Owner)).ActionCode);
        Assert.DoesNotContain(await TasksOfAsync(w, w.Reviewer), t => t.Kind == "INSPECTION"); // the review is done; the inspector closes
        Assert.Equal("AWAIT_ACTIONS", Assert.Single(await TasksOfAsync(w, w.Inspector)).ActionCode);
        await w.As(w.Owner, s => s.StartActionAsync(observation, Ct));
        Assert.Equal("SUBMIT_ACTION", Assert.Single(await TasksOfAsync(w, w.Owner)).ActionCode);
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Done", "Register page 14", Ct));
        Assert.Empty(await TasksOfAsync(w, w.Owner));
        Assert.Contains(await TasksOfAsync(w, w.Reviewer), t => t.Kind == "INSPECTION_ACTION" && t.ActionCode == "VERIFY" && t.CanActNow);
        await w.As(w.Reviewer, s => s.StartClosureVerificationAsync(observation, Ct));
        await w.As(w.Reviewer, s => s.VerifyClosureAsync(observation, "Seen", Ct));

        // all actions verified: the closure step now exists for the assigned inspector, who closes
        Assert.DoesNotContain(await TasksOfAsync(w, w.Reviewer), t => t.Kind == "INSPECTION");
        var close = Assert.Single(await TasksOfAsync(w, w.Inspector));
        Assert.Equal(("CLOSE", true), (close.ActionCode, close.CanActNow));
        await w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct));
        Assert.Empty(await TasksOfAsync(w, w.Reviewer));
        Assert.Empty(await TasksOfAsync(w, w.Inspector));
    }

    // ---- reference data -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Seed_provides_eight_types_each_with_the_25_item_checklist_and_no_authority_entry()
    {
        using var w = await World.CreateAsync();
        await using var context = w.Host.NewContext();
        Assert.Equal(8, w.Types.Count);
        foreach (var (code, id) in w.Types)
        {
            var template = await context.ChecklistTemplates.SingleAsync(t => t.InspectionTypeId == id, Ct);
            Assert.Equal(TemplateStatuses.Active, template.StatusCode);
            Assert.Equal(1, template.VersionNo);
            Assert.Equal(25, await context.ChecklistItems.CountAsync(i => i.TemplateId == template.Id, Ct));
        }

        var command = await context.ChecklistTemplates.SingleAsync(t => t.InspectionTypeId == w.Types["VER_COMMAND"], Ct);
        var items = await context.ChecklistItems.Where(i => i.TemplateId == command.Id).OrderBy(i => i.ItemNo).ToListAsync(Ct);
        Assert.Equal(25, items.Count);
        Assert.Equal(VerificationCategories.All, items.Select(i => i.CategoryCode!).Distinct().ToList());
        Assert.Equal([7, 5, 4, 4, 5], VerificationCategories.All.Select(c => items.Count(i => i.CategoryCode == c)).ToArray());
    }

    [Fact]
    public async Task Coordinator_inspector_and_reviewer_are_three_separate_permissions()
    {
        using var w = await World.CreateAsync();
        await using var context = w.Host.NewContext();
        var coordinator = await context.Roles.SingleAsync(r => r.RoleCode == "INSPECTION_COORDINATOR", Ct);
        var codes = await (from rp in context.RolePermissions join p in context.Permissions on rp.PermissionId equals p.Id where rp.RoleId == coordinator.Id select p.PermissionCode).ToListAsync(Ct);
        Assert.Contains("ver.coordinate", codes);
        Assert.DoesNotContain("ver.inspect", codes);
        Assert.DoesNotContain("ver.review", codes);
        var koteJco = await context.Roles.SingleAsync(r => r.RoleCode == "KOTE_JCO", Ct);
        var jcoCodes = await (from rp in context.RolePermissions join p in context.Permissions on rp.PermissionId equals p.Id where rp.RoleId == koteJco.Id select p.PermissionCode).ToListAsync(Ct);
        Assert.DoesNotContain("ver.coordinate", jcoCodes); // Kote JCO is never the coordinator by profile; the coordinator is a dedicated account
        Assert.DoesNotContain("ver.review", jcoCodes);
    }

    // ---- schedules and generation ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Generation_is_idempotent_and_never_duplicates_an_occurrence()
    {
        using var w = await World.CreateAsync();
        await w.ScheduleAsync("VER_ROUTINE_ADMIN", VerificationFrequencies.Monthly);

        var first = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));
        var second = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));
        var all = await w.As(w.Host.AdminUserId, s => s.GenerateAllAsync(Ct));

        Assert.Equal(1, first.Created);
        Assert.Equal(0, second.Created);
        Assert.Equal(0, all.Created);
        await using var context = w.Host.NewContext();
        Assert.Equal(1, await context.VerificationOccurrences.CountAsync(Ct));
        var schedule = await context.VerificationSchedules.SingleAsync(Ct);
        Assert.Equal(1, schedule.NextIndex);
        Assert.Equal(w.Today.AddMonths(1), schedule.NextDueDate);
    }

    [Fact]
    public async Task A_missed_daily_inspection_is_generated_late_for_every_missed_day_and_flagged_overdue()
    {
        using var w = await World.CreateAsync();
        await w.ScheduleAsync("VER_TECHNICAL", VerificationFrequencies.Daily, start: w.Today);
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddDays(3); // nobody ran the job for three days

        var result = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));

        Assert.Equal(4, result.Created); // the 15th, 16th, 17th and 18th
        var overdue = await w.Query(w.Coordinator, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "overdue", null, null, null, null, null, null, null), Ct));
        Assert.Equal(3, overdue.Count);
        Assert.All(overdue, o => Assert.True(o.IsOverdue));
        Assert.Equal(3, result.Escalated);
        var again = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));
        Assert.Equal(0, again.Created);
        Assert.Equal(0, again.Escalated); // escalated once, not every run
    }

    [Fact]
    public async Task Lead_days_create_the_occurrence_before_it_is_due_and_not_earlier()
    {
        using var w = await World.CreateAsync();
        var start = w.Today.AddDays(10);
        await w.ScheduleAsync("VER_COMMAND", VerificationFrequencies.Quarterly, start: start, lead: 7);
        Assert.Equal(0, (await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct))).Created);
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddDays(3);
        Assert.Equal(1, (await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct))).Created);
        var upcoming = await w.Query(w.Coordinator, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "upcoming", null, null, null, null, null, null, null), Ct));
        Assert.Single(upcoming);
        Assert.Equal(start, upcoming[0].DueDate);
    }

    [Fact]
    public async Task All_six_frequencies_and_all_eight_types_can_be_scheduled_and_generate()
    {
        using var w = await World.CreateAsync();
        var frequencies = VerificationFrequencies.All;
        var types = w.Types.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        for (var i = 0; i < types.Count; i++)
        {
            await w.ScheduleAsync(types[i], frequencies[i % frequencies.Count], lead: 0);
        }

        // one more of each frequency on the first type so all six are exercised
        foreach (var frequency in frequencies)
        {
            await w.ScheduleAsync(types[0], frequency, lead: 0);
        }

        var result = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));
        Assert.Equal(types.Count + frequencies.Count, result.Created);
        await using var context = w.Host.NewContext();
        var used = await context.VerificationOccurrences.Select(o => o.FrequencyCode!).Distinct().ToListAsync(Ct);
        Assert.Equal(6, used.Count);
        Assert.Equal(8, await context.VerificationOccurrences.Select(o => o.InspectionTypeId).Distinct().CountAsync(Ct));
    }

    [Fact]
    public async Task Changing_the_frequency_re_anchors_without_losing_or_repeating_an_occurrence()
    {
        using var w = await World.CreateAsync();
        var schedule = await w.ScheduleAsync("VER_ROUTINE_ADMIN", VerificationFrequencies.Monthly);
        await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct)); // generates the 15 January occurrence; next due is 15 February

        await w.As(w.Host.AdminUserId, s => s.UpdateScheduleAsync(schedule, new UpdateVerificationSchedule(VerificationFrequencies.Weekly, null, null, null, null, null, "Command decided weekly checks"), Ct));
        await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddDays(40);
        await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));

        await using var context = w.Host.NewContext();
        var dues = await context.VerificationOccurrences.OrderBy(o => o.DueDate).Select(o => o.DueDate).ToListAsync(Ct);
        Assert.Equal(dues.Distinct().Count(), dues.Count);
        Assert.Equal(new DateOnly(2026, 1, 15), dues[0]);
        Assert.Equal(new DateOnly(2026, 2, 15), dues[1]); // the next monthly date is kept as the new anchor
        Assert.Equal(new DateOnly(2026, 2, 22), dues[2]);
        var history = await context.VerificationEvents.Where(e => e.EntityId == schedule && e.ActionCode == "CHANGED").SingleAsync(Ct);
        Assert.Contains("Command decided weekly checks", history.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_suspended_schedule_generates_nothing_and_resuming_records_the_skipped_dates()
    {
        using var w = await World.CreateAsync();
        var schedule = await w.ScheduleAsync("VER_TECHNICAL", VerificationFrequencies.Weekly, lead: 0);
        await w.As(w.Host.AdminUserId, s => s.SetScheduleSuspendedAsync(schedule, true, "Unit on exercise", Ct));
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddDays(21);
        Assert.Equal(0, (await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct))).Created);

        await w.As(w.Host.AdminUserId, s => s.SetScheduleSuspendedAsync(schedule, false, "Back from exercise", Ct));
        await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));

        await using var context = w.Host.NewContext();
        var resumed = await context.VerificationEvents.SingleAsync(e => e.EntityId == schedule && e.ActionCode == "RESUMED", Ct);
        Assert.Contains("3 due date(s)", resumed.Detail, StringComparison.Ordinal);
        Assert.Equal(1, await context.VerificationOccurrences.CountAsync(Ct)); // only the date that is due now, nothing silently invented
    }

    [Fact]
    public async Task Only_the_schedule_authority_can_change_schedules_and_the_coordinator_cannot_without_it()
    {
        using var w = await World.CreateAsync();
        var create = new CreateVerificationSchedule(w.Types["VER_TECHNICAL"], VerificationFrequencies.Daily, w.Today, w.Unit, "x", null, VerificationAssignmentPolicies.Coordinator, null, null, null);
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Outsider, s => s.CreateScheduleAsync(create, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Inspector, s => s.CreateScheduleAsync(create, Ct)));
        Assert.Equal("ver.policy.unknown", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.CreateScheduleAsync(create with { AssignmentPolicyCode = "WHOEVER" }, Ct))));
        Assert.Equal("ver.appointment.required", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.CreateScheduleAsync(create with { AssignmentPolicyCode = VerificationAssignmentPolicies.StandingAppointment }, Ct))));
        Assert.Equal("ver.frequency.unknown", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.CreateScheduleAsync(create with { FrequencyCode = "HOURLY" }, Ct))));
    }

    // ---- standing (Armourer) assignment ---------------------------------------------------------------------------------------------

    private static async Task<(Guid Appointment, Guid Armourer, Guid HoldingId)> ArmourerAsync(World w, DateOnly? holdingEnds = null, bool withRole = true)
    {
        await using var context = w.Host.NewContext();
        var appointment = new Appointment { UnitId = w.Unit, AppointmentCode = "ARMOURER", Title = "Armourer" };
        var person = new Person { PersonnelNumber = "ARM-1", FullName = "The Armourer" };
        context.AddRange(appointment, person);
        var holding = new AppointmentHolding { AppointmentId = appointment.Id, PersonId = person.Id, FromDate = new DateOnly(2026, 1, 1), ToDate = holdingEnds };
        context.Add(holding);
        await context.SaveChangesAsync(Ct);
        await w.RecordAppointmentAsync(VerificationResponsibilities.Inspector, appointment.Id, w.Types["VER_TECHNICAL"]);
        var user = withRole ? await w.UserAsync("armourer", "ARMOURER", personId: person.Id) : await w.UserAsync("armourer", "SOLDIER", personId: person.Id);
        return (appointment.Id, user, holding.Id);
    }

    [Fact]
    public async Task The_daily_armourer_inspection_is_assigned_automatically_to_the_valid_appointment_holder()
    {
        using var w = await World.CreateAsync();
        var (appointment, armourer, _) = await ArmourerAsync(w);
        await w.ScheduleAsync("VER_TECHNICAL", VerificationFrequencies.Daily, policy: VerificationAssignmentPolicies.StandingAppointment, appointment: appointment);

        var result = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));

        Assert.Equal(1, result.AutoAssigned);
        Assert.Equal(0, result.Exceptions);
        var item = Assert.Single(await w.Query(w.Coordinator, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "all", null, null, null, null, null, null, null), Ct)));
        Assert.Equal(OccurrenceStatuses.DocumentationCheck, item.StatusCode); // the whole team is set; the Initial Authority checks the documents first
        Assert.Equal(armourer, item.AssignedInspectorUserId);
        var documents = (await w.Detail(w.Coordinator, item.Id)).Responses.Where(r => r.CategoryCode == VerificationCategories.Documentation).ToList();
        await w.As(w.InitialAuth, s => s.SavePreliminaryAsync(item.Id, [.. documents.Select(r => new ResponseInput(r.Id, VerificationResponses.Compliant, null))], null, Ct));
        await w.As(w.InitialAuth, s => s.SubmitPreliminaryAsync(item.Id, Ct));
        var mine = Assert.Single(await w.Query(armourer, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "mine", null, null, null, null, null, null, null), Ct)));
        Assert.Equal(OccurrenceStatuses.Assigned, mine.StatusCode);
        var history = await w.EventsAsync(item.Id);
        Assert.Contains(history, e => e.ActionCode == "AUTO_ASSIGNED");

        // tomorrow's inspection appears without anybody approving anything
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddDays(1);
        Assert.Equal(1, (await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct))).AutoAssigned);
    }

    [Fact]
    public async Task Without_a_valid_holder_the_inspection_is_not_assigned_and_a_visible_exception_is_raised_once()
    {
        using var w = await World.CreateAsync();
        var (appointment, _, _) = await ArmourerAsync(w, holdingEnds: new DateOnly(2026, 1, 10)); // the holding ended before today
        await w.ScheduleAsync("VER_TECHNICAL", VerificationFrequencies.Daily, policy: VerificationAssignmentPolicies.StandingAppointment, appointment: appointment);

        var result = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));
        await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));

        Assert.Equal(1, result.Exceptions);
        var queue = await w.Query(w.Coordinator, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "queue", null, null, null, null, null, null, null), Ct));
        Assert.Single(queue); // fails closed: waiting in the coordinator's queue, assigned to nobody
        Assert.Null(queue[0].AssignedInspectorUserId);
        var exceptions = await w.Query(w.Coordinator, q => q.ExceptionsAsync(w.Unit, true, Ct));
        var raised = Assert.Single(exceptions);
        Assert.Contains("No valid holder", raised.Reason, StringComparison.Ordinal);
        Assert.Equal(1, (await w.Query(w.Coordinator, q => q.OverviewAsync(w.Unit, Ct))).OpenExceptions);

        await w.As(w.Coordinator, s => s.ResolveExceptionAsync(raised.Id, Ct));
        Assert.Empty(await w.Query(w.Coordinator, q => q.ExceptionsAsync(w.Unit, true, Ct)));
    }

    [Fact]
    public async Task A_holder_who_is_not_authorised_for_the_type_is_never_assigned()
    {
        using var w = await World.CreateAsync();
        var (appointment, _, _) = await ArmourerAsync(w, withRole: false); // holds the appointment but not the Armourer role
        await w.ScheduleAsync("VER_TECHNICAL", VerificationFrequencies.Daily, policy: VerificationAssignmentPolicies.StandingAppointment, appointment: appointment);

        var result = await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));

        Assert.Equal(0, result.AutoAssigned);
        Assert.Equal(1, result.Exceptions);
        var raised = Assert.Single(await w.Query(w.Coordinator, q => q.ExceptionsAsync(w.Unit, true, Ct)));
        Assert.Contains("not authorised to conduct", raised.Reason, StringComparison.Ordinal);
    }

    // ---- assignment -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_coordinator_assigns_only_authorised_inspectors_and_reassignment_needs_a_reason_and_is_recorded()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();

        var candidates = await w.Query(w.Coordinator, q => q.CandidatesAsync(occurrence, Ct));
        Assert.Equal(["kotejco", "kotejco2"], candidates.Select(c => c.Username).Order().ToArray());

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Reviewer, s => s.AssignAsync(occurrence, w.Inspector, null, Ct)));       // the reviewing authority is not the coordinator
        Assert.Equal("ver.assign.ineligible", await RuleCodeAsync(w.AssignCompatAsync(occurrence, w.Reviewer, null))); // 2IC is not authorised for this type
        Assert.Equal("ver.assign.ineligible", await RuleCodeAsync(w.AssignCompatAsync(occurrence, w.Outsider, null)));

        await w.AssignCompatAsync(occurrence, w.Inspector, null);
        Assert.Equal("validation.required", await RuleCodeAsync(w.AssignCompatAsync(occurrence, w.Inspector2, " ")));
        await w.AssignCompatAsync(occurrence, w.Inspector2, "Inspector on leave");

        var detail = await w.Detail(w.Coordinator, occurrence);
        Assert.Equal(w.Inspector2, detail.Occurrence.AssignedInspectorUserId);
        Assert.Equal(1, detail.ReassignmentCount);
        Assert.Contains(detail.History, e => e.ActionCode == "REASSIGNED" && e.Detail!.Contains("Inspector on leave", StringComparison.Ordinal) && e.Detail.Contains("TEST-ORDER/2026", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_any_authority_entry_for_the_type_nobody_can_be_assigned()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync("VER_ROUTINE_ADMIN");
        await w.As(w.Host.AdminUserId, s => s.WithdrawAuthorityAsync(w.InspectorAuthority, "Order superseded", Ct));

        Assert.Empty(await w.Query(w.Coordinator, q => q.CandidatesAsync(occurrence, Ct)));
        Assert.Equal("ver.assign.ineligible", await RuleCodeAsync(w.AssignCompatAsync(occurrence, w.Inspector, null)));
    }

    [Fact]
    public async Task Concurrent_assignments_cannot_both_win()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();

        var results = await Task.WhenAll(
            Attempt(w, () => w.AssignCompatAsync(occurrence, w.Inspector, null)),
            Attempt(w, () => w.AssignCompatAsync(occurrence, w.Inspector2, null)));

        Assert.Equal(1, results.Count(r => r));
        await using var context = w.Host.NewContext();
        var stored = await context.VerificationOccurrences.SingleAsync(o => o.Id == occurrence, Ct);
        Assert.Equal(0, stored.ReassignmentCount);
        Assert.NotNull(stored.AssignedInspectorUserId);

        static async Task<bool> Attempt(World world, Func<Task> action)
        {
            try
            {
                await action();
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return false; // the loser is refused (rule, concurrency or busy-database); only the number of winners matters
            }
        }
    }

    // ---- special inspection ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_special_inspection_needs_authority_a_reason_and_an_order_and_uses_the_same_assignment_queue()
    {
        using var w = await World.CreateAsync();
        var commander = await w.UserAsync("co", "BN_CO");
        var request = new RequestSpecialInspection(w.Types["VER_SPECIAL"], w.Unit, "Complaint about ammunition records", "Ammunition account", w.Today.AddDays(5), "CO letter 41/2026", VerificationSeverities.High);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Coordinator, s => s.RequestSpecialAsync(request, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Inspector, s => s.RequestSpecialAsync(request, Ct)));
        Assert.Equal("validation.required", await RuleCodeAsync(w.As(commander, s => s.RequestSpecialAsync(request with { OrderReference = " " }, Ct))));
        Assert.Equal("validation.required", await RuleCodeAsync(w.As(commander, s => s.RequestSpecialAsync(request with { Reason = "" }, Ct))));
        Assert.Equal("ver.due.past", await RuleCodeAsync(w.As(commander, s => s.RequestSpecialAsync(request with { RequestedDueDate = w.Today.AddDays(-1) }, Ct))));
        Assert.Equal("ver.priority.unknown", await RuleCodeAsync(w.As(commander, s => s.RequestSpecialAsync(request with { PriorityCode = "URGENT!!" }, Ct))));

        var id = await w.As(commander, s => s.RequestSpecialAsync(request, Ct));
        var queue = await w.Query(w.Coordinator, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "queue", null, null, null, null, null, null, null), Ct));
        var item = Assert.Single(queue);
        Assert.Equal(id, item.Id);
        Assert.Equal(VerificationSources.Special, item.SourceCode);
        Assert.Equal(VerificationSeverities.High, item.PriorityCode);

        // BN_CO is an authorised inspector in this fixture, so the coordinator may assign the commander or the board officer
        await w.AssignCompatAsync(id, commander, null);
        Assert.Equal(OccurrenceStatuses.Assigned, (await w.Detail(commander, id)).Occurrence.StatusCode);
    }

    // ---- execution, review, closure -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_complete_workflow_from_schedule_to_verified_closure()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        var queue = await w.Query(w.Coordinator, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "queue", null, null, null, null, null, null, null), Ct));
        Assert.Equal("Assign the team", Assert.Single(queue).NextAction);

        // the inspector cannot see or open it until it is assigned to them
        Assert.Empty(await w.Query(w.Inspector, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "mine", null, null, null, null, null, null, null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Detail(w.Outsider, occurrence));

        var answered = await w.StartAndAnswerAsync(occurrence, w.Inspector, 3);
        Assert.Equal(25, answered.Responses.Count); // every inspection carries the full 25-item checklist
        Assert.Equal(OccurrenceStatuses.InProgress, answered.Occurrence.StatusCode);
        var contextView = await w.Query(w.Inspector, q => q.ContextAsync(occurrence, Ct));
        Assert.Contains(contextView.Sections, s => s.Key == "appointments");
        Assert.All(contextView.Sections, s => Assert.True(s.Lines.Count > 0 || s.Note is not null)); // a real note when there is nothing, never an invented record

        var item3 = answered.Responses.Single(r => r.ItemNo == 3);
        Assert.Equal("ver.submit.no_observation", await RuleCodeAsync(w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct))));
        var observation = await w.ObserveAsync(occurrence, w.Inspector, item3, null, null);
        Assert.Equal("ver.submit.owner_missing", await RuleCodeAsync(w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct))));
        var sameAgain = await w.ObserveAsync(occurrence, w.Inspector, item3, w.Owner, w.Today.AddDays(14));
        Assert.Equal(observation, sameAgain); // saving again updates; it never duplicates

        await w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct));
        Assert.Equal("ver.submit.state", await RuleCodeAsync(w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct)))); // duplicate retry is refused, not applied twice
        Assert.Equal(1, (await w.Detail(w.Reviewer, occurrence)).SubmissionCount);

        // the reviewing authority returns it; the inspector corrects and resubmits
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Coordinator, s => s.StartReviewAsync(occurrence, Ct))); // coordinator is not the reviewing authority
        await w.As(w.Reviewer, s => s.StartReviewAsync(occurrence, Ct));
        Assert.Equal("validation.required", await RuleCodeAsync(w.As(w.Reviewer, s => s.ReturnReportAsync(occurrence, " ", Ct))));
        await w.As(w.Reviewer, s => s.ReturnReportAsync(occurrence, "Item 6 needs a remark", Ct));
        var returned = await w.Detail(w.Inspector, occurrence);
        Assert.Equal(OccurrenceStatuses.Returned, returned.Occurrence.StatusCode);
        Assert.Equal("Item 6 needs a remark", returned.DecisionRemarks);
        await w.As(w.Inspector, s => s.StartAsync(occurrence, Ct));
        await w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct));
        var resubmitted = await w.Detail(w.Reviewer, occurrence);
        Assert.Equal(2, resubmitted.SubmissionCount);
        Assert.Single(resubmitted.Observations); // still one observation after resubmission

        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, "Accepted", Ct));
        Assert.Equal("ver.close.open_actions", await RuleCodeAsync(w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct))));

        // corrective action: owner works it, the reviewing authority verifies it
        await w.As(w.Owner, s => s.StartActionAsync(observation, Ct));
        Assert.Equal("validation.required", await RuleCodeAsync(w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Done", " ", Ct)))); // no evidence
        await Assert.ThrowsAsync<BusinessRuleException>(() => w.As(w.Inspector2, s => s.SubmitClosureAsync(observation, "Done", "Doc 1", Ct))); // not the owner
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Register authenticated", "Register page 14", Ct));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Owner, s => s.VerifyClosureAsync(observation, null, Ct)));       // the owner cannot verify
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Inspector, s => s.VerifyClosureAsync(observation, null, Ct)));   // nor can the inspector
        await w.As(w.Reviewer, s => s.StartClosureVerificationAsync(observation, Ct));
        await w.As(w.Reviewer, s => s.VerifyClosureAsync(observation, "Seen and verified", Ct));
        await w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct));

        var final = await w.Detail(w.Reviewer, occurrence);
        Assert.Equal(OccurrenceStatuses.Closed, final.Occurrence.StatusCode);
        var actions = final.History.Select(e => e.ActionCode).ToList();
        Assert.Equal(2, actions.Count(a => a == "SUBMITTED")); // first submission and the resubmission after the return
        foreach (var expected in new[] { "GENERATED", "ASSIGNED", "STARTED", "CHECKLIST_SAVED", "SUBMITTED", "REVIEW_STARTED", "RETURNED", "RESUMED", "ACCEPTED", "ACTION_STARTED", "CLOSURE_SUBMITTED", "VERIFICATION_STARTED", "CLOSED" })
        {
            Assert.Contains(expected, actions);
        }

        // the observation outlives its closed inspection and stays reachable
        var closedList = await w.Query(w.Reviewer, q => q.ObservationsAsync(new VerObservationQuery(w.Unit, "closed", null), Ct));
        var kept = Assert.Single(closedList);
        Assert.Equal(VerificationObservationStatuses.Closed, kept.StatusCode);
        Assert.Equal("Register page 14", kept.ClosureEvidenceReference);
        Assert.Empty(await w.Query(w.Reviewer, q => q.ObservationsAsync(new VerObservationQuery(w.Unit, "open", null), Ct)));
    }

    [Fact]
    public async Task Checklist_rules_are_enforced_before_a_report_can_be_submitted()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        await w.AssignCompatAsync(occurrence, w.Inspector, null);
        Assert.Equal("ver.edit.state", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [], null, Ct)))); // not started yet
        await w.As(w.Inspector, s => s.StartAsync(occurrence, Ct));
        var detail = await w.Detail(w.Inspector, occurrence);
        var first = detail.Responses.First(r => r.CategoryCode != VerificationCategories.Documentation); // the documents items belong to the Initial Authority

        Assert.Equal("ver.response.na_reason", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(first.Id, VerificationResponses.NotApplicable, " ")], null, Ct))));
        Assert.Equal("ver.response.finding", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(first.Id, VerificationResponses.NonCompliant, null)], null, Ct))));
        Assert.Equal("ver.response.code", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(first.Id, "MAYBE", null)], null, Ct))));
        Assert.Equal("ver.response.unknown", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(Guid.NewGuid(), VerificationResponses.Compliant, null)], null, Ct))));

        await w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(first.Id, VerificationResponses.NotApplicable, "No such register in this unit")], null, Ct));
        var missing = await RuleCodeAsync(w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct)));
        Assert.Equal("ver.submit.incomplete", missing);
        var stored = (await w.Detail(w.Inspector, occurrence)).Responses.Single(r => r.Id == first.Id);
        Assert.Equal(VerificationResponses.NotApplicable, stored.ResponseCode);
        Assert.Equal("No such register in this unit", stored.Remarks);

        // another inspector cannot touch someone else's inspection
        Assert.Equal("ver.inspector.not_assigned", await RuleCodeAsync(w.As(w.Inspector2, s => s.SaveResponsesAsync(occurrence, [], null, Ct))));
    }

    [Fact]
    public async Task An_observation_needs_a_non_compliant_item_a_valid_owner_and_a_future_target_date()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        var detail = await w.StartAndAnswerAsync(occurrence, w.Inspector, 2);
        var compliant = detail.Responses.First(r => r.ItemNo == 1);
        var nonCompliant = detail.Responses.Single(r => r.ItemNo == 2);

        Assert.Equal("ver.observation.not_noncompliant", await RuleCodeAsync(w.ObserveAsync(occurrence, w.Inspector, compliant, w.Owner, w.Today.AddDays(5))));
        Assert.Equal("ver.target.past", await RuleCodeAsync(w.ObserveAsync(occurrence, w.Inspector, nonCompliant, w.Owner, w.Today.AddDays(-1))));
        var otherCompany = await w.UserAsync("bravo", "SOLDIER", scope: w.Host.World.BravoCompany.Id); // active, but holds nothing in this unit
        Assert.Equal("ver.owner.permission", await RuleCodeAsync(w.ObserveAsync(occurrence, w.Inspector, nonCompliant, otherCompany, w.Today.AddDays(5))));
        var saved = await w.ObserveAsync(occurrence, w.Inspector, nonCompliant, w.Owner, w.Today.AddDays(5));
        Assert.Equal(saved, (await w.Detail(w.Inspector, occurrence)).Observations.Single().Id);
    }

    [Fact]
    public async Task An_observation_can_be_withdrawn_before_submission_and_an_item_with_an_observation_cannot_be_flipped_silently()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        var detail = await w.StartAndAnswerAsync(occurrence, w.Inspector, 10);
        var item = detail.Responses.Single(r => r.ItemNo == 10);
        var observation = await w.ObserveAsync(occurrence, w.Inspector, item, w.Owner, w.Today.AddDays(9));

        Assert.Equal("ver.response.has_observation", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(item.Id, VerificationResponses.Compliant, null)], null, Ct))));
        await w.As(w.Inspector, s => s.WithdrawObservationAsync(observation, "Raised in error", Ct));
        await w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(item.Id, VerificationResponses.Compliant, null)], null, Ct));
        await w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct));

        var stored = await w.Detail(w.Reviewer, occurrence);
        Assert.Equal(VerificationObservationStatuses.Cancelled, Assert.Single(stored.Observations).StatusCode); // history keeps the withdrawn record
        Assert.Equal(0, stored.Occurrence.OpenObservations);
    }

    [Fact]
    public async Task The_inspector_cannot_review_their_own_report_even_when_they_also_hold_the_review_permission()
    {
        using var w = await World.CreateAsync();
        var commander = await w.UserAsync("co", "BN_CO"); // command inspection: BN_CO may inspect and may review
        var occurrence = await w.OneOccurrenceAsync("VER_COMMAND");
        var detail = await w.StartAndAnswerAsync(occurrence, commander);
        Assert.All(detail.Responses, r => Assert.Equal(VerificationResponses.Compliant, r.ResponseCode));
        await w.As(commander, s => s.SubmitAsync(occurrence, Ct));

        Assert.Equal("ver.review.self", await RuleCodeAsync(w.As(commander, s => s.StartReviewAsync(occurrence, Ct))));
        Assert.Equal("ver.review.self", await RuleCodeAsync(w.As(commander, s => s.AcceptReportAsync(occurrence, null, Ct))));
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct)); // a different reviewing authority can
        await w.As(commander, s => s.CloseAsync(occurrence, true, null, Ct)); // the inspector closes; no observations: nothing to wait for
        Assert.Equal(OccurrenceStatuses.Closed, (await w.Detail(w.Reviewer, occurrence)).Occurrence.StatusCode);
    }

    [Fact]
    public async Task Closure_cannot_be_verified_by_the_action_owner_or_the_inspector_who_recorded_it()
    {
        using var w = await World.CreateAsync();
        // The 2IC both reviews and owns the corrective action: verifying their own work is refused.
        await w.RecordAsync(VerificationResponsibilities.ActionOwner, "BN_2IC");
        await w.RecordAsync(VerificationResponsibilities.Verifier, "BOARD_OFFICER");
        var occurrence = await w.OneOccurrenceAsync();
        var detail = await w.StartAndAnswerAsync(occurrence, w.Inspector, 3);
        var observation = await w.ObserveAsync(occurrence, w.Inspector, detail.Responses.Single(r => r.ItemNo == 3), w.Reviewer, w.Today.AddDays(7));
        await w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct));
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        await w.As(w.Reviewer, s => s.SubmitClosureAsync(observation, "Done", "Order 5/26", Ct));

        Assert.Equal("ver.verify.self", await RuleCodeAsync(w.As(w.Reviewer, s => s.VerifyClosureAsync(observation, null, Ct))));
        var other = await w.UserAsync("board", "BOARD_OFFICER");
        await w.As(other, s => s.VerifyClosureAsync(observation, "Verified independently", Ct));
        await using var context = w.Host.NewContext();
        var stored = await context.VerificationObservations.SingleAsync(Ct);
        Assert.Equal(other, stored.VerifiedByUserId);
        // and the schema refuses it even if a bug skipped the service rule
        var ex = await Assert.ThrowsAnyAsync<DbUpdateException>(async () =>
        {
            stored.VerifiedByUserId = stored.ActionOwnerUserId;
            await context.SaveChangesAsync(Ct);
        });
        Assert.Contains("independent_verifier", ex.InnerException?.Message ?? ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_returned_corrective_action_goes_back_to_its_owner_and_a_closed_observation_can_be_reopened()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Partly done", "Memo 1", Ct));
        await w.As(w.Reviewer, s => s.ReturnActionAsync(observation, "Annexure missing", Ct));
        Assert.Equal(VerificationObservationStatuses.InProgress, (await w.Detail(w.Reviewer, occurrence)).Observations.Single().StatusCode);

        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Annexure attached", "Memo 2", Ct));
        await w.As(w.Reviewer, s => s.VerifyClosureAsync(observation, null, Ct));
        await w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct));

        Assert.Equal("validation.required", await RuleCodeAsync(w.As(w.Reviewer, s => s.ReopenAsync(observation, " ", Ct))));
        await w.As(w.Reviewer, s => s.ReopenAsync(observation, "Recurrence found", Ct));
        var reopened = await w.Detail(w.Reviewer, occurrence);
        Assert.Equal(VerificationObservationStatuses.Assigned, reopened.Observations.Single().StatusCode);
        Assert.Equal(1, reopened.Observations.Single().ReopenCount);
        Assert.Equal(OccurrenceStatuses.Accepted, reopened.Occurrence.StatusCode); // a closed inspection is never left closed with an open action
        Assert.Equal("ver.close.open_actions", await RuleCodeAsync(w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct))));
    }

    [Fact]
    public async Task An_overdue_corrective_action_is_escalated_once_and_shows_in_the_overdue_view()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddDays(20); // target was today + 14

        var first = await w.As(w.Host.AdminUserId, s => s.GenerateAllAsync(Ct));
        var second = await w.As(w.Host.AdminUserId, s => s.GenerateAllAsync(Ct));

        Assert.True(first.Escalated >= 1);
        Assert.Equal(0, second.Escalated);
        var overdue = Assert.Single(await w.Query(w.Reviewer, q => q.ObservationsAsync(new VerObservationQuery(w.Unit, "overdue", null), Ct)));
        Assert.Equal(observation, overdue.Id);
        Assert.True(overdue.IsOverdue);
        Assert.Equal(1, (await w.Query(w.Reviewer, q => q.OverviewAsync(w.Unit, Ct))).OverdueActions);
        Assert.Single(await w.Query(w.Owner, q => q.ObservationsAsync(new VerObservationQuery(null, "mine", null), Ct))); // the owner sees it without any unit permission

        // reassigning the owner with a new date clears the escalation
        await w.As(w.Coordinator, s => s.AssignOwnerAsync(observation, w.Owner, w.Today.AddDays(5), Ct));
        Assert.Empty(await w.Query(w.Reviewer, q => q.ObservationsAsync(new VerObservationQuery(w.Unit, "overdue", null), Ct)));
    }

    // ---- appointments and permissions change during the workflow --------------------------------------------------------------------

    [Fact]
    public async Task An_inspector_whose_appointment_expires_cannot_continue_but_their_work_is_kept_for_the_next_inspector()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        var detail = await w.StartAndAnswerAsync(occurrence, w.Inspector, 3);

        await using (var context = w.Host.NewContext())
        {
            var grant = await context.UserRoles.SingleAsync(g => g.UserId == w.Inspector, Ct);
            grant.ValidTo = w.Today.AddDays(-1); // the appointment expired after assignment
            await context.SaveChangesAsync(Ct);
        }

        Assert.Equal("ver.inspector.ineligible", await RuleCodeAsync(w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct))));
        Assert.Equal("ver.inspector.ineligible", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [], null, Ct))));
        Assert.Empty(await w.Query(w.Coordinator, async q => (await q.CandidatesAsync(occurrence, Ct)).Where(c => c.UserId == w.Inspector).ToList()));

        await w.AssignCompatAsync(occurrence, w.Inspector2, "Appointment expired");
        var carried = await w.Detail(w.Inspector2, occurrence);
        Assert.Equal(OccurrenceStatuses.InProgress, carried.Occurrence.StatusCode);
        Assert.Equal(detail.Responses.Count(r => r.ResponseCode is not null), carried.Responses.Count(r => r.ResponseCode is not null)); // nothing lost
        await w.As(w.Inspector2, s => s.SaveObservationAsync(new SaveObservation(null, occurrence, carried.Responses.Single(r => r.ItemNo == 3).Id, null, "Missing authority", VerificationSeverities.Medium, w.Owner, w.Today.AddDays(7), null), Ct));
        await w.As(w.Inspector2, s => s.SubmitAsync(occurrence, Ct));
        Assert.Equal(OccurrenceStatuses.Submitted, (await w.Detail(w.Reviewer, occurrence)).Occurrence.StatusCode);
    }

    [Fact]
    public async Task A_permission_removed_mid_workflow_blocks_the_action_on_the_server()
    {
        using var w = await World.CreateAsync();
        var (occurrence, _) = await w.SubmittedWithOneObservationAsync();
        await using (var context = w.Host.NewContext())
        {
            var grant = await context.UserRoles.SingleAsync(g => g.UserId == w.Reviewer, Ct);
            grant.ValidTo = w.Today.AddDays(-1);
            await context.SaveChangesAsync(Ct);
        }

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Reviewer, s => s.StartReviewAsync(occurrence, Ct)));
        var second = await w.UserAsync("twoic2", "BN_2IC"); // holds the same role, but the report names its own reviewing authority
        Assert.Equal("ver.review.not_assigned", await RuleCodeAsync(w.As(second, s => s.StartReviewAsync(occurrence, Ct))));
        Assert.Equal(OccurrenceStatuses.Submitted, (await w.Detail(w.Coordinator, occurrence)).Occurrence.StatusCode); // nothing was applied
    }

    [Fact]
    public async Task An_unstarted_inspection_can_be_cancelled_by_the_coordinator_but_a_started_one_cannot()
    {
        using var w = await World.CreateAsync();
        var first = await w.OneOccurrenceAsync("VER_ROUTINE_ADMIN");
        await w.As(w.Coordinator, s => s.CancelAsync(first, "Duplicate of a special inspection", Ct));
        Assert.Equal(OccurrenceStatuses.Cancelled, (await w.Detail(w.Coordinator, first)).Occurrence.StatusCode);

        var second = await w.OneOccurrenceAsync("VER_TECHNICAL");
        var armourer = await w.UserAsync("armr", "ARMOURER");
        await w.RecordAsync(VerificationResponsibilities.Inspector, "ARMOURER");
        await w.AssignCompatAsync(second, armourer, null);
        await w.As(armourer, s => s.StartAsync(second, Ct));
        Assert.Equal("ver.cancel.state", await RuleCodeAsync(w.As(w.Coordinator, s => s.CancelAsync(second, "Changed my mind", Ct))));
    }

    // ---- history, templates, constraints, scoping -----------------------------------------------------------------------------------

    [Fact]
    public async Task A_new_template_version_never_alters_the_result_of_an_inspection_already_started()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        var before = await w.StartAndAnswerAsync(occurrence, w.Inspector);
        var firstText = before.Responses.Single(r => r.ItemNo == 1).ItemText;

        await using (var context = w.Host.NewContext())
        {
            var v1 = await context.ChecklistTemplates.SingleAsync(t => t.InspectionTypeId == w.Types["VER_ROUTINE_ADMIN"], Ct);
            var v2 = new ChecklistTemplate { TemplateCode = v1.TemplateCode + "_V2", VersionNo = 2, InspectionTypeId = v1.InspectionTypeId, Name = "Revised", StatusCode = TemplateStatuses.Draft, EffectiveFrom = new DateOnly(2026, 1, 1) };
            context.Add(v2);
            context.Add(new ChecklistItem { TemplateId = v2.Id, ItemNo = 1, ParameterText = "A completely rewritten first item.", CategoryCode = VerificationCategories.Documentation });
            await context.SaveChangesAsync(Ct);
            v1.StatusCode = TemplateStatuses.Retired; // the older version is retired, the newer one published
            await context.SaveChangesAsync(Ct);
            v2.StatusCode = TemplateStatuses.Active;
            await context.SaveChangesAsync(Ct);
        }

        var after = await w.Detail(w.Inspector, occurrence);
        Assert.Equal(firstText, after.Responses.Single(r => r.ItemNo == 1).ItemText);
        Assert.Equal(before.Responses.Count, after.Responses.Count);
        Assert.Equal(1, after.TemplateVersion);

        // while an inspection generated afterwards uses the new version
        w.Host.Clock.UtcNow = w.Host.Clock.UtcNow.AddMonths(1);
        await w.As(w.Coordinator, s => s.GenerateNowAsync(w.Unit, Ct));
        await using var check = w.Host.NewContext();
        var latest = await check.VerificationOccurrences.OrderByDescending(o => o.DueDate).FirstAsync(Ct);
        Assert.Equal(2, (await check.ChecklistTemplates.SingleAsync(t => t.Id == latest.TemplateId, Ct)).VersionNo);
    }

    [Fact]
    public async Task Working_records_are_never_deleted_and_the_history_is_append_only()
    {
        using var w = await World.CreateAsync();
        var (occurrence, _) = await w.SubmittedWithOneObservationAsync();
        await using var context = w.Host.NewContext();

        await Assert.ThrowsAnyAsync<DbUpdateException>(async () =>
        {
            context.VerificationOccurrences.Remove(await context.VerificationOccurrences.SingleAsync(o => o.Id == occurrence, Ct));
            await context.SaveChangesAsync(Ct);
        });
        await using var second = w.Host.NewContext();
        await Assert.ThrowsAnyAsync<DbUpdateException>(async () =>
        {
            second.VerificationObservations.Remove(await second.VerificationObservations.SingleAsync(Ct));
            await second.SaveChangesAsync(Ct);
        });
        await using var third = w.Host.NewContext();
        await Assert.ThrowsAnyAsync<DbUpdateException>(async () =>
        {
            var ev = await third.VerificationEvents.FirstAsync(Ct);
            ev.Detail = "tampered";
            await third.SaveChangesAsync(Ct);
        });
    }

    [Fact]
    public async Task Search_and_reports_are_limited_to_what_the_caller_may_see_and_honour_the_filters()
    {
        using var w = await World.CreateAsync();
        var (occurrence, _) = await w.SubmittedWithOneObservationAsync();
        await w.OneOccurrenceAsync("VER_TECHNICAL");

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Outsider, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "all", null, null, null, null, null, null, null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Outsider, q => q.ReportAsync(new VerReportQuery(w.Unit, null, null, null, null, null, null, false), Ct)));

        // a pure inspector sees only their own assignments, never the coordinator's queue or the register
        var armourer = await w.UserAsync("armr", "ARMOURER");
        Assert.Empty(await w.Query(armourer, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "mine", null, null, null, null, null, null, null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(armourer, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "queue", null, null, null, null, null, null, null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(armourer, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "all", null, null, null, null, null, null, null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(armourer, q => q.DetailAsync(occurrence, Ct))); // someone else's inspection
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(armourer, q => q.ObservationsAsync(new VerObservationQuery(w.Unit, "open", null), Ct)));
        Assert.NotEmpty(await w.Query(w.Reviewer, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "all", null, null, null, null, null, null, null), Ct)));
    }

    [Fact]
    public async Task The_register_report_counts_answers_and_observations_from_the_stored_records()
    {
        using var w = await World.CreateAsync();
        await w.SubmittedWithOneObservationAsync();
        await w.OneOccurrenceAsync("VER_TECHNICAL");

        var all = await w.Query(w.Reviewer, q => q.ReportAsync(new VerReportQuery(w.Unit, null, null, null, null, null, null, false), Ct));
        Assert.Equal(2, all.Count);
        var row = all.Single(r => r.TypeName == "Routine administrative review");
        Assert.Equal((24, 1, 0, 1, 1), (row.Compliant, row.NonCompliant, row.NotApplicable, row.Observations, row.OpenObservations));
        Assert.Equal("kotejco", row.InspectorName);

        var byType = await w.Query(w.Reviewer, q => q.ReportAsync(new VerReportQuery(w.Unit, w.Types["VER_TECHNICAL"], null, null, null, null, null, false), Ct));
        Assert.Equal("Technical inspection", Assert.Single(byType).TypeName);
        var open = await w.Query(w.Reviewer, q => q.ReportAsync(new VerReportQuery(w.Unit, null, null, null, null, null, null, true), Ct));
        Assert.Equal("Routine administrative review", Assert.Single(open).TypeName);
        var byInspector = await w.Query(w.Reviewer, q => q.ReportAsync(new VerReportQuery(w.Unit, null, null, null, null, null, w.Inspector, false), Ct));
        Assert.Single(byInspector);
        var byFrequency = await w.Query(w.Reviewer, q => q.ReportAsync(new VerReportQuery(w.Unit, null, VerificationFrequencies.Daily, null, null, null, null, false), Ct));
        Assert.Empty(byFrequency);
    }

    [Fact]
    public async Task The_overview_counts_each_lifecycle_stage_for_the_coordinator()
    {
        using var w = await World.CreateAsync();
        await w.OneOccurrenceAsync("VER_TECHNICAL"); // awaiting assignment
        await w.SubmittedWithOneObservationAsync(); // awaiting review, one open action

        var overview = await w.Query(w.Coordinator, q => q.OverviewAsync(w.Unit, Ct));

        Assert.Equal(1, overview.AwaitingAssignment);
        Assert.Equal(1, overview.AwaitingReview);
        Assert.Equal(1, overview.OpenObservations);
        Assert.Equal(0, overview.Overdue);
    }

    [Fact]
    public async Task Context_records_state_a_real_limitation_when_a_source_has_nothing_to_show()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync("VER_AMMUNITION");

        var view = await w.Query(w.Coordinator, q => q.ContextAsync(occurrence, Ct));

        var ammunition = view.Sections.Single(s => s.Key == "ammunition");
        Assert.Empty(ammunition.Lines);
        Assert.Contains("No lot-tracked consumable holdings", ammunition.Note, StringComparison.Ordinal);
        Assert.Equal(["holdings", "unserviceable", "repairs", "ammunition", "pending", "previous", "handover", "appointments", "discrepancies"], view.Sections.Select(s => s.Key).ToArray());
    }

    // ---- authority / appointment configuration --------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_an_administrator_with_the_authority_permission_can_record_or_withdraw_authority_and_every_entry_needs_an_order()
    {
        using var w = await World.CreateAsync();
        var role = await w.Host.NewContext().Roles.AsNoTracking().SingleAsync(r => r.RoleCode == "KOTE_JCO", Ct);
        var entry = new RecordAuthority(VerificationResponsibilities.Inspector, null, null, null, role.Id, null, "Order 1/2026", w.Today, null);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Coordinator, s => s.RecordAuthorityAsync(entry, Ct)));    // the coordinator cannot create appointments
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Reviewer, s => s.WithdrawAuthorityAsync(w.InspectorAuthority, "x", Ct)));
        Assert.Equal("validation.required", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.RecordAuthorityAsync(entry with { OrderReference = " " }, Ct))));
        Assert.Equal("ver.authority.holder", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.RecordAuthorityAsync(entry with { RoleId = null }, Ct))));
        Assert.Equal("ver.authority.period", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.RecordAuthorityAsync(entry with { EffectiveTo = w.Today.AddDays(-1) }, Ct))));
        Assert.Equal("ver.authority.responsibility", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.RecordAuthorityAsync(entry with { ResponsibilityCode = "BOSS" }, Ct))));
        Assert.Equal("ver.authority.category", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.RecordAuthorityAsync(entry with { CategoryCode = VerificationCategories.Maintenance }, Ct))));
    }

    [Fact]
    public async Task An_entry_can_be_withdrawn_but_never_deleted_and_the_database_refuses_deletion()
    {
        using var w = await World.CreateAsync();
        await w.As(w.Host.AdminUserId, s => s.WithdrawAuthorityAsync(w.InspectorAuthority, "Order superseded", Ct));
        Assert.Equal("ver.authority.state", await RuleCodeAsync(w.As(w.Host.AdminUserId, s => s.WithdrawAuthorityAsync(w.InspectorAuthority, "again", Ct))));

        var items = await w.Query(w.Coordinator, q => q.AuthoritiesAsync(Ct));
        var withdrawn = items.Single(i => i.Id == w.InspectorAuthority);
        Assert.Equal((VerificationAuthorityStatuses.Withdrawn, false, "Order superseded"), (withdrawn.StatusCode, withdrawn.IsInForce, withdrawn.WithdrawnReason));

        await using var context = w.Host.NewContext();
        var ex = await Assert.ThrowsAnyAsync<DbUpdateException>(async () =>
        {
            context.VerificationAuthorities.Remove(await context.VerificationAuthorities.SingleAsync(a => a.Id == w.InspectorAuthority, Ct));
            await context.SaveChangesAsync(Ct);
        });
        Assert.Contains("cannot be deleted", ex.InnerException?.Message ?? ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Nobody_is_eligible_when_no_reviewer_or_verifier_is_configured_and_the_message_says_how_to_fix_it()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        await using (var context = w.Host.NewContext())
        {
            var reviewers = await context.VerificationAuthorities.Where(a => a.ResponsibilityCode == VerificationResponsibilities.Reviewer || a.ResponsibilityCode == VerificationResponsibilities.Verifier).ToListAsync(Ct);
            foreach (var entry in reviewers)
            {
                entry.StatusCode = VerificationAuthorityStatuses.Withdrawn;
                entry.WithdrawnReason = "test";
            }

            await context.SaveChangesAsync(Ct);
        }

        var review = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct)));
        Assert.Equal("ver.review.authority", review.Code);
        Assert.Contains("Authority & appointments", review.Message, StringComparison.Ordinal);
        Assert.Equal("ver.review.authority", await RuleCodeAsync(w.As(w.Reviewer, s => s.ReturnReportAsync(occurrence, "x", Ct))));
    }

    [Fact]
    public async Task Holding_the_review_permission_is_not_enough_without_a_reviewing_authority_entry()
    {
        using var w = await World.CreateAsync();
        var (occurrence, _) = await w.SubmittedWithOneObservationAsync();
        var boardOfficer = await w.UserAsync("board", "BOARD_OFFICER"); // has ver.review, but no REVIEWER entry names that role in this fixture
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.As(boardOfficer, s => s.AcceptReportAsync(occurrence, null, Ct)));
        Assert.Equal("ver.review.not_assigned", refused.Code); // the report names its reviewing authority
        Assert.Contains("different reviewing authority", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_inspector_loses_eligibility_when_the_authority_expires_after_assignment_but_saved_work_is_kept()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        await w.AssignCompatAsync(occurrence, w.Inspector, null);
        await w.As(w.Inspector, s => s.StartAsync(occurrence, Ct));
        var detail = await w.Detail(w.Inspector, occurrence);
        var own = detail.Responses.First(r => r.CategoryCode != VerificationCategories.Documentation);
        await w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(own.Id, VerificationResponses.Compliant, null)], null, Ct));

        await w.As(w.Host.AdminUserId, s => s.WithdrawAuthorityAsync(w.InspectorAuthority, "Appointment ended", Ct));

        Assert.Equal("ver.inspector.ineligible", await RuleCodeAsync(w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct))));
        Assert.Equal("ver.inspector.ineligible", await RuleCodeAsync(w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [], null, Ct))));
        var kept = await w.Detail(w.Coordinator, occurrence);
        Assert.Equal(VerificationResponses.Compliant, kept.Responses.Single(r => r.Id == own.Id).ResponseCode); // nothing was lost

        // the coordinator can only reassign to someone who still holds a valid entry
        await w.RecordAsync(VerificationResponsibilities.Inspector, "KOTE_JCO");
        await w.AssignCompatAsync(occurrence, w.Inspector2, "Authority renewed under a new order");
        Assert.Equal(w.Inspector2, (await w.Detail(w.Coordinator, occurrence)).Occurrence.AssignedInspectorUserId);
    }

    [Fact]
    public async Task An_entry_scoped_to_one_type_or_a_future_start_does_not_authorise_other_types_or_today()
    {
        using var w = await World.CreateAsync();
        var onlyCommand = await w.UserAsync("cmdinsp", "BN_2IC");
        await w.RecordAsync(VerificationResponsibilities.Inspector, "BN_2IC", typeId: w.Types["VER_COMMAND"]);
        var routine = await w.OneOccurrenceAsync("VER_ROUTINE_ADMIN");
        Assert.Equal("ver.assign.ineligible", await RuleCodeAsync(w.AssignCompatAsync(routine, onlyCommand, null)));

        var future = await w.UserAsync("future", "BN_CO");
        await using (var context = w.Host.NewContext())
        {
            foreach (var entry in await context.VerificationAuthorities.Where(a => a.ResponsibilityCode == VerificationResponsibilities.Inspector).ToListAsync(Ct))
            {
                entry.StatusCode = VerificationAuthorityStatuses.Withdrawn;
                entry.WithdrawnReason = "test";
            }

            await context.SaveChangesAsync(Ct);
        }

        await w.RecordAsync(VerificationResponsibilities.Inspector, "BN_CO", from: w.Today.AddDays(30));
        Assert.Equal("ver.assign.ineligible", await RuleCodeAsync(w.AssignCompatAsync(routine, future, null)));
        Assert.Empty(await w.Query(w.Coordinator, q => q.CandidatesAsync(routine, Ct)));
    }

    [Fact]
    public async Task The_authority_each_person_acted_under_is_frozen_in_the_record_and_later_changes_do_not_rewrite_it()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Corrected", "Order 9/26", Ct));
        await w.As(w.Reviewer, s => s.VerifyClosureAsync(observation, "ok", Ct)); // verifier here is a different person than the owner
        await w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct));

        await w.As(w.Host.AdminUserId, s => s.WithdrawAuthorityAsync(w.InspectorAuthority, "Order changed later", Ct));

        await using var context = w.Host.NewContext();
        var stored = await context.VerificationOccurrences.SingleAsync(Ct);
        Assert.Contains("TEST-ORDER/2026", stored.InspectorAuthorityRef, StringComparison.Ordinal);
        Assert.Contains("TEST-ORDER/2026", stored.ReviewerAuthorityRef, StringComparison.Ordinal);
        var action = await context.VerificationObservations.SingleAsync(Ct);
        Assert.Contains("TEST-ORDER/2026", action.OwnerAuthorityRef, StringComparison.Ordinal);
        Assert.Contains("TEST-ORDER/2026", action.VerifierAuthorityRef, StringComparison.Ordinal);
        Assert.Equal(OccurrenceStatuses.Closed, stored.StatusCode); // history stays valid after the entry was withdrawn
    }

    [Fact]
    public async Task An_action_owner_needs_the_my_actions_permission_and_an_owner_entry_for_the_category()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        var detail = await w.StartAndAnswerAsync(occurrence, w.Inspector, 3);
        var item = detail.Responses.Single(r => r.ItemNo == 3);
        var soldier = await w.UserAsync("jawan", "SOLDIER"); // no ver.action.own
        Assert.Equal("ver.owner.permission", await RuleCodeAsync(w.ObserveAsync(occurrence, w.Inspector, item, soldier, w.Today.AddDays(5))));

        // KOTE_NCO has My Actions but no owner entry names that role: fail closed with the instruction to configure it
        var nco = await w.UserAsync("nco", "KOTE_NCO");
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => w.ObserveAsync(occurrence, w.Inspector, item, nco, w.Today.AddDays(5)));
        Assert.Equal("ver.owner.authority", refused.Code);

        // a category-specific entry authorises that category only
        await w.RecordAsync(VerificationResponsibilities.ActionOwner, "KOTE_NCO", category: item.CategoryCode);
        await w.ObserveAsync(occurrence, w.Inspector, item, nco, w.Today.AddDays(5));
        var other = detail.Responses.First(r => r.CategoryCode != item.CategoryCode);
        await w.As(w.Inspector, s => s.SaveResponsesAsync(occurrence, [new ResponseInput(other.Id, VerificationResponses.NonCompliant, "x")], null, Ct));
        Assert.Equal("ver.owner.authority", await RuleCodeAsync(w.ObserveAsync(occurrence, w.Inspector, other, nco, w.Today.AddDays(5))));
    }

    [Fact]
    public async Task The_action_owner_sees_and_changes_only_their_own_actions_and_records_progress_in_the_history()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        var stranger = await w.UserAsync("stranger", "STOREMAN");
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct)); // corrective actions start once the report is accepted

        var mine = await w.Query(w.Owner, q => q.ObservationsAsync(new VerObservationQuery(null, "mine", null), Ct));
        Assert.Equal(observation, Assert.Single(mine).Id);
        Assert.Empty(await w.Query(stranger, q => q.ObservationsAsync(new VerObservationQuery(null, "mine", null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(stranger, q => q.ObservationHistoryAsync(observation, Ct)));
        Assert.Equal("ver.action.not_owner", await RuleCodeAsync(w.As(stranger, s => s.RecordProgressAsync(observation, "x", Ct))));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Detail(w.Owner, occurrence)); // the owner has no general inspection access

        await w.As(w.Owner, s => s.RecordProgressAsync(observation, "Registers re-written; awaiting countersignature", Ct));
        await w.As(w.Owner, s => s.RecordProgressAsync(observation, "Countersigned", Ct));
        var history = await w.Query(w.Owner, q => q.ObservationHistoryAsync(observation, Ct));
        Assert.Equal(2, history.Count(e => e.ActionCode == "PROGRESS_UPDATED"));
        Assert.Equal("Countersigned", history.Last(e => e.ActionCode == "PROGRESS_UPDATED").Detail);
        Assert.Equal("validation.required", await RuleCodeAsync(w.As(w.Owner, s => s.RecordProgressAsync(observation, " ", Ct))));
    }

    [Fact]
    public async Task Verification_needs_the_verify_permission_a_verifier_entry_and_independence()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Corrected", "Order 9/26", Ct));

        var adjutant = await w.UserAsync("adjt", "BN_ADJUTANT"); // has neither ver.verify nor a verifier entry
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(adjutant, s => s.VerifyClosureAsync(observation, null, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Owner, s => s.VerifyClosureAsync(observation, null, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Inspector, s => s.VerifyClosureAsync(observation, null, Ct)));

        var board = await w.UserAsync("board", "BOARD_OFFICER"); // has ver.verify but is not designated as verifier
        Assert.Equal("ver.verify.authority", await RuleCodeAsync(w.As(board, s => s.VerifyClosureAsync(observation, null, Ct))));
        await w.RecordAsync(VerificationResponsibilities.Verifier, "BOARD_OFFICER");
        await w.As(board, s => s.ReturnActionAsync(observation, "Evidence does not show the register was corrected", Ct));
        Assert.Equal(VerificationObservationStatuses.InProgress, (await w.Detail(w.Reviewer, occurrence)).Observations.Single().StatusCode);
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Register corrected and countersigned", "Order 9/26 (copy)", Ct));
        await w.As(board, s => s.VerifyClosureAsync(observation, "Verified against the register", Ct));
        await w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct));
        var history = (await w.Detail(w.Reviewer, occurrence)).History.Where(e => e.EntityKind == "OBSERVATION").Select(e => e.ActionCode).ToList();
        Assert.Equal(["RECORDED", "ASSIGNED", "CLOSURE_SUBMITTED", "CLOSURE_RETURNED", "CLOSURE_SUBMITTED", "CLOSED"], history);
    }

    [Fact]
    public async Task An_inspection_cannot_close_while_an_action_is_open_or_before_it_was_reviewed()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        Assert.Equal("ver.close.state", await RuleCodeAsync(w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct)))); // submitted but not yet accepted
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        Assert.Equal("ver.close.open_actions", await RuleCodeAsync(w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct))));
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Corrected", "Order 9/26", Ct));
        Assert.Equal("ver.close.open_actions", await RuleCodeAsync(w.As(w.Inspector, s => s.CloseAsync(occurrence, true, null, Ct)))); // awaiting verification still counts as open
    }

    [Fact]
    public async Task Submitting_twice_is_refused_and_does_not_duplicate_history()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        Assert.Equal("ver.submit.state", await RuleCodeAsync(w.As(w.Inspector, s => s.SubmitAsync(occurrence, Ct))));
        Assert.Single(await w.EventsAsync(occurrence), e => e.ActionCode == "SUBMITTED" && e.EntityKind == VerificationEntityKinds.Occurrence);

        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Corrected", "Order 9/26", Ct));
        Assert.Equal("ver.observation.state", await RuleCodeAsync(w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Corrected again", "Order 9/27", Ct))));
        Assert.Single(await w.EventsAsync(occurrence), e => e.ActionCode == "CLOSURE_SUBMITTED");
    }

    [Fact]
    public async Task Evidence_is_kept_when_an_action_is_returned_and_every_submission_stays_in_the_history()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();
        await w.As(w.Reviewer, s => s.AcceptReportAsync(occurrence, null, Ct));
        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Corrected", "Order 9/26", Ct));
        await w.As(w.Reviewer, s => s.ReturnActionAsync(observation, "Annexure missing", Ct));

        var returned = Assert.Single(await w.Query(w.Owner, q => q.ObservationsAsync(new VerObservationQuery(null, "mine", null), Ct)));
        Assert.Equal("Order 9/26", returned.ClosureEvidenceReference); // the returned action still carries what was submitted

        await w.As(w.Owner, s => s.SubmitClosureAsync(observation, "Annexure added", "Order 9/26 + Annexure A", Ct));
        var history = await w.Query(w.Owner, q => q.ObservationHistoryAsync(observation, Ct));
        var submissions = history.Where(e => e.ActionCode == "CLOSURE_SUBMITTED").Select(e => e.Detail).ToList();
        Assert.Equal(2, submissions.Count);
        Assert.Contains("Evidence: Order 9/26", submissions[0]);
        Assert.DoesNotContain("replaces", submissions[0]);
        Assert.Contains("Evidence: Order 9/26 + Annexure A (replaces: Order 9/26)", submissions[1]);
    }

    [Fact]
    public async Task A_pure_action_owner_is_refused_every_unit_level_read_and_every_assignment_on_the_server()
    {
        using var w = await World.CreateAsync();
        var (occurrence, observation) = await w.SubmittedWithOneObservationAsync();

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.SchedulesAsync(w.Unit, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.ExceptionsAsync(w.Unit, true, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.OverviewAsync(w.Unit, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.PeopleAsync(w.Unit, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.AppointmentsAsync(w.Unit, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.OccurrencesAsync(new VerOccurrenceQuery(w.Unit, "all", null, null, null, null, null, null, null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.ObservationsAsync(new VerObservationQuery(w.Unit, "open", null), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Detail(w.Owner, occurrence));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Owner, s => s.AssignOwnerAsync(observation, w.Owner, new DateOnly(2027, 3, 1), Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.As(w.Owner, s => s.GenerateNowAsync(w.Unit, Ct)));
    }

    [Fact]
    public async Task The_generate_form_lists_the_same_eligible_inspectors_as_the_assignment_and_only_to_the_coordinator()
    {
        using var w = await World.CreateAsync();
        var occurrence = await w.OneOccurrenceAsync();
        var detail = await w.Detail(w.Coordinator, occurrence);
        var type = detail.Occurrence.InspectionTypeId;

        var beforeAny = await w.Query(w.Coordinator, q => q.InspectorCandidatesAsync(type, w.Unit, Ct));
        var forOccurrence = await w.Query(w.Coordinator, q => q.CandidatesAsync(occurrence, Ct));
        Assert.Equal(forOccurrence.Select(c => c.UserId).Order(), beforeAny.Select(c => c.UserId).Order()); // one rule, two entry points
        Assert.Equal(["kotejco", "kotejco2"], beforeAny.Select(c => c.Username).Order().ToArray());
        Assert.DoesNotContain(beforeAny, c => c.UserId == w.Reviewer || c.UserId == w.Outsider);

        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Inspector, q => q.InspectorCandidatesAsync(type, w.Unit, Ct)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.InspectorCandidatesAsync(type, w.Unit, Ct)));
    }

    [Fact]
    public async Task The_coordinator_can_list_appointments_to_name_a_standing_appointment_but_an_owner_cannot()
    {
        using var w = await World.CreateAsync();
        var (appointment, _, _) = await ArmourerAsync(w);

        Assert.Contains(await w.Query(w.Coordinator, q => q.AppointmentsAsync(w.Unit, Ct)), a => a.Id == appointment && a.Title == "Armourer");
        Assert.Contains(await w.Query(w.Host.AdminUserId, q => q.AppointmentsAsync(w.Unit, Ct)), a => a.Id == appointment);
        await Assert.ThrowsAsync<AccessDeniedException>(() => w.Query(w.Owner, q => q.AppointmentsAsync(w.Unit, Ct)));
    }
}
