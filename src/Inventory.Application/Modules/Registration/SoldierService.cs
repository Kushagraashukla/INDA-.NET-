using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Approvals;
using Inventory.Application.Modules.Organization;
using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Approvals;
using Inventory.Domain.Modules.Personnel;

namespace Inventory.Application.Modules.Registration;

public sealed record CreateSoldier(
    Guid UnitId, string PersonnelNumber, string FullName, string? FullNameLocal = null, Guid? RankValueId = null, Guid? CategoryValueId = null, string? Remarks = null);

public sealed record UpdateSoldier(string FullName, string? FullNameLocal = null, Guid? RankValueId = null, Guid? CategoryValueId = null, string? Remarks = null);

public sealed record SoldierCreated(Guid PersonId, Guid? ApprovalRequestId);

/// <summary>
/// Soldier records: registration into a unit with verification through the configured chain
/// (approval rule <c>PER.REGISTRATION</c>, pending unit confirmation), permitted edits and transfers.
/// A record whose registration is waiting or rejected is not yet on strength and cannot be issued to.
/// Nothing is deleted; leaving service is the INACTIVE status. Sits above Personnel and Approvals.
/// </summary>
public sealed class SoldierService(
    IPersonnelData data,
    IOrganizationData organization,
    PersonnelService personnel,
    ApprovalService approvals,
    IAccessControl access,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public Task<SoldierCreated> CreateAsync(CreateSoldier command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                await access.DemandAsync(PermissionCatalog.PersonnelManage, command.UnitId, ct).ConfigureAwait(false);
                var maker = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                var unit = Guard.Found(await organization.FindUnitAsync(command.UnitId, ct).ConfigureAwait(false), "Unit", command.UnitId);
                Guard.Rule(unit.IsActive, "org.unit.inactive", $"Unit '{unit.UnitCode}' is not active.");
                var number = Guard.Required(command.PersonnelNumber, "Personnel number");
                Guard.Rule(!await data.PersonnelNumberExistsAsync(number, ct).ConfigureAwait(false), "per.person.duplicate_number", $"Personnel number '{number}' is already registered.");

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
                var today = DateOnly.FromDateTime(clock.UtcNow);
                data.Add(new Posting { PersonId = person.Id, UnitId = unit.Id, PostingTypeCode = PostingTypes.Posted, FromDate = today });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                var request = await RequestAsync(person, unit.Id, maker, ct).ConfigureAwait(false);
                return new SoldierCreated(person.Id, request);
            },
            cancellationToken);
    }

    /// <summary>Sends a rejected registration for verification again (after correcting the record).</summary>
    public Task<Guid?> ResubmitAsync(Guid personId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (person, unitId) = await FindForChangeAsync(personId, ct).ConfigureAwait(false);
                Guard.Rule(await data.GetRegistrationStatusAsync(personId, ct).ConfigureAwait(false) == ApprovalRequestStatuses.Rejected,
                    "per.registration.not_rejected", "Only a rejected registration can be sent again.");
                var maker = await access.GetActiveUserIdAsync(ct).ConfigureAwait(false);
                return await RequestAsync(person, unitId, maker, ct).ConfigureAwait(false);
            },
            cancellationToken);

    public async Task UpdateAsync(Guid personId, UpdateSoldier command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (person, _) = await FindForChangeAsync(personId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(await data.GetRegistrationStatusAsync(personId, cancellationToken).ConfigureAwait(false) != ApprovalRequestStatuses.Pending,
            "per.registration.pending", "The record is waiting for verification and cannot be changed now.");
        person.FullName = Guard.Required(command.FullName, "Full name");
        person.FullNameLocal = Guard.Optional(command.FullNameLocal);
        person.RankValueId = command.RankValueId;
        person.CategoryValueId = command.CategoryValueId;
        person.Remarks = Guard.Optional(command.Remarks);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Moves a verified soldier to another unit; needs personnel rights on both units. The earlier posting is ended, not removed.</summary>
    public Task TransferAsync(Guid personId, Guid toUnitId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var (_, fromUnitId) = await FindForChangeAsync(personId, ct).ConfigureAwait(false);
                await access.DemandAsync(PermissionCatalog.PersonnelManage, toUnitId, ct).ConfigureAwait(false);
                Guard.Rule(fromUnitId != toUnitId, "per.transfer.same_unit", "The soldier is already in that unit.");
                Guard.Rule(await data.GetRegistrationStatusAsync(personId, ct).ConfigureAwait(false) is not (ApprovalRequestStatuses.Pending or ApprovalRequestStatuses.Rejected),
                    "per.registration.pending", "Only a verified record can be transferred.");
                var today = DateOnly.FromDateTime(clock.UtcNow);
                var open = await data.GetOpenPostingAsync(personId, ct).ConfigureAwait(false);
                await personnel.EndPostingAsync(open!.Id, open.FromDate > today ? open.FromDate : today, ct).ConfigureAwait(false);
                await personnel.StartPostingAsync(new StartPosting(personId, toUnitId, PostingTypes.Posted, today, null), ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    private async Task<(Person Person, Guid UnitId)> FindForChangeAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = Guard.Found(await data.FindPersonAsync(personId, cancellationToken).ConfigureAwait(false), "Person", personId);
        var unitId = await data.GetCurrentUnitIdAsync(personId, cancellationToken).ConfigureAwait(false);
        Guard.Rule(unitId is not null, "per.person.not_posted", "The person is not posted to a unit.");
        await access.DemandAsync(PermissionCatalog.PersonnelManage, unitId!.Value, cancellationToken).ConfigureAwait(false);
        return (person, unitId.Value);
    }

    private async Task<Guid?> RequestAsync(Person person, Guid unitId, Guid maker, CancellationToken cancellationToken)
    {
        var request = await approvals.SubmitAsync(
            new ApprovalSubmission(ApprovalActions.Registration, ApprovalSubjects.Person, person.Id, $"{person.PersonnelNumber} - {person.FullName}", unitId, maker),
            cancellationToken).ConfigureAwait(false);
        if (request is null)
        {
            return null;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        Guard.Rule(
            (await approvals.GetEligibleApproversAsync(request.Id, cancellationToken).ConfigureAwait(false)).Count > 0,
            "per.registration.no_verifier",
            "Nobody other than you can verify a record of this unit. Register the soldier in a company or platoon, or ask an administrator to grant the verifier role.");
        return request.Id;
    }
}
