using System.Text.Json;
using Inventory.Api.ErrorHandling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Inventory.UnitTests.Api;

public sealed class GlobalExceptionHandlerTests
{
    private const string SensitiveDetail = @"C:\secret\inventory.db SELECT * FROM idn_user";

    [Fact]
    public async Task Unhandled_exception_becomes_a_generic_500_problem_without_internal_details()
    {
        await using var services = BuildServices();
        var handler = CreateHandler(services);
        var context = CreateContext(services);

        var handled = await handler.TryHandleAsync(
            context, new InvalidOperationException(SensitiveDetail), TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        var body = await ReadBodyAsync(context);
        Assert.DoesNotContain("secret", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SELECT", body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);

        using var json = JsonDocument.Parse(body);
        Assert.Equal(500, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("An unexpected error occurred.", json.RootElement.GetProperty("title").GetString());
        Assert.Equal(context.TraceIdentifier, json.RootElement.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task Client_abort_is_handled_without_writing_an_error_body()
    {
        await using var services = BuildServices();
        var handler = CreateHandler(services);
        using var aborted = new CancellationTokenSource();
        var context = CreateContext(services);
        context.RequestAborted = aborted.Token;
        await aborted.CancelAsync();

        var handled = await handler.TryHandleAsync(
            context, new OperationCanceledException(), TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(string.Empty, await ReadBodyAsync(context));
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
            ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier);
        return services.BuildServiceProvider();
    }

    private static GlobalExceptionHandler CreateHandler(IServiceProvider services) =>
        new(services.GetRequiredService<IProblemDetailsService>(), NullLogger<GlobalExceptionHandler>.Instance);

    private static DefaultHttpContext CreateContext(IServiceProvider services)
    {
        var context = new DefaultHttpContext { RequestServices = services, TraceIdentifier = "trace-123" };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/api/anything";
        context.Request.Headers.Accept = "application/json";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    }
}
