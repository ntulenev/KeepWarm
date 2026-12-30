namespace KeepWarm.Models;

/// <summary>
/// An explicit maintenance window, a relative duration, or a request to clear it.
/// </summary>
public sealed record MaintenancePlan
{
    /// <summary>
    /// Validates the combination of relative and absolute times.
    /// </summary>
    /// <param name="starts">
    /// Optional absolute start.
    /// </param>
    /// <param name="ends">
    /// Absolute end. Omit both times to clear a window.
    /// </param>
    /// <param name="durationMinutes">
    /// Positive whole minutes for a relative window.
    /// </param>
    /// <param name="announce">
    /// Whether the window dates may appear on public services.
    /// </param>
    public MaintenancePlan(DateTimeOffset? starts, DateTimeOffset? ends, int? durationMinutes = null,
        bool announce = false)
    {
        if (durationMinutes != null && (durationMinutes < 1 || starts != null || ends != null))
        {
            throw InvalidDuration();
        }

        if (starts != null && (ends == null || starts >= ends))
        {
            throw new InvalidFieldException("ends", "The end must follow the start.");
        }

        _announce = announce;
        _starts = starts;
        _ends = ends;
        _durationMinutes = durationMinutes;
    }

    /// <summary>
    /// Resolves the window and verifies that the affected portal exists.
    /// </summary>
    /// <param name="portal">
    /// Portal being maintained.
    /// </param>
    /// <param name="snapshot">
    /// Current schedules and time.
    /// </param>
    public Maintenance? Resolve(PortalName portal, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var window = Resolve(portal, snapshot.Now);
        if (window != null && !snapshot.Jobs.Any(j => j.Job.Spec.Portal == portal))
        {
            throw new RejectedException(RejectionCode.Missing);
        }
        return window;
    }

    /// <summary>
    /// Resolves relative times against the scheduler clock.
    /// </summary>
    /// <param name="portal">
    /// Affected portal.
    /// </param>
    /// <param name="now">
    /// Current scheduler time.
    /// </param>
    public Maintenance? Resolve(PortalName portal, DateTimeOffset now)
    {
        if (_durationMinutes is { } minutes)
        {
            if (minutes > (DateTimeOffset.MaxValue - now).TotalMinutes)
            {
                throw InvalidDuration();
            }

            return new(portal, now, now.AddMinutes(minutes), _announce);
        }

        if (_ends <= now)
        {
            throw new InvalidFieldException("ends", "Choose a future end after the start.");
        }

        return _ends is { } end ? new(portal, _starts ?? now, end, _announce) : null;
    }

    private static InvalidFieldException InvalidDuration() =>
        new("durationMinutes", "Use a positive duration without explicit times.");

    private readonly bool _announce;
    private readonly DateTimeOffset? _starts;
    private readonly DateTimeOffset? _ends;
    private readonly int? _durationMinutes;
}
