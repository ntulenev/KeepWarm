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

internal sealed class TestStorage : IStorage
{
    public Task<IReadOnlyList<Definition>> LoadAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<Definition>>([]);

    public Task<bool> CommitAsync(Definition? before, Definition? after,
        CancellationToken token) => Task.FromResult(true);
}
