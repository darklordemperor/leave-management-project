using System.Net;
using System.Text.Json;
using LeaveManagement.API.Tests;
using LeaveManagement.API.Tests.Auth;

namespace LeaveManagement.API.Tests.OpenApi;

[Collection(IntegrationTestCollection.Name)]
public sealed class OpenApiEndpointTests : IClassFixture<AuthWebApplicationFactory>
{
    private readonly AuthWebApplicationFactory factory;

    public OpenApiEndpointTests(AuthWebApplicationFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task OpenApi_document_is_served_with_bearer_security_scheme()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var bearer = json.RootElement
            .GetProperty("components")
            .GetProperty("securitySchemes")
            .GetProperty("Bearer");

        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.True(json.RootElement.GetProperty("paths").TryGetProperty("/api/leave-requests", out _));
    }
}
