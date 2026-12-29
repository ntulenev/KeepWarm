using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class AccessTests
{
    [Fact]
    public void InvalidHashPreventsStartup()
    {
        using var host = new Portal { Invalid = true };
        Assert.Throws<OptionsValidationException>(() => host.Browser());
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
        (await client.PostAsJsonAsync("/api/session", login)).EnsureSuccessStatusCode();
        await BootstrapAsync(client);
        (await client.GetAsync("/api/dashboard")).EnsureSuccessStatusCode();
        (await client.DeleteAsync("/api/session")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/dashboard")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new("Bearer", host.Key);
        (await client.GetAsync("/api/dashboard")).EnsureSuccessStatusCode();
    }

    internal static async Task BootstrapAsync(HttpClient client)
    {
        var state = await client.GetFromJsonAsync<JsonElement>("/api/session");
        client.DefaultRequestHeaders.Remove("X-CSRF");
        client.DefaultRequestHeaders.Add("X-CSRF", state.GetProperty("csrf").GetString());
    }
}
