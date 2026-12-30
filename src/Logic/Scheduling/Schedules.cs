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
            if (ids.Count == 0 && jobs.Length >= _limits.Jobs)
            {
                throw new RejectedException(RejectionCode.Limit);
            }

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
            if (change.Id != null)
            {
                if (prior == null)
                {
                    throw new RejectedException(RejectionCode.Missing);
                }

                if (change.Expected != prior.Revision)
                {
                    throw new RejectedException(RejectionCode.Stale);
                }
            }
            else if (jobs.Length >= _limits.Jobs)
            {
                throw new RejectedException(RejectionCode.Limit);
            }

            if (change.Action.Value == "remove" && prior != null)
            {
                if (prior.Spec.Enabled || view!.Active != null)
                {
                    throw new RejectedException(RejectionCode.PauseAndWait);
                }

                _approvals.Require(change, prior.Spec, now);
                await SaveAsync(change, prior, null, token);
                return new(null, null);
            }
            var spec = change.Action.Value switch
            {
                "create" or "edit" when change.Draft != null => change.Draft,
                "run" when prior != null => prior.Spec,
                "pause" when prior is { Spec.Enabled: true } =>
                    prior.Spec with { Enabled = false },
                "resume" when prior is { Spec.Enabled: false } =>
                    prior.Spec with { Enabled = true },
                _ => throw new RejectedException(RejectionCode.Conflict)
            };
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
            var next = new Definition(change.Id ?? new(Guid.NewGuid()),
                new((prior?.Revision.Value ?? 0) + 1), spec);
            if (spec.Enabled)
            {
                var anchor = CapacityPreview.Anchor(next, now, jobs, _limits.StaggerSeconds);
                var reset = prior == null || !prior.Spec.Enabled ||
                    spec.Interval != prior.Spec.Interval || !next.ContinuesHealth(prior);
                next = next with
                {
                    CadenceSince = reset ? next.Revision : prior!.CadenceSince,
                    FirstExpected = !reset ? prior!.FirstExpected : view == null
                        ? new Job(next, anchor).State.Next
                        : Job.NextDue(view, next, anchor)
                };
            }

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
            var current = Read().Jobs;
            if (specs.Length == 0 || specs.Length > _limits.Jobs - current.Length)
            {
                throw new RejectedException(RejectionCode.Limit);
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

    private void Validate(IEnumerable<JobView> jobs, JobId? id, JobSpec spec)
    {
        if (!_policy.Allows(spec.Target.Address))
        {
            throw new InvalidFieldException("url", "Destination denied by host policy.");
        }

        if (jobs.Any(j => j.Job.Id != id &&
            string.Equals(j.Job.Spec.Name.Value, spec.Name.Value, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidFieldException("name", "A job already uses this name.");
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

            var firstDue = next != null && next.CadenceSince == next.Revision ? next.FirstExpected : null;
            _registry.Publish(next?.Id ?? prior!.Id, next, firstDue);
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
