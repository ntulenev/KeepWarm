using System.Net;
using System.Net.Http.Json;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Outbound;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace KeepWarm.Tests;

public sealed class ChannelTestTests
{
    [Fact]
    public async Task OnlyAnAdministratorCanConfirmOneConfiguredChannelAsync()
    {
        using var target = new ChannelFixture();
        using var host = new Portal();
        using var configured = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            _ = services.AddSingleton<IHttpClientFactory>(target);
            _ = services.Configure<WebhookOptions>(options => options.Endpoint = new Uri("https://hook.example.test/"));
            _ = services.Configure<MessagingOptions>(options =>
            {
                options.ChatId = "fixture";
                options.TelegramToken = Guid.NewGuid().ToString("N");
            });
        }));
        using var client = configured.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        const string route = "/api/settings/notifications/test";
        var confirmed = new { channel = "webhook", confirmed = true };
        using var robot = ControlTests.Agent(host);
        Assert.Equal(HttpStatusCode.Forbidden, (await robot.PostAsJsonAsync(route, confirmed)).StatusCode);
        await AccessTests.BootstrapAsync(client);
        _ = (await client.PostAsJsonAsync("/api/session",
            new { loginName = "operator", password = host.Password })).EnsureSuccessStatusCode();
        await AccessTests.BootstrapAsync(client);
        var options = await client.GetStringAsync("/api/settings/alerts");
        Assert.Contains("telegram", options);
        Assert.DoesNotContain("hook.example.test", options);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(route,
            new { channel = "webhook", confirmed = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(route,
            new { channel = "smtp", confirmed = true })).StatusCode);
        Assert.Empty(target.Requests);
        var reply = await client.PostAsJsonAsync(route, confirmed);
        Assert.Contains("accepted", await reply.Content.ReadAsStringAsync());
        var (endpoint, payload) = Assert.Single(target.Requests);
        Assert.Equal("hook.example.test", endpoint.Host);
        Assert.Contains("KeepWarm channel test", payload);
        var receipts = Assert.IsType<ReceiptLog>(configured.Services.GetRequiredService<IReceipts>());
        Assert.Equal("accepted", receipts.Outcomes[DeliveryChannel.Webhook].Value);
        Assert.False(receipts.Outcomes.ContainsKey(DeliveryChannel.Telegram));
    }
}
