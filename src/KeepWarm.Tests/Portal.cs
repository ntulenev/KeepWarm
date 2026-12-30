using KeepWarm.Abstractions.Ports;
using KeepWarm.Outbound;
using KeepWarm.Security;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace KeepWarm.Tests;

internal sealed class Portal : WebApplicationFactory<Program>
{
    internal string Password { get; } = Guid.NewGuid().ToString();
    internal string Reader { get; } = Guid.NewGuid().ToString();
    internal string Key { get; } = Guid.NewGuid().ToString();

    internal HttpClient Browser() => CreateClient(new()
    {
        BaseAddress = new Uri("https://localhost")
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _ = builder.UseSetting("Limits:ResponseBytes", "64");
        _ = builder.UseSetting("Database:ConnectionString", "Host=unused");
        _ = builder.ConfigureServices(services =>
        {
            _ = services.AddSingleton<IStorage, TestStorage>();
            _ = services.AddSingleton<IMonitoringStore, TestMonitoringStore>();
            _ = services.AddSingleton<IReceipts, ReceiptLog>();
            _ = services.AddSingleton<ITestArchive, TestArchive>();
            _ = services.AddSingleton<IArchive>(sp => sp.GetRequiredService<ITestArchive>());
            _ = services.AddSingleton<IPortalStore>(sp => sp.GetRequiredService<ITestArchive>());
            _ = services.AddSingleton<INotificationOutbox>(sp => sp.GetRequiredService<ITestArchive>());
            _ = services.AddSingleton<IPolicy, FixturePolicy>();
            _ = services.AddSingleton<IConnector, FixturePolicy>();
        });
        _ = builder.UseSetting("Access:Admins:operator",
            new PasswordHasher<string>().HashPassword("", Password));
        _ = builder.UseSetting("Access:Permissions:robot:0", "run");
        _ = builder.UseSetting("Access:Permissions:robot:1", "manage");
        _ = builder.UseSetting("Access:Tokens:reader", Credentials.Digest(Reader));
        _ = builder.UseSetting("Access:Tokens:robot", Credentials.Digest(Key));
    }
}
