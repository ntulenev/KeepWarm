namespace KeepWarm.Models;

/// <summary>
/// Owns cadence, the active claim and retained health for a schedule.
/// </summary>
public sealed class Job
{
    /// <summary>
    /// Re-anchors an enabled configuration when loaded.
    /// </summary>
    /// <param name="definition">
    /// Durable settings.
    /// </param>
    /// <param name="now">
    /// Server time.
    /// </param>
    /// <param name="firstDue">
    /// Slot chosen before saving an enabled schedule.
    /// </param>
    public Job(Definition definition, DateTimeOffset now, DateTimeOffset? firstDue = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        State = new(definition, definition.Spec.Enabled ? firstDue ?? First(definition.Spec, now) : null, null, null, null, null, 0);
    }

    /// <summary>
    /// Immutable view of current schedule and health.
    /// </summary>
    public JobView State { get; private set; }

    /// <summary>
    /// Applies a committed configuration without replacing active work.
    /// </summary>
    /// <param name="updated">
    /// Versioned replacement.
    /// </param>
    /// <param name="now">
    /// Time of change.
    /// </param>
    /// <param name="firstDue">
    /// First slot reserved for the committed cadence.
    /// </param>
    public void Apply(Definition updated, DateTimeOffset now, DateTimeOffset? firstDue = null)
    {
        ArgumentNullException.ThrowIfNull(updated);
        if (updated.Id != State.Job.Id || updated.Revision.Value <= State.Job.Revision.Value)
        {
            throw new RejectedException(RejectionCode.Stale);
        }

        if (updated.ContinuesHealth(State.Job))
        {
            updated = updated with { HealthSince = State.Job.HealthSince };
        }
        else
        {
            updated = updated with { HealthSince = updated.Revision };
            _failures.Clear();
            State = State with { Latest = null, Success = null, Failure = null, Streak = 0 };
        }

        var next = updated.Spec.Enabled ? firstDue ?? NextDue(State, updated, now) : null;
        State = State with { Job = updated, Next = next };
    }

    /// <summary>
    /// Preserves the next due time when an edit leaves scheduling unchanged.
    /// </summary>
    /// <param name="current">
    /// Live job before the change.
    /// </param>
    /// <param name="updated">
    /// Proposed definition.
    /// </param>
    /// <param name="now">
    /// Anchor including any stagger.
    /// </param>
    public static DateTimeOffset? NextDue(JobView current, Definition updated, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(updated);
        var old = current.Job.Spec;
        var spec = updated.Spec;
        var keep = old.Payload == spec.Payload && old.Enabled == spec.Enabled &&
            old.Interval == spec.Interval && old.Timeout == spec.Timeout &&
            old.Target.Address.OriginalString == spec.Target.Address.OriginalString;
        return keep ? current.Next : First(spec, now);
    }

    /// <summary>
    /// Advances missed slots and claims at most one call.
    /// </summary>
    /// <param name="now">
    /// Server time.
    /// </param>
    /// <param name="available">
    /// Whether a worker is free.
    /// </param>
    /// <param name="manual">
    /// Whether to bypass cadence.
    /// </param>
    /// <param name="oldest">
    /// Earliest slot worth retaining.
    /// </param>
    /// <param name="maintenance">
    /// Suppression window for this portal.
    /// </param>
    /// <param name="skipped">
    /// Records a skipped slot.
    /// </param>
    /// <param name="series">
    /// Optional recurring suppression.
    /// </param>
    /// <returns>
    /// Accepted work or null.
    /// </returns>
    public Attempt? Claim(DateTimeOffset now, bool available, bool manual,
        DateTimeOffset oldest, Action<Run> skipped, Maintenance? maintenance = null,
        MaintenanceSeries? series = null)
    {
        ArgumentNullException.ThrowIfNull(skipped);
        bool Suppressed(DateTimeOffset instant)
        {
            return maintenance?.Includes(instant) == true || series?.Includes(instant) == true;
        }

        DateTimeOffset? due = null;
        if (!manual)
        {
            if (State.Next is not { } next || next > now)
            {
                return null;
            }

            var step = TimeSpan.FromSeconds(State.Job.Spec.Interval.Seconds);
            var count = (now - next).Ticks / step.Ticks;
            due = next.AddTicks(step.Ticks * count);
            State = State with { Next = due + step };
            for (var slot = due.Value - step; slot >= next && slot >= oldest; slot -= step)
            {
                skipped(Run.Create(State.Job, new(Guid.NewGuid()), slot, null,
                    Suppressed(slot) ? "maintenance" : "delayed"));
            }
            if (Suppressed(due.Value) || Suppressed(now))
            {
                skipped(Run.Create(State.Job, new(Guid.NewGuid()), due, null, "maintenance"));
                return null;
            }
        }
        if (State.Active != null || !available)
        {
            if (!manual)
            {
                skipped(Run.Create(State.Job, new(Guid.NewGuid()), due, null,
                    State.Active != null ? "busy" : "capacity"));
            }

            return null;
        }
        var claim = new Attempt(new(Guid.NewGuid()), State.Job, due, now);
        State = State with { Active = Run.Create(State.Job, claim.Id, due, now) };
        return claim;
    }

