using Inventory.Application.Common.Errors;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;

namespace Inventory.IntegrationTests.Application;

/// <summary>Personnel use cases: registration, postings, appointment holders, teams and flags.</summary>
public sealed class PersonnelServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Day(int day) => new(2026, 1, day);

    [Fact]
    public async Task Person_is_registered_with_validated_lookups_and_a_unique_number()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;

        var id = await host.RunAsync<PersonnelService, Guid>(s =>
            s.RegisterPersonAsync(new RegisterPerson("P-100", "New Person", "नया", w.Rank.Id, w.Category.Id, null), Ct));
        await using (var read = host.NewContext())
        {
            var person = await read.Persons.SingleAsync(p => p.Id == id, Ct);
            Assert.Equal(PersonStatuses.Active, person.StatusCode);
            Assert.Equal(w.Rank.Id, person.RankValueId);
        }

        var duplicate = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService, Guid>(s =>
            s.RegisterPersonAsync(new RegisterPerson("p-100", "Other", null, null, null, null), Ct)));
        var wrongList = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService, Guid>(s =>
            s.RegisterPersonAsync(new RegisterPerson("P-101", "Other", null, w.FlagType.Id, null, null), Ct)));
        Assert.Equal("per.person.duplicate_number", duplicate.Code);
        Assert.Equal("adm.lookup.invalid", wrongList.Code);
    }

    [Fact]
    public async Task Only_one_open_posting_is_allowed_and_ending_it_allows_the_next()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var first = await host.RunAsync<PersonnelService, Guid>(s =>
            s.StartPostingAsync(new StartPosting(w.Rifleman.Id, w.AlphaCompany.Id, PostingTypes.Posted, Day(1), null), Ct));
        await host.RunAsync<PersonnelService, Guid>(s =>
            s.StartPostingAsync(new StartPosting(w.Rifleman.Id, w.BravoCompany.Id, PostingTypes.Attached, Day(2), "Course"), Ct));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService, Guid>(s =>
            s.StartPostingAsync(new StartPosting(w.Rifleman.Id, w.BravoCompany.Id, PostingTypes.Posted, Day(5), null), Ct)));
        Assert.Equal("per.posting.open_exists", ex.Code);

        var early = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService>(s => s.EndPostingAsync(first, Day(1).AddDays(-1), Ct)));
        Assert.Equal("validation.period", early.Code);

        await host.RunAsync<PersonnelService>(s => s.EndPostingAsync(first, Day(4), Ct));
        await host.RunAsync<PersonnelService, Guid>(s =>
            s.StartPostingAsync(new StartPosting(w.Rifleman.Id, w.BravoCompany.Id, PostingTypes.Posted, Day(5), null), Ct));

        await using var read = host.NewContext();
        Assert.Equal(3, await read.Postings.CountAsync(p => p.PersonId == w.Rifleman.Id, Ct));
    }

    [Fact]
    public async Task Appointment_has_one_substantive_holder_and_may_have_an_acting_holder()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var substantive = await host.RunAsync<PersonnelService, Guid>(s =>
            s.AssignAppointmentHolderAsync(new AssignAppointmentHolder(w.Quartermaster.Id, w.Rifleman.Id, Day(1), IsActing: false), Ct));
        await host.RunAsync<PersonnelService, Guid>(s =>
            s.AssignAppointmentHolderAsync(new AssignAppointmentHolder(w.Quartermaster.Id, w.Signaller.Id, Day(3), IsActing: true), Ct));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService, Guid>(s =>
            s.AssignAppointmentHolderAsync(new AssignAppointmentHolder(w.Quartermaster.Id, w.Signaller.Id, Day(4), IsActing: false), Ct)));
        Assert.Equal("per.appointment.holder_exists", ex.Code);

        await host.RunAsync<PersonnelService>(s => s.EndAppointmentHoldingAsync(substantive, Day(9), Ct));
        await host.RunAsync<PersonnelService, Guid>(s =>
            s.AssignAppointmentHolderAsync(new AssignAppointmentHolder(w.Quartermaster.Id, w.Signaller.Id, Day(10), IsActing: false), Ct));
    }

    [Fact]
    public async Task Flag_is_raised_with_the_clock_time_and_cleared_only_with_remarks_once()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var flagId = await host.RunAsync<PersonnelService, Guid>(s => s.RaiseFlagAsync(new RaiseFlag(w.Rifleman.Id, w.FlagType.Id, "Items not returned"), Ct));

        var noRemarks = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService>(s => s.ClearFlagAsync(flagId, " ", Ct)));
        Assert.Equal("validation.required", noRemarks.Code);

        host.Clock.UtcNow = host.Clock.UtcNow.AddHours(5);
        await host.RunAsync<PersonnelService>(s => s.ClearFlagAsync(flagId, "Items returned", Ct));
        var again = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService>(s => s.ClearFlagAsync(flagId, "Again", Ct)));
        Assert.Equal("per.flag.already_cleared", again.Code);

        await using var read = host.NewContext();
        var flag = await read.PersonnelFlags.SingleAsync(Ct);
        Assert.Equal(new DateTime(2026, 1, 15, 6, 0, 0, DateTimeKind.Utc), flag.RaisedAt);
        Assert.Equal(flag.RaisedAt.AddHours(5), flag.ClearedAt);
        Assert.Equal("Items returned", flag.ClearanceRemarks);
    }

    [Fact]
    public async Task Flag_type_must_come_from_the_flag_type_list()
    {
        using var host = await ServiceTestHost.CreateAsync();

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService, Guid>(s =>
            s.RaiseFlagAsync(new RaiseFlag(host.World.Rifleman.Id, host.World.Rank.Id, "Reason"), Ct)));

        Assert.Equal("per.flag.type", ex.Code);
    }

    [Fact]
    public async Task Team_members_are_dated_and_cannot_be_added_twice_while_open()
    {
        using var host = await ServiceTestHost.CreateAsync();
        var w = host.World;
        var teamId = await host.RunAsync<PersonnelService, Guid>(s => s.CreateTeamAsync(new CreateTeam(w.AlphaCompany.Id, "T1", "Any team name", w.Rifleman.Id), Ct));
        var membership = await host.RunAsync<PersonnelService, Guid>(s => s.AddTeamMemberAsync(teamId, w.Signaller.Id, Day(1), Ct));

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => host.RunAsync<PersonnelService, Guid>(s => s.AddTeamMemberAsync(teamId, w.Signaller.Id, Day(2), Ct)));
        Assert.Equal("per.team.already_member", ex.Code);

        await host.RunAsync<PersonnelService>(s => s.EndTeamMembershipAsync(membership, Day(5), Ct));
        await host.RunAsync<PersonnelService, Guid>(s => s.AddTeamMemberAsync(teamId, w.Signaller.Id, Day(6), Ct));
    }
}
