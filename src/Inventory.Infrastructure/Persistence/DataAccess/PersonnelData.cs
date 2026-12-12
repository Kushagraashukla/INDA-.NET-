using Inventory.Application.Modules.Personnel;
using Inventory.Domain.Modules.Personnel;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.DataAccess;

internal sealed class PersonnelData(InventoryDbContext db) : IPersonnelData
{
    public Task<Person?> FindPersonAsync(Guid id, CancellationToken cancellationToken) =>
        db.Persons.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> PersonnelNumberExistsAsync(string personnelNumber, CancellationToken cancellationToken) =>
        db.Persons.AnyAsync(e => e.PersonnelNumber == personnelNumber, cancellationToken);

    public Task<Posting?> FindPostingAsync(Guid id, CancellationToken cancellationToken) =>
        db.Postings.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Guid?> GetCurrentUnitIdAsync(Guid personId, CancellationToken cancellationToken) =>
        db.Postings.AsNoTracking()
            .Where(p => p.PersonId == personId && p.PostingTypeCode == PostingTypes.Posted && p.ToDate == null)
            .Select(p => (Guid?)p.UnitId)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<AppointmentHolding?> FindAppointmentHoldingAsync(Guid id, CancellationToken cancellationToken) =>
        db.AppointmentHoldings.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> HasOpenSubstantiveHolderAsync(Guid appointmentId, CancellationToken cancellationToken) =>
        db.AppointmentHoldings.AnyAsync(h => h.AppointmentId == appointmentId && !h.IsActing && h.ToDate == null, cancellationToken);

    public Task<Team?> FindTeamAsync(Guid id, CancellationToken cancellationToken) =>
        db.Teams.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> TeamCodeExistsAsync(Guid unitId, string teamCode, CancellationToken cancellationToken) =>
        db.Teams.AnyAsync(e => e.UnitId == unitId && e.TeamCode == teamCode, cancellationToken);

    public Task<TeamMember?> FindTeamMemberAsync(Guid id, CancellationToken cancellationToken) =>
        db.TeamMembers.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> HasOpenTeamMembershipAsync(Guid teamId, Guid personId, CancellationToken cancellationToken) =>
        db.TeamMembers.AnyAsync(m => m.TeamId == teamId && m.PersonId == personId && m.ToDate == null, cancellationToken);

    public Task<PersonnelFlag?> FindFlagAsync(Guid id, CancellationToken cancellationToken) =>
        db.PersonnelFlags.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> HasOpenFlagAsync(Guid personId, CancellationToken cancellationToken) =>
        db.PersonnelFlags.AnyAsync(f => f.PersonId == personId && f.ClearedAt == null, cancellationToken);

    public Task<Posting?> GetOpenPostingAsync(Guid personId, CancellationToken cancellationToken) =>
        db.Postings.FirstOrDefaultAsync(p => p.PersonId == personId && p.PostingTypeCode == PostingTypes.Posted && p.ToDate == null, cancellationToken);

    public Task<string?> GetRegistrationStatusAsync(Guid personId, CancellationToken cancellationToken) =>
        db.ApprovalRequests.AsNoTracking().Where(r => r.SubjectType == Domain.Modules.Approvals.ApprovalSubjects.Person && r.SubjectId == personId)
            .OrderByDescending(r => r.SubmittedAt).ThenByDescending(r => r.Id).Select(r => (string?)r.StatusCode).FirstOrDefaultAsync(cancellationToken);

    public void Add(object entity) => db.Add(entity);
}
