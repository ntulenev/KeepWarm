using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Logic;

/// <summary>
/// Serializes configuration changes while unrelated schedules keep running.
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
    /// <param name="history">
    /// Restores retained health before accepting work.
    /// </param>
    /// <param name="portals">
    /// Maintenance windows restored before dispatch.
    /// </param>
    public Schedules(IRegistry registry, IStorage storage, IPolicy policy,
        IOptions<Limits> options, IMetricPipeline history, IPortalSettings portals)
    {
        ArgumentNullException.ThrowIfNull(options);
        _registry = registry;
        _storage = storage;
        _policy = policy;
        _limit = options.Value.Jobs;
        _history = history;
        _portals = portals;
    }

    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken token)
    {
        var jobs = await _storage.LoadAsync(token);
        if (jobs.Count > _limit)
        {
            throw new InvalidOperationException("Catalogue exceeds configured limit.");
        }

        foreach (var job in jobs)
        {
            _registry.Publish(job.Id, job);
        }
        await _portals.InitializeAsync(token);
        await _history.InitializeAsync(token);
    }

    /// <inheritdoc/>
    public Snapshot Read() => _registry.Read();

    /// <inheritdoc/>
    public Task TickAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _ = _registry.Dispatch();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task<Receipt> ExecuteAsync(Change change, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(change);
        await _gate.WaitAsync(token);
        try
        {
            if (change.Id != null && change.Expected == null)
            {
                throw new RejectedException("revision_required");
            }

            var snapshot = Read();
            var now = snapshot.Now;
            if (_approvals.Previous(change, now) is { } previous)
            {
                return previous;
            }

            var jobs = snapshot.Jobs;
            var view = jobs.FirstOrDefault(j => j.Job.Id == change.Id);
            var prior = view?.Job;
            if (change.Id != null)
            {
                if (prior == null)
                {
                    throw new RejectedException("missing");
                }

                if (change.Expected != prior.Revision)
                {
                    throw new RejectedException("stale");
                }
            }
            else if (jobs.Length >= _limit)
            {
                throw new RejectedException("limit");
            }

            if (change.Action == "remove" && prior != null)
            {
                if (prior.Spec.Enabled || view!.Active != null)
                {
                    throw new RejectedException("pause_and_wait");
                }

                _approvals.Require(change, prior.Spec, now);
                await SaveAsync(change, prior, null, token);
                return new(null, null);
            }
            var spec = change.Action switch
            {
                "create" or "edit" when change.Draft != null => change.Draft,
                "run" when prior != null => prior.Spec,
                "pause" when prior is { Spec.Enabled: true } =>
                    prior.Spec with { Enabled = false },
                "resume" when prior is { Spec.Enabled: false } =>
                    prior.Spec with { Enabled = true },
                _ => throw new RejectedException("conflict")
            };
            if (change.Action != "pause" && !_policy.Allows(spec.Target.Address))
            {
                throw new InvalidFieldException("url", "Destination denied by host policy.");
            }

            if (jobs.Any(j => j.Job.Id != change.Id &&
                string.Equals(j.Job.Spec.Name.Value, spec.Name.Value,
                    StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidFieldException("name", "A job already uses this name.");
            }

            if (spec.Payload.Method != "GET" && (spec.Enabled || change.Action == "run"))
            {
                _approvals.Require(change, spec, now);
            }

            if (change.Action == "run")
            {
                var claim = _registry.Dispatch(prior!.Id)
                    ?? throw new RejectedException("busy");
                return _approvals.Remember(change, claim.Id, now);
            }
            var next = new Definition(change.Id ?? new(Guid.NewGuid()),
                new((prior?.Revision.Value ?? 0) + 1), spec);
            await SaveAsync(change, prior, next, token);
            return new(Read().Jobs.First(j => j.Job.Id == next.Id), null);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<AuditEntry>> ChangesAsync(long? before, CancellationToken token) =>
        _storage.ChangesAsync(before, token);

    /// <inheritdoc/>
    public async Task ImportAsync(IReadOnlyList<JobSpec> jobs, string actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        var specs = jobs.ToArray();
        await _gate.WaitAsync(token);
        try
        {
            var current = Read().Jobs;
            if (specs.Length == 0 || specs.Length > _limit - current.Length)
            {
                throw new RejectedException("limit");
            }

            var names = current.Select(j => j.Job.Spec.Name.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var batch = new List<Definition>();
            foreach (var spec in specs)
            {
                if (!_policy.Allows(spec.Target.Address))
                {
                    throw new InvalidFieldException("url", "Destination denied by host policy.");
                }

                if (!names.Add(spec.Name.Value))
                {
                    throw new InvalidFieldException("name", "Name already used. No jobs imported.");
                }

                batch.Add(new(new(Guid.NewGuid()), new(1), spec with { Enabled = false }));
            }

            if (!await _storage.ImportAsync(batch, actor, token))
            {
                throw new RejectedException("conflict");
            }

            foreach (var job in batch)
            {
                _registry.Publish(job.Id, job);
            }
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _gate.Dispose();

    private async Task SaveAsync(Change change, Definition? prior, Definition? next,
        CancellationToken token)
    {
        if (prior != null)
        {
            _registry.SetPendingChange(prior.Id, true);
        }

        try
        {
            if (!await _storage.CommitAsync(prior, next, change.ActorLabel,
                change.Action, token))
            {
                throw new RejectedException("conflict");
            }

            _registry.Publish(next?.Id ?? prior!.Id, next);
        }
        finally
        {
            if (prior != null)
            {
                _registry.SetPendingChange(prior.Id, false);
            }
        }
    }

    private readonly Approvals _approvals = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IMetricPipeline _history;
    private readonly IPortalSettings _portals;
    private readonly IRegistry _registry;
    private readonly IStorage _storage;
    private readonly IPolicy _policy;
    private readonly int _limit;
}
