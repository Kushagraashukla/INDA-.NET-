using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Inventory.Desktop.Api;

/// <summary>Holds the session token of the signed-in user (memory only, never written to disk or logs).</summary>
public sealed class ApiSession
{
    public string? Token { get; private set; }

    public bool HasToken => Token is not null;

    /// <summary>Raised when an authenticated call returns 401 (idle timeout, sign-out elsewhere, restart).</summary>
    public event EventHandler? Expired;

    public void Start(string token) => Token = token;

    public void Clear() => Token = null;

    internal void RaiseExpired()
    {
        Token = null;
        Expired?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// Low-level HTTP access to the local API: Bearer session header, JSON (web defaults), optional
/// <c>Idempotency-Key</c> for state-changing calls, and translation of every failure into an
/// <see cref="ApiException"/> parsed from problem details. No retries: a write is never repeated
/// silently; the caller (and the user) decide.
/// </summary>
public sealed class ApiClient(HttpClient http, ApiSession session)
{
    public const string IdempotencyHeader = "Idempotency-Key";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<T> GetAsync<T>(string path, CancellationToken cancellationToken) =>
        SendAsync<T>(HttpMethod.Get, path, null, null, cancellationToken);

    public Task<T> PostAsync<T>(string path, object? body, CancellationToken cancellationToken, string? idempotencyKey = null) =>
        SendAsync<T>(HttpMethod.Post, path, body, idempotencyKey, cancellationToken);

    public Task PostAsync(string path, object? body, CancellationToken cancellationToken, string? idempotencyKey = null) =>
        SendAsync<object?>(HttpMethod.Post, path, body, idempotencyKey, cancellationToken);

    public Task PutAsync(string path, object? body, CancellationToken cancellationToken) =>
        SendAsync<object?>(HttpMethod.Put, path, body, null, cancellationToken);

    public Task DeleteAsync(string path, CancellationToken cancellationToken) =>
        SendAsync<object?>(HttpMethod.Delete, path, null, null, cancellationToken);

    /// <summary>Downloads a file response (report output).</summary>
    public async Task<DownloadedFile> DownloadAsync(string path, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, path, null, null);
        using var response = await SendRawAsync(request, cancellationToken);
        var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var name = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? "download";
        return new DownloadedFile(name, response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream", content);
    }

    /// <summary>Builds a list query string from the shared list parameters (only those that are set).</summary>
    public static string WithQuery(string path, ListQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>
        {
            $"skip={query.Skip.ToString(CultureInfo.InvariantCulture)}",
            $"take={query.Take.ToString(CultureInfo.InvariantCulture)}",
        };
        Add("sort", query.Sort);
        if (query.Desc)
        {
            parts.Add("desc=true");
        }

        Add("unitId", query.UnitId?.ToString());
        Add("status", query.Status);
        Add("kind", query.Kind);
        Add("search", string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim());
        Add("from", query.From?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
        Add("to", query.To?.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
        Add("userId", query.UserId?.ToString());
        return $"{path}?{string.Join('&', parts)}";

        void Add(string name, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                parts.Add($"{name}={Uri.EscapeDataString(value)}");
            }
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, string? idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(method, path, body, idempotencyKey);
        using var response = await SendRawAsync(request, cancellationToken);
        if (response.Content.Headers.ContentLength == 0 || typeof(T) == typeof(object))
        {
            return default!;
        }

        try
        {
            return (await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken))!;
        }
        catch (JsonException ex)
        {
            throw new ApiException(ApiErrorKind.Server, (int)response.StatusCode, "The server sent a response this version of the application cannot read.", inner: ex);
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object? body, string? idempotencyKey)
    {
        var request = new HttpRequestMessage(method, path.TrimStart('/'));
        if (session.Token is { } token)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add(IdempotencyHeader, idempotencyKey);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        }
        else if (method == HttpMethod.Post || method == HttpMethod.Put)
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        return request;
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var authenticated = request.Headers.Authorization is not null;
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new ApiException(ApiErrorKind.Network, null, null, inner: ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiException(ApiErrorKind.Network, null, null, inner: ex); // HttpClient timeout
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            var (title, code, traceId) = await ReadProblemAsync(response, cancellationToken);
            if (status == 401 && authenticated)
            {
                session.RaiseExpired();
            }

            throw new ApiException(ApiException.KindOf(status), status, title, code, traceId);
        }
    }

    private static async Task<(string? Title, string? Code, string? TraceId)> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(text))
            {
                return (null, null, null);
            }

            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, null, null);
            }

            return (Read(root, "title"), Read(root, "code"), Read(root, "traceId"));
        }
        catch (JsonException)
        {
            return (null, null, null);
        }

        static string? Read(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
