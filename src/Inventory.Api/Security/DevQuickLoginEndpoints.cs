using System.Security.Cryptography;
using System.Text;
using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Identity;
using Inventory.Domain.Modules.Identity;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Api.Security;

internal sealed record DevAccount(string Username, string DisplayName);

internal sealed record DevLoginRequest(string Username);

/// <summary>
/// TESTING ONLY. Passwordless sign-in so testers can switch between portals quickly. Registered only
/// when the environment is Development AND <c>Dev:QuickLogin</c> is true (set in
/// appsettings.Development.json only). It never exists in a normal/production run.
/// </summary>
internal static class DevQuickLoginEndpoints
{
    public static bool IsEnabled(WebApplication app) =>
        app.Environment.IsDevelopment() && app.Configuration.GetValue("Dev:QuickLogin", false);

    public static IEndpointRouteBuilder MapDevQuickLoginEndpoints(this WebApplication app)
    {
        if (!IsEnabled(app))
        {
            return app;
        }

        app.MapGet("/api/dev/accounts", async (InventoryDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Users.AsNoTracking()
                .Where(u => u.StatusCode == UserStatuses.Active && u.Username != User.SystemUsername)
                .OrderBy(u => u.Username)
                .Select(u => new DevAccount(u.Username, u.DisplayName))
                .ToListAsync(ct).ConfigureAwait(false)))
            .WithTags("Dev");

        app.MapPost("/api/dev/session", async (DevLoginRequest request, InventoryDbContext db, ISessionStore store, IClock clock, CancellationToken ct) =>
            {
                var user = await db.Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Username == request.Username && u.StatusCode == UserStatuses.Active && u.Username != User.SystemUsername, ct)
                    .ConfigureAwait(false);
                if (user is null)
                {
                    return Results.Problem(title: "Unknown or inactive account.", statusCode: StatusCodes.Status404NotFound);
                }

                var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                var now = clock.UtcNow;
                store.Save(new SessionRecord(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))), user.Id, now, now));
                return Results.Ok(new LoginResponse(user.Id, user.MustChangePassword, token));
            })
            .WithTags("Dev");

        return app;
    }
}
