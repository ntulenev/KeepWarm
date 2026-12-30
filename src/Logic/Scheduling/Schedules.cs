using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Logic;

/// <summary>
/// Serializes configuration changes while unrelated schedules keep running.
/// </summary>
public sealed class Schedules : ISchedules, IDisposable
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
    public Schedules(IScheduleRegistry registry, IStorage storage, IPolicy policy,
        IOptions<Limits> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _registry = registry;
        _storage = storage;
        _policy = policy;
        _limits = options.Value;
    }

    /// <inheritdoc/>
    public Snapshot Read() => _registry.Read();

    /// <inheritdoc/>
    public CapacityPreview Preview(IReadOnlyList<JobId> ids, JobSpec? draft)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var snapshot = Read();
        var jobs = snapshot.Jobs;
        if (draft != null)
        {
            Validate(jobs, ids.Count == 1 ? ids[0] : null, draft);
        }
        else
        {
            foreach (var job in jobs.Where(j => ids.Contains(j.Job.Id)))
            {
                Validate(jobs, job.Job.Id, job.Job.Spec);
            }
        }

        return CapacityPreview.Estimate(snapshot, _limits, ids, draft);
    }

    /// <inheritdoc/>
    public async Task<Receipt> ExecuteAsync(Change change, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(change);
        await _gate.WaitAsync(token);
        try
        {
            var snapshot = Read();
            var now = snapshot.Now;
            if (_approvals.Previous(change, now) is { } previous)
            {
                return previous;
            }

            var jobs = snapshot.Jobs;
            var view = jobs.FirstOrDefault(j => j.Job.Id == change.Id);
            var prior = view?.Job;
            var spec = change.Resolve(view);
            if (change.Action.Value == "remove")
            {
                _approvals.Require(change, spec, now);
                await SaveAsync(change, prior, null, token);
                return new(null, null);
            }

            if (change.Action.Value != "pause")
            {
                Validate(jobs, change.Id, spec);
            }

            if (spec.Payload.Method.Value != "GET" && (spec.Enabled || change.Action.Value == "run"))
            {
                _approvals.Require(change, spec, now);
            }

            if (change.Action.Value == "run")
            {
                var claim = _registry.Dispatch(prior!.Id)
                    ?? throw new RejectedException(RejectionCode.Busy);
                return _approvals.Remember(change, claim.Id, now);
            }
            var next = Definition.Schedule(view, spec, now, jobs, _limits.StaggerSeconds);
            await SaveAsync(change, prior, next, token);
            return new(Read().Jobs.First(j => j.Job.Id == next.Id), null);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<AuditEntry>> ChangesAsync(AuditSequence? before, CancellationToken token) =>
        _storage.ChangesAsync(before, token);

    /// <inheritdoc/>
    public async Task ImportAsync(IReadOnlyList<JobSpec> jobs, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        var specs = jobs.ToArray();
        await _gate.WaitAsync(token);
        try
        {
            var batch = SchedulePolicy.Import(Read().Jobs, _limits.Jobs, specs);
            foreach (var job in batch)
            {
                CheckDestination(job.Spec);
            }

            if (!await _storage.ImportAsync(batch, actor, token))
            {
                throw new RejectedException(RejectionCode.Conflict);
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

    private void Validate(IReadOnlyCollection<JobView> jobs, JobId? id, JobSpec spec)
    {
        SchedulePolicy.Validate(jobs, _limits.Jobs, id, spec);
        CheckDestination(spec);
    }

    private void CheckDestination(JobSpec spec)
    {
        if (!_policy.Allows(spec.Target.Address))
        {
            throw new InvalidFieldException("url", "Destination denied by host policy.");
        }
    }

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
                new(change.Action.Value), token))
            {
                throw new RejectedException(RejectionCode.Conflict);
            }

            _registry.Publish(next?.Id ?? prior!.Id, next, next?.InitialDue);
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
    private readonly IScheduleRegistry _registry;
    private readonly IStorage _storage;
    private readonly IPolicy _policy;
    private readonly Limits _limits;
}
