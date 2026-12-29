using Inventory.Application.Modules.Organization;
using Inventory.Domain.Modules.Inspections;

namespace Inventory.Application.Modules.Inspections;

/// <summary>The authority entry a user acted under: frozen into the record when they act, so later configuration changes never rewrite history.</summary>
public sealed record AuthorityMatch(Guid AuthorityId, string OrderReference)
{
    public string Reference => $"{OrderReference} [{AuthorityId.ToString()[..8]}]";
}

/// <summary>
/// Reads the authority / appointment configuration (<c>ver_authority</c>). The software never decides who the inspector, reviewing authority, action owner or
/// verifying authority is: an entry recorded by an authorised administrator from an approved order does. No entry, an expired entry or a holder whose role
/// grant or appointment has lapsed means <b>no</b> match (fail closed), and the caller turns that into a clear message.
/// </summary>
public sealed class VerificationAuthorityResolver(IVerificationData data, IOrganizationData organization)
{
    /// <summary>Entries of the responsibility that apply to the type, unit (the entry's unit or one of its ancestors) and, when given, the observation category.</summary>
    public async Task<IReadOnlyList<VerificationAuthority>> ApplicableAsync(
        string responsibility, Guid inspectionTypeId, Guid unitId, string? category, DateOnly date, CancellationToken ct)
    {
        var ancestors = await organization.GetAncestorIdsAsync(unitId, ct).ConfigureAwait(false);
        var entries = await data.GetApplicableAuthoritiesAsync(responsibility, inspectionTypeId, date, ct).ConfigureAwait(false);
        return [.. entries.Where(e => (e.UnitId is null || e.UnitId == unitId || ancestors.Contains(e.UnitId.Value))
                                      && (category is null || e.CategoryCode is null || e.CategoryCode == category))];
    }

    /// <summary>The entry under which <paramref name="userId"/> holds the responsibility today, or null.</summary>
    public async Task<AuthorityMatch?> MatchAsync(
        Guid userId, string responsibility, Guid inspectionTypeId, Guid unitId, string? category, DateOnly date, CancellationToken ct)
    {
        var entries = await ApplicableAsync(responsibility, inspectionTypeId, unitId, category, date, ct).ConfigureAwait(false);
        if (entries.Count == 0)
        {
            return null;
        }

        var ancestors = await organization.GetAncestorIdsAsync(unitId, ct).ConfigureAwait(false);
        foreach (var entry in entries)
        {
            var holds = entry.RoleId is { } role
                ? await data.HoldsAnyRoleAsync(userId, [role], unitId, ancestors, date, ct).ConfigureAwait(false)
                : await data.IsAppointmentHolderAsync(userId, entry.AppointmentId!.Value, date, ct).ConfigureAwait(false);
            if (holds)
            {
                return new AuthorityMatch(entry.Id, entry.OrderReference);
            }
        }

        return null;
    }

    /// <summary>Active users who hold the responsibility today (candidates the coordinator may choose from).</summary>
    public async Task<IReadOnlyList<VerCandidate>> HoldersAsync(
        string responsibility, Guid inspectionTypeId, Guid unitId, string? category, DateOnly date, CancellationToken ct)
    {
        var entries = await ApplicableAsync(responsibility, inspectionTypeId, unitId, category, date, ct).ConfigureAwait(false);
        var ancestors = await organization.GetAncestorIdsAsync(unitId, ct).ConfigureAwait(false);
        var result = new Dictionary<Guid, VerCandidate>();
        foreach (var entry in entries)
        {
            var holders = entry.RoleId is { } role
                ? await data.UsersHoldingRolesAsync([role], unitId, ancestors, date, ct).ConfigureAwait(false)
                : await data.AppointmentHoldersAsync(entry.AppointmentId!.Value, date, ct).ConfigureAwait(false);
            foreach (var holder in holders)
            {
                result[holder.UserId] = holder;
            }
        }

        return [.. result.Values.OrderBy(v => v.DisplayName, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The clear exception text when nobody can be authorised, distinguishing "not configured" from "configured but nobody holds it".</summary>
    public static string NotConfigured(string label) =>
        $"No {label} authority is configured for this inspection type and unit (or every entry has expired or been withdrawn). An authorised administrator must record the appointment order in Authority & appointments before this can proceed.";

    public static string NotHolder(string who, string label) =>
        $"{who} does not hold an appointment or role authorised as {label} for this inspection type and unit today.";
}
