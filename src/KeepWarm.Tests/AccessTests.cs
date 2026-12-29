using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KeepWarm.Hosting;
using KeepWarm.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class AccessTests
{
    [Fact]
    public void TokenExpiresAtTheExactConfiguredBoundary()
    {
        var clock = new Clock();
        var key = Credentials.Generate();
        var never = Credentials.Generate();
        var settings = new AccessOptions
        {
            Tokens = { ["reader"] = Credentials.Digest(key), ["other"] = Credentials.Digest(never) },
            Expires = { ["reader"] = clock.Now.AddSeconds(1) },
            ReadOnlyAdmins = ["observer"]
        };
        var access = new Access(Options.Create(settings), clock);
        Assert.True(access.IsReadOnly("observer"));
        Assert.False(access.IsReadOnly("operator"));
        Assert.Equal("reader", access.Agent(key));
        clock.Advance(1);
        Assert.Null(access.Agent(key));
        Assert.Equal("other", access.Agent(never));
    }

    [Fact]
    public async Task InvalidHashPreventsStartupAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Access:Admins:probe"] = "invalid";
        builder.Configuration["Database:ConnectionString"] = "Host=unused";
        Composition.Register(builder);
        await using var app = builder.Build();
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync());
        Assert.Contains("Access.Admins", error.Message);
    }

    [Fact]
    public async Task BrowserAndAgentUseSeparateCredentialsAsync()
    {
        using var host = new Portal();
        using var client = host.Browser();
        var login = new { loginName = "operator", password = host.Password };
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/session", login)).StatusCode);
        await BootstrapAsync(client);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/session",
                login with { password = "wrong" })).StatusCode);
        _ = (await client.PostAsJsonAsync("/api/session", login)).EnsureSuccessStatusCode();
        await BootstrapAsync(client);
        _ = (await client.GetAsync("/api/dashboard")).EnsureSuccessStatusCode();
        _ = (await client.DeleteAsync("/api/session")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/dashboard")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Key);
        _ = (await client.GetAsync("/api/dashboard")).EnsureSuccessStatusCode();
    }

    internal static async Task BootstrapAsync(HttpClient client)
    {
        var state = await client.GetFromJsonAsync<JsonElement>("/api/session");
        _ = client.DefaultRequestHeaders.Remove("X-CSRF");
        client.DefaultRequestHeaders.Add("X-CSRF", state.GetProperty("csrf").GetString());
    }
}
