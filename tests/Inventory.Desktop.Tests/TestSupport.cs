using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Inventory.Desktop.Api;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels.Infrastructure;

namespace Inventory.Desktop.Tests;

/// <summary>Answers HTTP requests from a routing function and records every request it saw.</summary>
internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<(HttpMethod Method, string Path, string? Body, Dictionary<string, string> Headers)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
        Requests.Add((request.Method, request.RequestUri!.PathAndQuery, body, headers));
        return respond(request);
    }

    public static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Problem(HttpStatusCode status, string title, string? code = null, string? traceId = "00-trace-01")
    {
        var problem = new Dictionary<string, object?> { ["status"] = (int)status, ["title"] = title, ["traceId"] = traceId };
        if (code is not null)
        {
            problem["code"] = code;
        }

        return new HttpResponseMessage(status) { Content = new StringContent(JsonSerializer.Serialize(problem), Encoding.UTF8, "application/problem+json") };
    }

    public static HttpResponseMessage NoContent() => new(HttpStatusCode.NoContent);
}

/// <summary>Dialog answers decided by the test.</summary>
internal sealed class FakeDialogs : IDialogService
{
    public bool ConfirmAnswer { get; set; } = true;

    public string? PromptAnswer { get; set; } = string.Empty;

    public List<ConfirmRequest> Confirms { get; } = [];

    public List<PromptRequest> Prompts { get; } = [];

    public Task<bool> ConfirmAsync(ConfirmRequest request)
    {
        Confirms.Add(request);
        return Task.FromResult(ConfirmAnswer);
    }

    public Task<string?> PromptAsync(PromptRequest request)
    {
        Prompts.Add(request);
        return Task.FromResult(PromptAnswer);
    }

    public Task<string?> SaveFileAsync(string suggestedName, byte[] content) => Task.FromResult<string?>(null);

    public Task<byte[]?> PickImageAsync() => Task.FromResult<byte[]?>(null);

    public (string FileName, byte[] Content)? EvidenceFile { get; set; }

    public Task<(string FileName, byte[] Content)?> PickEvidenceFileAsync() => Task.FromResult(EvidenceFile);
    public PickedFile? PickedDocument { get; set; }

    public Task<PickedFile?> PickDocumentAsync() => Task.FromResult(PickedDocument);

    public Task<string?> SaveDocumentAsync(string suggestedName, byte[] content) => Task.FromResult<string?>(null);

    public void PreviewImage(string title, byte[] content)
    {
    }

    public void OpenFile(string path)
    {
    }
}

/// <summary>The client object graph over a given handler (same wiring as the application, minus WPF).</summary>
internal sealed class ClientWorld
{
    public ClientWorld(HttpMessageHandler handler)
        : this(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:5080/") })
    {
    }

    public ClientWorld(HttpClient http)
    {
        Http = http;
        ApiSession = new ApiSession();
        Client = new ApiClient(Http, ApiSession);
        Api = new InventoryApi(Client);
        Session = new UserSession();
        Reference = new ReferenceData(Api, Session);
        Dialogs = new FakeDialogs();
        Feed = new StatusFeed();
        Context = new PageContext(Api, Session, Reference, Dialogs, Feed);
    }

    public HttpClient Http { get; }

    public ApiSession ApiSession { get; }

    public ApiClient Client { get; }

    public InventoryApi Api { get; }

    public UserSession Session { get; }

    public ReferenceData Reference { get; }

    public FakeDialogs Dialogs { get; }

    public StatusFeed Feed { get; }

    public PageContext Context { get; }

    public void SignedInAt(UnitListItem unit, Guid userId, params Capability[] capabilities)
    {
        ApiSession.Start("test-token");
        Session.Start(userId, "tester", DateTime.UtcNow);
        Session.Units.Add(unit);
        Session.SetContext(unit, capabilities.ToHashSet());
    }
}

/// <summary>The language service is process-wide: tests that read or switch interface text run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class SharedUiState
{
    public const string Name = "Shared UI state";
}
