using System.Collections.Concurrent;

namespace Inventory.Api.Security;

/// <summary>
/// Duplicate-submit protection for state-changing requests that carry an <c>Idempotency-Key</c>
/// header: the first request with a key is executed; a repeat with the same key (same user, method
/// and path) within ten minutes receives the stored response instead of running again; a repeat
/// while the first is still running gets 409. Keys are per signed-in user and kept in memory only.
/// The services' own state checks (e.g. a document can be submitted only once) remain the
/// authoritative protection; this header protects against double clicks and client retries.
/// </summary>
internal sealed class IdempotencyMiddleware(RequestDelegate next, TimeProvider time)
{
    public const string HeaderName = "Idempotency-Key";
    private const int MaxKeyLength = 100;
    private const int MaxEntries = 5000;
    private const int MaxStoredBody = 1 << 20;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public async Task InvokeAsync(HttpContext context, SessionCurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(user);
        var key = context.Request.Headers[HeaderName].ToString();
        if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method) || key.Length == 0)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        if (key.Length > MaxKeyLength)
        {
            await Problem(context, StatusCodes.Status400BadRequest, "The Idempotency-Key header is too long.").ConfigureAwait(false);
            return;
        }

        var now = time.GetUtcNow();
        Sweep(now);
        var id = $"{user.UserId}|{key}";
        var request = $"{context.Request.Method} {context.Request.Path}";
        var entry = new Entry(request, now);
        var existing = _entries.GetOrAdd(id, entry);
        if (!ReferenceEquals(existing, entry))
        {
            if (!string.Equals(existing.Request, request, StringComparison.Ordinal))
            {
                await Problem(context, StatusCodes.Status422UnprocessableEntity, "This Idempotency-Key was already used for a different request.").ConfigureAwait(false);
            }
            else if (!existing.Completed)
            {
                await Problem(context, StatusCodes.Status409Conflict, "This request is already being processed.").ConfigureAwait(false);
            }
            else if (existing.Body is null)
            {
                await Problem(context, StatusCodes.Status409Conflict, "This request was already processed.").ConfigureAwait(false);
            }
            else
            {
                context.Response.StatusCode = existing.StatusCode;
                context.Response.ContentType = existing.ContentType;
                context.Response.Headers["Idempotent-Replay"] = "true";
                await context.Response.Body.WriteAsync(existing.Body, context.RequestAborted).ConfigureAwait(false);
            }

            return;
        }

        var original = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context).ConfigureAwait(false);
            buffer.Position = 0;
            await buffer.CopyToAsync(original, context.RequestAborted).ConfigureAwait(false);
            if (context.Response.StatusCode >= 500)
            {
                _entries.TryRemove(id, out _); // a failure may be retried with the same key
            }
            else
            {
                entry.Complete(context.Response.StatusCode, context.Response.ContentType, buffer.Length <= MaxStoredBody ? buffer.ToArray() : null);
            }
        }
        catch
        {
            _entries.TryRemove(id, out _);
            throw;
        }
        finally
        {
            context.Response.Body = original;
        }
    }

    private void Sweep(DateTimeOffset now)
    {
        if (_entries.Count < MaxEntries / 2)
        {
            foreach (var pair in _entries)
            {
                if (pair.Value.Completed && now - pair.Value.CreatedAt > Lifetime)
                {
                    _entries.TryRemove(pair.Key, out _);
                }
            }

            return;
        }

        foreach (var pair in _entries.Where(p => p.Value.Completed).OrderBy(p => p.Value.CreatedAt).Take(_entries.Count - (MaxEntries / 2)))
        {
            _entries.TryRemove(pair.Key, out _);
        }
    }

    private static Task Problem(HttpContext context, int status, string title) =>
        Results.Problem(title: title, statusCode: status).ExecuteAsync(context);

    private sealed class Entry(string request, DateTimeOffset createdAt)
    {
        public string Request { get; } = request;

        public DateTimeOffset CreatedAt { get; } = createdAt;

        public volatile bool Completed;

        public int StatusCode { get; private set; }

        public string? ContentType { get; private set; }

        public byte[]? Body { get; private set; }

        public void Complete(int statusCode, string? contentType, byte[]? body)
        {
            StatusCode = statusCode;
            ContentType = contentType;
            Body = body;
            Completed = true;
        }
    }
}
