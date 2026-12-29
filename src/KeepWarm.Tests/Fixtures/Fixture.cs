using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Outbound;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace KeepWarm.Tests;

internal sealed class Fixture : IAsyncDisposable
{
    internal static async Task<Fixture> StartAsync(RequestDelegate respond)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.Run(respond);
        await app.StartAsync();
        return new Fixture(app);
    }

    private Fixture(WebApplication app) => _app = app;

    internal string Url => _app.Urls.Single();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private readonly WebApplication _app;
}
