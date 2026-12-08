using System.Net;
using Inventory.IntegrationTests.Infrastructure;

namespace Inventory.IntegrationTests.Api;

public sealed class HealthEndpointTests
{
    [Fact]
    public async Task Health_is_200_Healthy_when_the_database_is_reachable()
    {
        using var database = TemporaryDatabase.CreateExisting();
        await using var factory = new InventoryApiFactory(database.FilePath, "Production");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/health", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"status":"Healthy"}""", body);
    }

    [Fact]
    public async Task Health_is_503_Unhealthy_without_revealing_the_database_location()
    {
        using var database = TemporaryDatabase.CreateMissing();
        await using var factory = new InventoryApiFactory(database.FilePath, "Production");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/health", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("""{"status":"Unhealthy"}""", body);
        Assert.DoesNotContain("inventory", body, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(database.FilePath), "The API must not create the database (ADR-16).");
    }

    [Fact]
    public async Task Unknown_route_returns_a_problem_response()
    {
        using var database = TemporaryDatabase.CreateExisting();
        await using var factory = new InventoryApiFactory(database.FilePath, "Production");
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/does-not-exist", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task OpenApi_document_is_served_only_in_Development(string environment, HttpStatusCode expected)
    {
        using var database = TemporaryDatabase.CreateExisting();
        await using var factory = new InventoryApiFactory(database.FilePath, environment);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }
}
