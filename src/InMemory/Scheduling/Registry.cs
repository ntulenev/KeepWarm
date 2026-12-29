using System.Threading.Channels;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.InMemory;

/// <summary>
/// Owns the live catalogue and bounded, time-ordered history.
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
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(options);
        _clock = clock;
        _limits = options.Value;
        _start = _heartbeat = _coverage = clock.GetUtcNow();
        _queue = Channel.CreateBounded<Attempt>(_limits.Workers);
        _pending = Channel.CreateBounded<Run>(_limits.History);
        _policy = new(1, _start, DateTimeOffset.UnixEpoch);
    }

    /// <inheritdoc/>
    public void Publish(JobId id, Definition? value)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            if (value != null && value.Id != id)
            {
                throw new ArgumentException("Mismatched schedule identifier.", nameof(value));
            }

            if (value == null)
            {
                if (_jobs.TryGetValue(id, out var removed))
                {
                    if (removed.State.Active != null)
                    {
                        throw new InvalidOperationException("Cannot remove a running job.");
                    }

                    _ = _jobs.Remove(id);
                    _ = _rotation.Remove(removed);
                }
            }
            else if (_jobs.TryGetValue(id, out var job))
            {
                job.Apply(value, Anchor(value, now));
            }
            else
            {
                var created = new Job(value, Anchor(value, now));
                _jobs.Add(id, created);
                _ = _rotation.AddLast(created);
            }
        }
    }

    /// <inheritdoc/>
    public void SetPendingChange(JobId id, bool pending)
    {
        lock (_gate)
        {
            _ = pending ? _changing.Add(id) : _changing.Remove(id);
        }
    }

    /// <inheritdoc/>
    public Snapshot Read()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            Prune(now);
            return new(_instance, _start, now, _heartbeat, _coverage,
                [.. _jobs.Values.Select(j => j.State)], [.. _history], [.. _windows.Values]);
        }
    }

    /// <inheritdoc/>
    public Attempt? Dispatch(JobId? manual = null)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            Prune(now);
            if (_stopped)
            {
                return null;
            }

            if (manual is { } id)
            {
                return _jobs.TryGetValue(id, out var job) ? Enqueue(job, now, true) : null;
            }

            _heartbeat = now;
            // Visit each job once. Scheduled starts go behind jobs that missed capacity.
            var node = _rotation.First;
            for (var remaining = _rotation.Count; remaining > 0 && node != null; remaining--)
            {
                var current = node;
                node = node.Next;
                if (Enqueue(current.Value, now, false) != null)
                {
                    _rotation.Remove(current);
                    _rotation.AddLast(current);
                }
            }

            return null;
        }
    }

    private Attempt? Enqueue(Job job, DateTimeOffset now, bool manual)
    {
        if (_changing.Contains(job.State.Job.Id))
        {
            return null;
        }

        var attempt = job.Claim(now, _active < _limits.Workers, manual, _policy.Cutoff(now),
            Append, _windows.GetValueOrDefault(job.State.Job.Spec.Portal));
        if (attempt != null)
        {
            _active++;
            if (!_queue.Writer.TryWrite(attempt))
            {
                throw new InvalidOperationException("Worker capacity exceeded.");
            }
        }

        return attempt;
    }

    /// <inheritdoc/>
    public ValueTask<Attempt> TakeAsync(CancellationToken token) =>
        _queue.Reader.ReadAsync(token);

    /// <inheritdoc/>
    public void Finish(Attempt attempt, Result result)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        lock (_gate)
        {
            if (!_jobs.TryGetValue(attempt.Job.Id, out var job))
            {
                return;
            }

            var now = _clock.GetUtcNow();
            job.Expire(_policy.Cutoff(now));
            var window = _windows.GetValueOrDefault(attempt.Job.Spec.Portal);
            if (job.Finish(attempt.Id, result, now, window) is not { } run)
            {
                return;
            }

            _active--;
            Append(run);
        }
    }

    /// <inheritdoc/>
    public void StopDispatch()
    {
        lock (_gate)
        {
            _stopped = true;
            while (_queue.Reader.TryRead(out var pending))
            {
                Finish(pending, new(null, RunError.CANCELLED, 0));
            }
        }
    }

    /// <inheritdoc/>
    public void Configure(Retention policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        lock (_gate)
        {
            _policy = policy;
            Prune(_clock.GetUtcNow());
        }
    }

    /// <inheritdoc/>
    public void Restore(Health health)
    {
        ArgumentNullException.ThrowIfNull(health);
        lock (_gate)
        {
            if (_jobs.TryGetValue(health.Job, out var job))
            {
                job.Restore(health);
            }
        }
    }

    /// <inheritdoc/>
    public ValueTask<Run> DequeueAsync(CancellationToken token) =>
        _pending.Reader.ReadAsync(token);

    /// <inheritdoc/>
    public bool TryDequeue(out Run? item) => _pending.Reader.TryRead(out item);

    /// <inheritdoc/>
    public int Pending => _pending.Reader.Count;

    /// <inheritdoc/>
    public long Dropped => Interlocked.Read(ref _dropped);

    /// <inheritdoc/>
    public void SetWindow(PortalName portal, Maintenance? window)
    {
        lock (_gate)
        {
            if (window != null && window.Portal != portal)
            {
                throw new ArgumentException("Window belongs to a different portal.", nameof(window));
            }

            if (window == null)
            {
                _ = _windows.Remove(portal);
            }
            else
            {
                _windows[portal] = window;
            }
        }
    }

    private DateTimeOffset Anchor(Definition job, DateTimeOffset now)
    {
        if (!job.Spec.Enabled || _limits.StaggerSeconds == 0)
        {
            return now;
        }

        var interval = job.Spec.Interval.Seconds;
        var phases = _jobs.Values.Select(j => j.State)
            .Where(s => s.Job.Id != job.Id && s.Next.HasValue && s.Job.Spec.Interval == job.Spec.Interval)
            .Select(s => (((s.Next!.Value - now).TotalSeconds % interval) + interval) % interval)
            .Order().ToArray();
        if (phases.Length == 0)
        {
            return now;
        }

        var spacing = Math.Min(_limits.StaggerSeconds, (double)interval / (phases.Length + 1));
        var best = 0d;
        var largest = 0d;
        const int halves = 2;
        for (var i = 0; i < phases.Length; i++)
        {
            var end = i + 1 < phases.Length ? phases[i + 1] : phases[0] + interval;
            var gap = end - phases[i];
            if (gap > largest)
            {
                largest = gap;
                best = (phases[i] + Math.Min(spacing, gap / halves)) % interval;
            }
        }

        return now.AddSeconds(best);
    }

    private void Append(Run run)
    {
        if (!_pending.Writer.TryWrite(run))
        {
            _ = Interlocked.Increment(ref _dropped);
        }

        _ = _history.Add(run);
        if (_history.Count <= Math.Min(RECENT, _limits.History))
        {
            return;
        }

        var first = _history.Min!;
        _ = _history.Remove(first);
        if (_coverage <= first.Time)
        {
            _coverage = first.Time.AddTicks(1);
        }
    }

    private void Prune(DateTimeOffset now)
    {
        var cutoff = _policy.Cutoff(now);
        foreach (var job in _jobs.Values)
        {
            job.Expire(cutoff);
        }

        while (_history.Min is { } first && first.Time < cutoff)
        {
            _ = _history.Remove(first);
        }
    }

    private const int RECENT = 256;
    private readonly Channel<Run> _pending;
    private readonly Dictionary<PortalName, Maintenance> _windows = [];
    private Retention _policy;
    private long _dropped;
    private readonly Guid _instance = Guid.NewGuid();
    private readonly DateTimeOffset _start;
    private readonly TimeProvider _clock;
    private readonly Limits _limits;
    private readonly Lock _gate = new();
    private readonly Channel<Attempt> _queue;
    private readonly HashSet<JobId> _changing = [];
    private readonly Dictionary<JobId, Job> _jobs = [];
    private readonly LinkedList<Job> _rotation = new();
    private readonly SortedSet<Run> _history = new(Comparer<Run>.Create((a, b) =>
        a.Time == b.Time ? a.Id.Value.CompareTo(b.Id.Value) : a.Time.CompareTo(b.Time)));
    private DateTimeOffset _heartbeat;
    private DateTimeOffset _coverage;
    private int _active;
    private bool _stopped;
}
