using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Administration;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Personnel;

namespace Inventory.Application.Modules.Personnel;

/// <summary>
/// Use cases of the Personnel module. Records are maintained by authorized operators only;
/// there is no self-registration or self-service (CR-06). History is kept by ending rows
/// (<c>to_date</c>, <c>cleared_at</c>), never by deleting them.
/// </summary>
public sealed class PersonnelService(
    IPersonnelData data,
    IOrganizationData organization,
    IAdministrationReader administration,
    IAccessControl access,
    IClock clock,
    IUnitOfWork unitOfWork)
{
    public async Task<Guid> RegisterPersonAsync(RegisterPerson command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandInstallationWideAsync(PermissionCatalog.PersonnelManage, cancellationToken).ConfigureAwait(false);

        var number = Guard.Required(command.PersonnelNumber, "Personnel number");
        Guard.Rule(!await data.PersonnelNumberExistsAsync(number, cancellationToken).ConfigureAwait(false),
            "per.person.duplicate_number", $"Personnel number '{number}' is already registered.");
        await RequireLookupAsync(command.RankValueId, LookupLists.Rank, cancellationToken).ConfigureAwait(false);
        await RequireLookupAsync(command.CategoryValueId, LookupLists.PersonnelCategory, cancellationToken).ConfigureAwait(false);

        var person = new Person
        {
            PersonnelNumber = number,
            FullName = Guard.Required(command.FullName, "Full name"),
            FullNameLocal = Guard.Optional(command.FullNameLocal),
            RankValueId = command.RankValueId,
            CategoryValueId = command.CategoryValueId,
            Remarks = Guard.Optional(command.Remarks),
        };
        data.Add(person);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return person.Id;
    }

    public async Task SetPersonStatusAsync(Guid personId, string statusCode, CancellationToken cancellationToken)
    {
        var person = Guard.Found(await data.FindPersonAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
        await DemandForPersonAsync(personId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(PersonStatuses.All.Contains(statusCode), "per.person.status", $"Unknown status '{statusCode}'.");

        person.StatusCode = statusCode;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Records a posting or attachment. A person can have only one open <c>POSTED</c> posting;
    /// the previous one must be ended first. Attachments may overlap.
    /// </summary>
    public async Task<Guid> StartPostingAsync(StartPosting command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandAsync(PermissionCatalog.PersonnelManage, command.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Found(await data.FindPersonAsync(command.PersonId, cancellationToken).ConfigureAwait(false), "Person", command.PersonId);
        var unit = Guard.Found(await organization.FindUnitAsync(command.UnitId, cancellationToken).ConfigureAwait(false), "Unit", command.UnitId);
        Guard.Rule(unit.IsActive, "org.unit.inactive", $"Unit '{unit.UnitCode}' is not active.");
        Guard.Rule(PostingTypes.All.Contains(command.PostingTypeCode), "per.posting.type", $"Unknown posting type '{command.PostingTypeCode}'.");
        if (command.PostingTypeCode == PostingTypes.Posted)
        {
            Guard.Rule(await data.GetCurrentUnitIdAsync(command.PersonId, cancellationToken).ConfigureAwait(false) is null,
                "per.posting.open_exists", "The person already has an open posting. End it before recording a new one.");
        }

        var posting = new Posting
        {
            PersonId = command.PersonId,
            UnitId = command.UnitId,
            PostingTypeCode = command.PostingTypeCode,
            FromDate = command.FromDate,
            Remarks = Guard.Optional(command.Remarks),
        };
        data.Add(posting);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return posting.Id;
    }

    public async Task EndPostingAsync(Guid postingId, DateOnly toDate, CancellationToken cancellationToken)
    {
        var posting = Guard.Found(await data.FindPostingAsync(postingId, cancellationToken).ConfigureAwait(false), "Posting", postingId);
        await access.DemandAsync(PermissionCatalog.PersonnelManage, posting.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(posting.ToDate is null, "per.posting.already_ended", "The posting has already ended.");
        Guard.Period(posting.FromDate, toDate, "Posting");

        posting.ToDate = toDate;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Records who holds an appointment. Only one open substantive (non-acting) holder per appointment.</summary>
    public async Task<Guid> AssignAppointmentHolderAsync(AssignAppointmentHolder command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var appointment = Guard.Found(await organization.FindAppointmentAsync(command.AppointmentId, cancellationToken).ConfigureAwait(false), "Appointment", command.AppointmentId);
        await access.DemandAsync(PermissionCatalog.PersonnelManage, appointment.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(appointment.IsActive, "org.appointment.inactive", $"Appointment '{appointment.AppointmentCode}' is not active.");
        Guard.Found(await data.FindPersonAsync(command.PersonId, cancellationToken).ConfigureAwait(false), "Person", command.PersonId);
        if (!command.IsActing)
        {
            Guard.Rule(!await data.HasOpenSubstantiveHolderAsync(command.AppointmentId, cancellationToken).ConfigureAwait(false),
                "per.appointment.holder_exists", "The appointment already has a substantive holder. End that holding first.");
        }

        var holding = new AppointmentHolding
        {
            AppointmentId = command.AppointmentId,
            PersonId = command.PersonId,
            FromDate = command.FromDate,
            IsActing = command.IsActing,
        };
        data.Add(holding);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return holding.Id;
    }

    public async Task EndAppointmentHoldingAsync(Guid holdingId, DateOnly toDate, CancellationToken cancellationToken)
    {
        var holding = Guard.Found(await data.FindAppointmentHoldingAsync(holdingId, cancellationToken).ConfigureAwait(false), "Appointment holding", holdingId);
        var appointment = Guard.Found(await organization.FindAppointmentAsync(holding.AppointmentId, cancellationToken).ConfigureAwait(false), "Appointment", holding.AppointmentId);
        await access.DemandAsync(PermissionCatalog.PersonnelManage, appointment.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(holding.ToDate is null, "per.appointment.already_ended", "The appointment holding has already ended.");
        Guard.Period(holding.FromDate, toDate, "Appointment holding");

        holding.ToDate = toDate;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Guid> CreateTeamAsync(CreateTeam command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await access.DemandAsync(PermissionCatalog.PersonnelManage, command.UnitId, cancellationToken).ConfigureAwait(false);
        var unit = Guard.Found(await organization.FindUnitAsync(command.UnitId, cancellationToken).ConfigureAwait(false), "Unit", command.UnitId);
        Guard.Rule(unit.IsActive, "org.unit.inactive", $"Unit '{unit.UnitCode}' is not active.");
        if (command.LeaderPersonId is { } leaderId)
        {
            Guard.Found(await data.FindPersonAsync(leaderId, cancellationToken).ConfigureAwait(false), "Person", leaderId);
        }

        var code = Guard.Required(command.TeamCode, "Team code");
        Guard.Rule(!await data.TeamCodeExistsAsync(command.UnitId, code, cancellationToken).ConfigureAwait(false),
            "per.team.duplicate_code", $"Team code '{code}' is already used in this unit.");

        var team = new Team { UnitId = command.UnitId, TeamCode = code, Name = Guard.Required(command.Name, "Name"), LeaderPersonId = command.LeaderPersonId };
        data.Add(team);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return team.Id;
    }

    public async Task<Guid> AddTeamMemberAsync(Guid teamId, Guid personId, DateOnly fromDate, CancellationToken cancellationToken)
    {
        var team = Guard.Found(await data.FindTeamAsync(teamId, cancellationToken).ConfigureAwait(false), "Team", teamId);
        await access.DemandAsync(PermissionCatalog.PersonnelManage, team.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(team.IsActive, "per.team.inactive", $"Team '{team.TeamCode}' is not active.");
        Guard.Found(await data.FindPersonAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
        Guard.Rule(!await data.HasOpenTeamMembershipAsync(teamId, personId, cancellationToken).ConfigureAwait(false),
            "per.team.already_member", "The person is already a member of this team.");

        var member = new TeamMember { TeamId = teamId, PersonId = personId, FromDate = fromDate };
        data.Add(member);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return member.Id;
    }

    public async Task EndTeamMembershipAsync(Guid teamMemberId, DateOnly toDate, CancellationToken cancellationToken)
    {
        var member = Guard.Found(await data.FindTeamMemberAsync(teamMemberId, cancellationToken).ConfigureAwait(false), "Team member", teamMemberId);
        var team = Guard.Found(await data.FindTeamAsync(member.TeamId, cancellationToken).ConfigureAwait(false), "Team", member.TeamId);
        await access.DemandAsync(PermissionCatalog.PersonnelManage, team.UnitId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(member.ToDate is null, "per.team.membership_ended", "The membership has already ended.");
        Guard.Period(member.FromDate, toDate, "Team membership");

        member.ToDate = toDate;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Raises an administrative flag. A flag records an issue; it does not decide responsibility.</summary>
    public async Task<Guid> RaiseFlagAsync(RaiseFlag command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        Guard.Found(await data.FindPersonAsync(command.PersonId, cancellationToken).ConfigureAwait(false), "Person", command.PersonId);
        await DemandForPersonAsync(command.PersonId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(await administration.IsActiveLookupValueAsync(command.FlagTypeValueId, LookupLists.FlagType, cancellationToken).ConfigureAwait(false),
            "per.flag.type", "The flag type is not an active value of the FLAG_TYPE list.");

        var flag = new PersonnelFlag
        {
            PersonId = command.PersonId,
            FlagTypeValueId = command.FlagTypeValueId,
            Reason = Guard.Required(command.Reason, "Reason"),
            RaisedAt = clock.UtcNow,
        };
        data.Add(flag);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return flag.Id;
    }

    public async Task ClearFlagAsync(Guid flagId, string clearanceRemarks, CancellationToken cancellationToken)
    {
        var flag = Guard.Found(await data.FindFlagAsync(flagId, cancellationToken).ConfigureAwait(false), "Flag", flagId);
        await DemandForPersonAsync(flag.PersonId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(flag.ClearedAt is null, "per.flag.already_cleared", "The flag has already been cleared.");

        flag.ClearanceRemarks = Guard.Required(clearanceRemarks, "Clearance remarks");
        flag.ClearedAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Scope of a person-level change: the person's current unit, or installation-wide when not posted.</summary>
    private async Task DemandForPersonAsync(Guid personId, CancellationToken cancellationToken)
    {
        var unitId = await data.GetCurrentUnitIdAsync(personId, cancellationToken).ConfigureAwait(false);
        if (unitId is { } scope)
        {
            await access.DemandAsync(PermissionCatalog.PersonnelManage, scope, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await access.DemandInstallationWideAsync(PermissionCatalog.PersonnelManage, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RequireLookupAsync(Guid? valueId, string listCode, CancellationToken cancellationToken)
    {
        if (valueId is { } id)
        {
            Guard.Rule(await administration.IsActiveLookupValueAsync(id, listCode, cancellationToken).ConfigureAwait(false),
                "adm.lookup.invalid", $"The value is not an active value of the {listCode} list.");
        }
    }
}
