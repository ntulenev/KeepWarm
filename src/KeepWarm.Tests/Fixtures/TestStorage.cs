using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class TestStorage : IStorage
{
    internal Task<bool> Write { get; set; } = Task.FromResult(true);

    public Task<IReadOnlyList<Definition>> LoadAsync(CancellationToken token) =>
        Task.FromResult<IReadOnlyList<Definition>>([]);

    public Task<bool> CommitAsync(Definition? before, Definition? after,
        AuditActor actor, AuditAction action,
        CancellationToken token) => Write.WaitAsync(token);

    public Task<IReadOnlyList<AuditEntry>> ChangesAsync(AuditSequence? before, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<AuditEntry>>([]);

    public Task<bool> ImportAsync(IReadOnlyList<Definition> jobs, AuditActor actor, CancellationToken token) =>
        Write.WaitAsync(token);
}
