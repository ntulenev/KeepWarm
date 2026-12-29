using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class TestStorage : IStorage
{
    public Task<IReadOnlyList<Definition>> LoadAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<Definition>>([]);

    public Task<bool> CommitAsync(Definition? before, Definition? after,
        string actor, string action,
        CancellationToken token) => Task.FromResult(true);

    public Task<IReadOnlyList<AuditEntry>> ChangesAsync(long? before, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<AuditEntry>>([]);

    public Task<bool> ImportAsync(IReadOnlyList<Definition> jobs, string actor, CancellationToken token) =>
        Task.FromResult(true);
}
