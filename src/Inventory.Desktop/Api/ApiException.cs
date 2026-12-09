namespace Inventory.Desktop.Api;

/// <summary>What kind of failure a call ended in; the UI chooses its message and recovery from this.</summary>
public enum ApiErrorKind
{
    /// <summary>The API could not be reached (not running, connection refused, timed out).</summary>
    Network,

    /// <summary>401: not signed in, the session expired or sign-in failed.</summary>
    Unauthorized,

    /// <summary>403: the account lacks the permission, or the unit is outside its scope.</summary>
    Forbidden,

    /// <summary>400: a business rule or validation failed; the title is written for the operator.</summary>
    Rule,

    /// <summary>404: the record does not exist (or no longer exists).</summary>
    NotFound,

    /// <summary>409: someone else changed the record, or the same request is already being processed.</summary>
    Conflict,

    /// <summary>5xx: the server failed; only a trace id is available.</summary>
    Server,
}

/// <summary>
/// A failed API call, parsed from the RFC 9457 problem-details body. Carries only what the API
/// chose to disclose (title, stable code, trace id) — never request bodies or credentials.
/// </summary>
public sealed class ApiException : Exception
{
    public ApiException(ApiErrorKind kind, int? status, string? title, string? code = null, string? traceId = null, Exception? inner = null)
        : base(title ?? kind.ToString(), inner)
    {
        Kind = kind;
        Status = status;
        Title = title;
        Code = code;
        TraceId = traceId;
    }

    public ApiException()
        : this(ApiErrorKind.Server, null, null)
    {
    }

    public ApiException(string message)
        : this(ApiErrorKind.Server, null, message)
    {
    }

    public ApiException(string message, Exception innerException)
        : this(ApiErrorKind.Server, null, message, inner: innerException)
    {
    }

    public ApiErrorKind Kind { get; }

    public int? Status { get; }

    /// <summary>The operator-facing problem title from the API, if any.</summary>
    public string? Title { get; }

    /// <summary>Stable rule code (e.g. <c>trx.effective.future</c>) for 400 responses.</summary>
    public string? Code { get; }

    public string? TraceId { get; }

    public static ApiErrorKind KindOf(int status) => status switch
    {
        401 => ApiErrorKind.Unauthorized,
        403 => ApiErrorKind.Forbidden,
        404 => ApiErrorKind.NotFound,
        409 => ApiErrorKind.Conflict,
        >= 500 => ApiErrorKind.Server,
        _ => ApiErrorKind.Rule,
    };
}
