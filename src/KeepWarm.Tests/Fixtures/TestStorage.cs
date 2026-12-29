using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class TestStorage : IStorage
{
    public Task<IReadOnlyList<Definition>> LoadAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<Definition>>([]);

    public Task<bool> CommitAsync(Definition? before, Definition? after,
        CancellationToken token) => Task.FromResult(true);
}
