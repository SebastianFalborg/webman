using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WebMan.Hub.Tests;

public class TestFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var dir = Path.Combine(Path.GetTempPath(), "webman-api-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        builder.UseSetting("contentRoot", dir);
    }
}

public class ApiTests : IClassFixture<TestFactory>
{
    private readonly TestFactory _factory;
    public ApiTests(TestFactory factory) => _factory = factory;

    [Fact]
    public async Task Health_returns_ok()
    {
        var client = _factory.CreateClient();
        var body = await client.GetStringAsync("/health");
        Assert.Equal("ok", body.Trim('"'));
    }

    [Fact]
    public async Task Stats_returns_visits_and_online()
    {
        var client = _factory.CreateClient();
        var stats = await client.GetFromJsonAsync<JsonElement>("/api/stats");
        Assert.True(stats.TryGetProperty("visits", out _));
        Assert.True(stats.TryGetProperty("online", out _));
    }
}