    /// <summary>
    /// Finalises only the matching claim and updates lifetime health.
    /// </summary>
    /// <param name="id">
    /// Accepted run.
    /// </param>
    /// <param name="result">
    /// Safe outcome.
    /// </param>
    /// <param name="now">
    /// Completion time.
    /// </param>
    /// <param name="maintenance">
    /// Suppression window for the portal where the claim originated.
    /// </param>
    /// <param name="series">
    /// Optional repeating rule for the original portal.
    /// </param>
    /// <returns>
    /// Newly completed record or null for a duplicate.
    /// </returns>
    public Run? Finish(RunId id, Result result, DateTimeOffset now,
        Maintenance? maintenance = null, MaintenanceSeries? series = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (State.Active is not { } active || id != active.Id)
        {
            return null;
        }

        // A wall clock adjustment must not strand an active claim.
        if (now < active.Start)
        {
            now = active.Start.Value;
        }
        var current = active.Revision.Value >= State.Job.HealthSince.Value;
        var recovered = current && State.Streak > 0 && result.Error == null;
        var run = active.Complete(now, result, recovered) with
        {
            InMaintenance = (maintenance != null && maintenance.Portal == active.Portal &&
                maintenance.Includes(now)) || (series != null && series.Portal == active.Portal && series.Includes(now))
        };
        State = State with { Active = null };
        if (!current)
        {
            return run;
        }

        if (run.Outcome.Value == RunOutcome.SUCCESS)
        {
            _failures.Clear();
            State = State with { Success = now, Streak = 0, Latest = run };
        }

        if (run.Outcome.Value == RunOutcome.FAILURE)
        {
            _failures.Enqueue(now.UtcTicks);
            State = State with { Failure = now, Streak = _failures.Count, Latest = run };
        }

        return run;
    }

    /// <summary>
    /// Restores retained health without disturbing cadence or claims.
    /// </summary>
    /// <param name="health">
    /// Previous job health.
    /// </param>
    public void Restore(Health health)
    {
        ArgumentNullException.ThrowIfNull(health);
        if (health.Job != State.Job.Id || health.Latest?.JobId != State.Job.Id ||
            health.Latest.Revision.Value < State.Job.HealthSince.Value ||
            health.Latest.Revision.Value > State.Job.Revision.Value ||
            health.Latest.Outcome.Value is not (RunOutcome.SUCCESS or RunOutcome.FAILURE) ||
            health.FailureTicks.IsDefault || State.Active != null)
        {
            throw new ArgumentException("Incompatible job history.", nameof(health));
        }

        var previous = DateTimeOffset.MinValue.UtcTicks;
        foreach (var tick in health.FailureTicks)
        {
            if (tick < previous || tick > health.Latest.Time.UtcTicks ||
                tick <= health.Success?.UtcTicks)
            {
                throw new ArgumentException("Invalid failure history.", nameof(health));
            }
            previous = tick;
        }
        _failures.Clear();
        foreach (var ticks in health.FailureTicks)
        {
            _failures.Enqueue(ticks);
        }

        State = State with
        {
            Latest = health.Latest,
            Success = health.Success,
            Failure = health.Failure,
            Streak = _failures.Count
        };
    }

    /// <summary>
    /// Hides stale lifetime values past the retention window.
    /// </summary>
    /// <param name="cutoff">
    /// Earliest valid timestamp.
    /// </param>
    public void Expire(DateTimeOffset cutoff)
    {
        while (_failures.TryPeek(out var oldest) && oldest < cutoff.UtcTicks)
        {
            _ = _failures.Dequeue();
        }

        if (State.Streak != _failures.Count)
        {
            State = State with { Streak = _failures.Count };
        }

        if (State.Success < cutoff)
        {
            State = State with { Success = null };
        }

        if (State.Failure < cutoff)
        {
            State = State with { Failure = null };
        }

        if (State.Latest?.Time < cutoff)
        {
            State = State with { Latest = null };
        }
    }

    private static DateTimeOffset? First(JobSpec spec, DateTimeOffset now) =>
        spec.Enabled ? now.AddSeconds(spec.Interval.Seconds) : null;

    private readonly Queue<long> _failures = new();
}
