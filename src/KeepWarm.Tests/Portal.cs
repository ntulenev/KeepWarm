using System.Security.Cryptography;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Outbound;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;

namespace KeepWarm.Tests;

internal sealed class Portal : WebApplicationFactory<Program>
{
    internal string Password { get; } = Guid.NewGuid().ToString();
    internal string Key { get; } = Guid.NewGuid().ToString();
    internal bool Invalid { get; init; }

    internal HttpClient Browser() => CreateClient(new()
    {
        BaseAddress = new Uri("https://localhost")
    });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Database:ConnectionString", "Host=unused");
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IStorage, TestStorage>();
            services.AddSingleton<IPolicy, FixturePolicy>();
            services.AddSingleton<IConnector, FixturePolicy>();
        });
        builder.UseSetting("Access:Admins:operator",
            Invalid ? "invalid" : new PasswordHasher<string>().HashPassword("", Password));
        builder.UseSetting("Access:Tokens:robot",
            Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Key))));
    }
}
