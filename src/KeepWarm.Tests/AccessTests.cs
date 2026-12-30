using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using KeepWarm.Hosting;
using KeepWarm.Models;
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
            Permissions = { ["reader"] = ["read"] },
            ReadOnlyAdmins = ["observer"]
        };
        var access = new Access(Options.Create(settings), clock);
        settings.ReadOnlyAdmins[0] = "operator";
        settings.Permissions["reader"][0] = "manage";
        settings.Tokens.Clear();
        settings.Expires.Clear();
        Assert.True(access.IsReadOnly(new("observer")));
        Assert.False(access.IsReadOnly(new("operator")));
        var reader = Assert.IsType<AgentName>(access.Agent(new(key)));
        Assert.Equal("reader", reader.Value);
        Assert.True(access.Allows(reader, AgentGrant.Read));
        Assert.False(access.Allows(reader, AgentGrant.Manage));
        clock.Advance(1);
        Assert.Null(access.Agent(new(key)));
        Assert.Equal(new AgentName("other"), access.Agent(new(never)));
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
        var guest = await LoadSessionAsync(client);
        Assert.Null(guest.GetProperty("loginName").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/session",
                login with { password = "wrong" })).StatusCode);
        _ = (await client.PostAsJsonAsync("/api/session", login)).EnsureSuccessStatusCode();
        var session = await LoadSessionAsync(client);
        Assert.Equal(login.loginName, session.GetProperty("loginName").GetString());
        _ = (await client.GetAsync("/api/dashboard")).EnsureSuccessStatusCode();
        _ = (await client.DeleteAsync("/api/session")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/dashboard")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Key);
        _ = (await client.GetAsync("/api/dashboard")).EnsureSuccessStatusCode();
        var signedOut = await LoadSessionAsync(client);
        Assert.Null(signedOut.GetProperty("loginName").GetString());
    }

    [Fact]
    public async Task InvalidCredentialsDoNotDiscloseValidationDetailsAsync()
    {
        using var host = new Portal();
        using var client = host.Browser();
        await BootstrapAsync(client);
        foreach (var request in new[]
        {
            new { loginName = (string?)null, password = (string?)host.Password },
            new { loginName = (string?)new string('x', 101), password = (string?)host.Password },
            new { loginName = (string?)"operator", password = (string?)null },
            new { loginName = (string?)"operator", password = (string?)new string('x', 1025) }
        })
        {
            using var response = await client.PostAsJsonAsync("/api/session", request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Contains("invalid_login", await response.Content.ReadAsStringAsync());
        }
    }

    internal static Task BootstrapAsync(HttpClient client) => LoadSessionAsync(client);

    private static async Task<JsonElement> LoadSessionAsync(HttpClient client)
    {
        var state = await client.GetFromJsonAsync<JsonElement>("/api/session");
        _ = client.DefaultRequestHeaders.Remove("X-CSRF");
        client.DefaultRequestHeaders.Add("X-CSRF", state.GetProperty("csrf").GetString());
        return state;
    }
}
