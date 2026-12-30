using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.InMemory;

/// <summary>
/// Coordinates atomic updates across jobs, dispatch, history and maintenance.
/// </summary>
public sealed class Registry : IRegistry
{
    /// <summary>
    /// Starts an empty process instance.
    /// </summary>
    /// <param name="clock">
    /// Server clock.
    /// </param>
    /// <param name="options">
    /// Execution limits.
    /// </param>
    public Registry(TimeProvider clock, IOptions<Limits> options)
        : this(clock, new JobCatalogue((options ?? throw new ArgumentNullException(nameof(options))).Value.StaggerSeconds),
            new JobDispatch(options.Value.Workers),
            new RunBuffer(options.Value.History, (clock ?? throw new ArgumentNullException(nameof(clock))).GetUtcNow()),
            new WindowCalendar())
    {
    }

    /// <summary>
    /// Composes private state sharing a single synchronization boundary.
    /// </summary>
    /// <param name="clock">
    /// Server clock.
    /// </param>
    /// <param name="jobs">
    /// Catalogue owned by this registry.
    /// </param>
    /// <param name="queue">
    /// Bounded worker dispatch.
    /// </param>
    /// <param name="runs">
    /// History and pending metrics initialized at startup.
    /// </param>
    /// <param name="windows">
    /// Portal maintenance calendar.
    /// </param>
    internal Registry(TimeProvider clock, IJobCatalogue jobs, IJobDispatch queue, IRunBuffer runs,
        IWindowCalendar windows)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        _start = _heartbeat = runs.Coverage;
        _jobs = jobs;
        _queue = queue;
        _runs = runs;
        _windows = windows;
    }

    /// <inheritdoc/>
    public void Publish(JobId id, Definition? value, DateTimeOffset? firstDue = null)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            _jobs.Apply(id, value, now, firstDue);
        }
    }

    /// <inheritdoc/>
    public void SetPendingChange(JobId id, bool pending)
    {
        lock (_gate)
        {
            _jobs.Mark(id, pending);
        }
    }

    /// <inheritdoc/>
    public Snapshot Read()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            Prune(now);
            return new(_instance, _start, now, _heartbeat, _runs.Coverage,
                _jobs.Read(), _runs.Read(), _windows.Read())
            {
                Series = _windows.Series,
                CalendarVersion = _windows.Version
            };
        }
    }

    /// <inheritdoc/>
    public Attempt? Dispatch(JobId? manual = null)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            Prune(now);
            if (_queue.Stopped)
            {
                return null;
            }

            if (manual is { } id)
            {
                return _jobs.Find(id) is { } job ? Enqueue(job, now, true) : null;
            }

            _heartbeat = now;
            _jobs.Rotate(job => Enqueue(job, now, false) != null);
            return null;
        }
    }

    private Attempt? Enqueue(Job job, DateTimeOffset now, bool manual)
    {
        if (_jobs.Changing(job.State.Job.Id))
        {
            return null;
        }

        var attempt = job.Claim(now, _queue.Available, manual, _runs.Policy.Cutoff(now),
            _runs.Append, _windows.Find(job.State.Job.Spec.Portal), _windows.Recurring(job.State.Job.Spec.Portal));
        if (attempt != null)
        {
            _queue.Accept(attempt);
        }

        return attempt;
    }

    /// <inheritdoc/>
    public ValueTask<Attempt> TakeAsync(CancellationToken token) =>
        _queue.TakeAsync(token);

    /// <inheritdoc/>
    public void Finish(Attempt attempt, Result result)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        lock (_gate)
        {
            if (_jobs.Find(attempt.Job.Id) is not { } job)
            {
                return;
            }

            var now = _clock.GetUtcNow();
            job.Expire(_runs.Policy.Cutoff(now));
            var window = _windows.Find(attempt.Job.Spec.Portal);
            var series = _windows.Recurring(attempt.Job.Spec.Portal);
            if (job.Finish(attempt.Id, result, now, window, series) is not { } run)
            {
                return;
            }

            _queue.Release();
            _runs.Append(run);
        }
    }

    /// <inheritdoc/>
    public void StopDispatch()
    {
        lock (_gate)
        {
            _queue.Stop(pending => Finish(pending, new(null, RunError.CANCELLED, 0)));
        }
    }

    /// <inheritdoc/>
    public void Configure(Retention policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        lock (_gate)
        {
            _runs.Policy = policy;
            Prune(_clock.GetUtcNow());
        }
    }

    /// <inheritdoc/>
    public void Restore(Health health)
    {
        ArgumentNullException.ThrowIfNull(health);
        lock (_gate)
        {
            _jobs.Find(health.Job)?.Restore(health);
        }
    }

    /// <inheritdoc/>
    public ValueTask<Run> DequeueAsync(CancellationToken token) =>
        _runs.DequeueAsync(token);

    /// <inheritdoc/>
    public bool TryDequeue(out Run? item) => _runs.TryDequeue(out item);

    /// <inheritdoc/>
    public int Pending => _runs.Pending;

    /// <inheritdoc/>
    public HistoryLoss Loss => _runs.Loss;

    /// <inheritdoc/>
    public void ConfirmLoss(HistoryLoss expected, HistoryLoss saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        lock (_gate)
        {
            _runs.ConfirmLoss(expected, saved);
        }
    }

    /// <inheritdoc/>
    public void SetWindow(PortalName portal, Maintenance? window)
    {
        lock (_gate)
        {
            _windows.Set(portal, window);
        }
    }

    /// <inheritdoc/>
    public void SetSeries(MaintenanceSeries series)
    {
        lock (_gate)
        {
            _windows.SetSeries(series);
        }
    }

    /// <inheritdoc/>
    public ImmutableArray<PortalName> ActiveSeries()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            return [.. _windows.Series.Where(s => s.Includes(now)).Select(s => s.Portal)];
        }
    }

    private void Prune(DateTimeOffset now)
    {
        var cutoff = _runs.Policy.Cutoff(now);
        _jobs.Expire(cutoff);
        _runs.Expire(cutoff);
    }

    private readonly IJobCatalogue _jobs;
    private readonly IJobDispatch _queue;
    private readonly IRunBuffer _runs;
    private readonly IWindowCalendar _windows;
    private readonly InstanceId _instance = new(Guid.NewGuid());
    private readonly DateTimeOffset _start;
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private DateTimeOffset _heartbeat;
}
