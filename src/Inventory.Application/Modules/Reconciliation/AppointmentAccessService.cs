using Inventory.Application.Common.Abstractions;
using Inventory.Application.Common.Errors;
using Inventory.Application.Common.Security;
using Inventory.Application.Modules.Identity;
using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Reconciliation;

namespace Inventory.Application.Modules.Reconciliation;

/// <summary>Chooses which roles go with an appointment, so that access moves with the appointment when it is handed over (D-07).</summary>
public sealed class AppointmentAccessService(
    IReconciliationData data,
    IOrganizationData organization,
    IIdentityData identity,
    IAccessControl access,
    IUnitOfWork unitOfWork)
{
    public Task AttachRoleAsync(Guid appointmentId, Guid roleId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var appointment = Guard.Found(await organization.FindAppointmentAsync(appointmentId, ct).ConfigureAwait(false), "Appointment", appointmentId);
                await access.DemandAsync(PermissionCatalog.RoleManage, appointment.UnitId, ct).ConfigureAwait(false);
                var role = Guard.Found(await identity.FindRoleAsync(roleId, ct).ConfigureAwait(false), "Role", roleId);
                Guard.Rule(role.IsActive, "idn.role.inactive", $"Role '{role.RoleCode}' is not active.");
                Guard.Rule(await data.FindAppointmentRoleAsync(appointmentId, roleId, ct).ConfigureAwait(false) is null, "rec.appointment_role.exists", "The role already goes with this appointment.");
                data.Add(new AppointmentRole { AppointmentId = appointmentId, RoleId = roleId });
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    public Task DetachRoleAsync(Guid appointmentId, Guid roleId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var appointment = Guard.Found(await organization.FindAppointmentAsync(appointmentId, ct).ConfigureAwait(false), "Appointment", appointmentId);
                await access.DemandAsync(PermissionCatalog.RoleManage, appointment.UnitId, ct).ConfigureAwait(false);
                var link = Guard.Found(await data.FindAppointmentRoleAsync(appointmentId, roleId, ct).ConfigureAwait(false), "Appointment role", roleId);
                data.Remove(link);
                await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
}
