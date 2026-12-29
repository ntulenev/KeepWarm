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
                _ = _jobs.Remove(id);
            }
            else if (_jobs.TryGetValue(id, out var job))
            {
                job.Apply(value, now);
            }
            else
            {
                _jobs.Add(id, new Job(value, now));
            }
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

            if (manual == null)
            {
                _heartbeat = now;
            }

            foreach (var (id, job) in _jobs)
            {
                if (manual != null && id != manual)
                {
                    continue;
                }

                var attempt = job.Claim(now, _active < _limits.Workers,
                    manual != null, _policy.Cutoff(now), Append,
                    _windows.GetValueOrDefault(job.State.Job.Spec.Portal));
                if (attempt == null)
                {
                    continue;
                }

                _active++;
                if (!_queue.Writer.TryWrite(attempt))
                {
                    throw new InvalidOperationException("Worker capacity exceeded.");
                }

                if (manual != null)
                {
                    return attempt;
                }
            }
            return null;
        }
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
            if (_jobs[attempt.Job.Id].Finish(attempt.Id, result,
                _clock.GetUtcNow()) is not { } run)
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
                Finish(pending, new(null, "cancelled", 0));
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
    private readonly Dictionary<JobId, Job> _jobs = [];
    private readonly SortedSet<Run> _history = new(Comparer<Run>.Create((a, b) =>
        a.Time == b.Time ? a.Id.Value.CompareTo(b.Id.Value) : a.Time.CompareTo(b.Time)));
    private DateTimeOffset _heartbeat;
    private DateTimeOffset _coverage;
    private int _active;
    private bool _stopped;
}
