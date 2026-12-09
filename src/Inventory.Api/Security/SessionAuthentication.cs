using Inventory.Application.Common.Abstractions;
using Inventory.Application.Modules.Identity;

namespace Inventory.Api.Security;

/// <summary>
/// How the session secret travels (configuration section <c>Session</c>). The transport is a host
/// setting so the client decision (OQ-26) can be made later without code changes.
/// </summary>
internal sealed class SessionTransportOptions
{
    public const string SectionName = "Session";

    /// <summary><c>Bearer</c> (Authorization header) or <c>Cookie</c> (HttpOnly, SameSite=Strict).</summary>
    public string Transport { get; set; } = "Bearer";

    public string CookieName { get; set; } = "inventory_session";

    public bool UsesCookie => string.Equals(Transport, "Cookie", StringComparison.OrdinalIgnoreCase);

    public void Validate()
    {
        if (!UsesCookie && !string.Equals(Transport, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Configuration value '{SectionName}:Transport' must be 'Bearer' or 'Cookie'.");
        }
    }

    public string? ReadToken(HttpRequest request)
    {
        if (UsesCookie)
        {
            return request.Cookies.TryGetValue(CookieName, out var cookie) ? cookie : null;
        }

        var header = request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
    }
}

/// <summary>The signed-in user of the current request, set by <see cref="SessionMiddleware"/>.</summary>
internal sealed class SessionCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }
}

/// <summary>Resolves the session of each request (idle timeout applied by <see cref="SessionService"/>).</summary>
internal sealed class SessionMiddleware(RequestDelegate next, SessionTransportOptions transport)
{
    public async Task InvokeAsync(HttpContext context, SessionService sessions, SessionCurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(currentUser);
        currentUser.UserId = await sessions.ResolveAsync(transport.ReadToken(context.Request), context.RequestAborted).ConfigureAwait(false);
        await next(context).ConfigureAwait(false);
    }
}

internal sealed record LoginRequest(string Username, string Password);

internal sealed record LoginResponse(Guid UserId, bool MustChangePassword, string? Token);

/// <summary><c>POST /api/session</c> signs in; <c>DELETE /api/session</c> signs out.</summary>
internal static class SessionEndpoints
{
    public const string Route = "/api/session";

    public static IEndpointRouteBuilder MapSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(Route, async (LoginRequest request, SessionService sessions, SessionTransportOptions transport, HttpContext http, CancellationToken ct) =>
            {
                var started = await sessions.StartAsync(request.Username, request.Password, ct).ConfigureAwait(false);
                if (started.Token is null)
                {
                    // One answer for every failure, so the response does not reveal which accounts exist.
                    return Results.Problem(title: "Sign-in failed.", statusCode: StatusCodes.Status401Unauthorized);
                }

                if (transport.UsesCookie)
                {
                    http.Response.Cookies.Append(transport.CookieName, started.Token, new CookieOptions
                    {
                        HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = http.Request.IsHttps, Path = "/api",
                    });
                }

                return Results.Ok(new LoginResponse(started.Login.UserId!.Value, started.Login.MustChangePassword, transport.UsesCookie ? null : started.Token));
            })
            .WithName("StartSession")
            .WithTags("Session");

        endpoints.MapDelete(Route, async (SessionService sessions, SessionTransportOptions transport, HttpContext http, CancellationToken ct) =>
            {
                await sessions.EndAsync(transport.ReadToken(http.Request), ct).ConfigureAwait(false);
                if (transport.UsesCookie)
                {
                    http.Response.Cookies.Delete(transport.CookieName, new CookieOptions { Path = "/api" });
                }

                return Results.NoContent();
            })
            .WithName("EndSession")
            .WithTags("Session");

        return endpoints;
    }
}
