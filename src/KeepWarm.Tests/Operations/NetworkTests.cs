using System.Net.Http.Json;
using System.Text.Json;

using KeepWarm.Models;
using KeepWarm.Outbound;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

using Xunit;

namespace KeepWarm.Tests;

public sealed class NetworkTests
{
    [Fact]
    public void PolicyRetainsAnIndependentSnapshotOfEveryRule()
    {
        var ranges = new[] { "10.42.0.0/16" };
        var original = new Origin { Address = "http://10.42.0.5:8080/", Ranges = ranges };
        var settings = new NetworkOptions
        {
            SelfHosts = ["SELF.example.test."],
            Origins = [original]
        };
        var policy = new NetworkPolicy(Options.Create(settings));
        var self = new Uri("https://self.example.test/");
        var approved = new Uri("http://10.42.0.5:8080/");
        var other = new Uri("http://10.43.0.5:8080/");
        Assert.False(policy.Allows(self));
        Assert.True(policy.Allows(approved));
        settings.SelfHosts[0] = "changed.example.test";
        Assert.False(policy.Allows(self));
        ranges[0] = "10.43.0.0/16";
        Assert.True(policy.Allows(approved));
        original.Address = "http://10.43.0.5:8080";
        Assert.False(policy.Allows(other));
        settings.Origins[0] = new Origin { Address = "http://untrusted.example.test" };
        Assert.True(policy.Allows(approved));
        Assert.False(policy.Allows(new("http://untrusted.example.test/")));
    }

    [Theory]
    [InlineData("http://public.example.test", false)]
    [InlineData("https://public.example.test", true)]
    [InlineData("https://self.example.test", false)]
    [InlineData("https://127.0.0.1/", false)]
    [InlineData("https://[::1]", false)]
    [InlineData("https://[::ffff:127.0.0.1]", false)]
    [InlineData("https://[fe80::a]", false)]
    [InlineData("https://169.254.169.254", false)]
    [InlineData("https://224.0.0.1", false)]
    [InlineData("https://10.42.0.5", false)]
    [InlineData("http://10.42.0.5:8080/", true)]
    public void OnlyExactApprovedOriginsPermitPrivateHttp(string url, bool accepted)
    {
        var policy = new NetworkPolicy(Options.Create(new NetworkOptions
        {
            SelfHosts = ["self.example.test"],
            Origins = [new Origin { Address = "http://10.42.0.5:8080", Ranges = ["10.42.0.0/16"] }]
        }));
        Assert.Equal(accepted, policy.Allows(new(url)));
    }

    [Theory]
    [InlineData("https://host.test/path#secret")]
    [InlineData("ftp://host.test")]
    [InlineData("https://user@host.test")]
    [InlineData("/relative")]
    public void InvalidTargetsAreFieldErrors(string url) =>
        Assert.Equal("url", Assert.Throws<InvalidFieldException>(() => new RequestTarget(url)).Field);

    [Fact]
    public async Task IsolatedFailuresAndRecoveryAsync()
    {
        var calls = 0;
        await using var target = await Fixture.StartAsync(async ctx =>
        {
            switch (Interlocked.Increment(ref calls))
            {
                case 1:
                    ctx.Response.StatusCode = 200;
                    break;
                case 2:
                    ctx.Response.StatusCode = 503;
                    break;
                case 3:
                    await Task.Delay(3000, ctx.RequestAborted);
                    break;
                case 4:
                    ctx.Response.StatusCode = 204;
                    break;
                case 5:
                    ctx.Response.Redirect("/redirected");
                    break;
                case 6:
                    await ctx.Response.WriteAsync(new string('x', 100));
                    break;
                default:
                    break;
            }
        });
        using var host = new Portal();
        using var client = ControlTests.Agent(host);
        var created = await client.PostAsJsonAsync("/api/jobs", new
        {
            name = "Fixture",
            description = "Exercise recovery",
            method = "GET",
            url = target.Url,
            intervalSeconds = 10,
            timeoutSeconds = 1,
            enabled = false
        });
        _ = created.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.IfMatch.Add(created.Headers.ETag!);

        async Task<JsonElement> RunAsync()
        {
            _ = client.DefaultRequestHeaders.Remove("Idempotency-Key");
            client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
            var response = await client.PostAsync(created.Headers.Location + "/run", null);
            _ = response.EnsureSuccessStatusCode();
            for (var i = 0; i < 250; i++)
            {
                var state = await client.GetFromJsonAsync<JsonElement>(response.Headers.Location);
                if (state.GetProperty("outcome").GetString() != "running")
                {
                    return state;
                }

                await Task.Delay(25);
            }
            throw new TimeoutException();
        }

        Assert.Equal(200, (await RunAsync()).GetProperty("code").GetInt32());
        Assert.Equal(503, (await RunAsync()).GetProperty("code").GetInt32());
        var timedOut = await RunAsync();
        Assert.Equal("timeout", timedOut.GetProperty("error").GetString());
        Assert.Equal(JsonValueKind.Null, timedOut.GetProperty("code").ValueKind);
        Assert.True((await RunAsync()).GetProperty("recovery").GetBoolean());
        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(50, dashboard.GetProperty("totals").GetProperty("rate").GetDouble());
        var history = await client.GetFromJsonAsync<JsonElement>("/api/runs?outcome=failure");
        Assert.Equal(2, history.GetProperty("items").GetArrayLength());
        Assert.Equal(302, (await RunAsync()).GetProperty("code").GetInt32());
        Assert.Equal("response_limit", (await RunAsync()).GetProperty("error").GetString());
        Assert.Equal(6, calls);
    }
}
