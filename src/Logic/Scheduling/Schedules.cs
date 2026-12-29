using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using Microsoft.Extensions.Options;

namespace KeepWarm.Logic;

/// <summary>
/// Serializes configuration commits with dispatch while workers run independently.
/// </summary>
public sealed class Schedules : ISchedules, IScheduler, IDisposable
{
    /// <summary>
    /// Connects persistence to process-local execution.
    /// </summary>
    /// <param name="registry">
    /// Runtime state.
    /// </param>
    /// <param name="storage">
    /// Durable configuration.
    /// </param>
    /// <param name="policy">
    /// Destination policy.
    /// </param>
    /// <param name="options">
    /// Host limits.
    /// </param>
    public Schedules(IRegistry registry, IStorage storage, IPolicy policy,
        IOptions<Limits> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _registry = registry;
        _storage = storage;
        _policy = policy;
        _limit = options.Value.Jobs;
    }

    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken token)
    {
        var jobs = await _storage.LoadAsync(token);
        if (jobs.Count > _limit)
            throw new InvalidOperationException("Catalogue exceeds configured limit.");
        foreach (var job in jobs) _registry.Publish(job.Id, job);
    }

    /// <inheritdoc/>
    public Snapshot Read() => _registry.Read();

    /// <inheritdoc/>
    public async Task TickAsync(CancellationToken token)
    {
        await _gate.WaitAsync(token);
        try { _registry.Dispatch(); }
        finally { _gate.Release(); }
    }

    /// <inheritdoc/>
    public async Task<Receipt> ExecuteAsync(Change change, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(change);
        await _gate.WaitAsync(token);
        try
        {
            var jobs = Read().Jobs;
            var view = jobs.FirstOrDefault(j => j.Job.Id == change.Id);
            var prior = view?.Job;
            if (change.Id != null)
            {
                if (prior == null) throw new RejectedException("missing");
                if (change.Expected == null) throw new RejectedException("revision_required");
                if (change.Expected != prior.Revision) throw new RejectedException("stale");
            }
            else if (jobs.Length >= _limit) throw new RejectedException("limit");

            var spec = change.Action switch
            {
                "create" => change.Draft!,
                "resume" when prior is { Spec.Enabled: false } =>
                    prior.Spec with { Enabled = true },
                _ => throw new RejectedException("conflict")
            };
            if (!_policy.Allows(spec.Target.Address))
                throw new InvalidFieldException("url", "Destination denied by host policy.");
            if (jobs.Any(j => j.Job.Id != change.Id &&
                string.Equals(j.Job.Spec.Name.Value, spec.Name.Value,
                    StringComparison.OrdinalIgnoreCase)))
                throw new InvalidFieldException("name", "A job already uses this name.");
            var next = new Definition(change.Id ?? new(Guid.NewGuid()),
                new((prior?.Revision.Value ?? 0) + 1), spec);
            if (!await _storage.CommitAsync(prior, next, token))
                throw new RejectedException("conflict");
            _registry.Publish(next.Id, next);
            return new(next, null);
        }
        finally { _gate.Release(); }
    }

    /// <inheritdoc/>
    public void Dispose() => _gate.Dispose();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IRegistry _registry;
    private readonly IStorage _storage;
    private readonly IPolicy _policy;
    private readonly int _limit;
}
