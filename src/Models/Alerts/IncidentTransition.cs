namespace KeepWarm.Models;

/// <summary>
/// Result of observing a metric, with at most one notification to enqueue.
/// </summary>
public sealed record IncidentTransition
{
    /// <summary>
    /// Captures the next streak and the links for both timeline entries.
    /// </summary>
    /// <param name="prior">
    /// Streak before the new observation.
    /// </param>
    /// <param name="state">
    /// Streak after applying the metric.
    /// </param>
    /// <param name="run">
    /// Newly accepted observation.
    /// </param>
    /// <param name="notification">
    /// Opening or recovery, absent for silent changes.
    /// </param>
    internal IncidentTransition(IncidentState prior, IncidentState state,
        Run run, DeliveryKind? notification)
    {
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(run);
        State = state;
        Changed = !ReferenceEquals(prior, state);
        Notification = notification;
        var recovering = notification == DeliveryKind.Recovered;
        var links = recovering ? prior : state;
        Opening = links.Opening;
        LastFailure = links.LastFailure;
        Recovery = recovering ? run.Id : null;
        ExistingOpening = Changed && notification != DeliveryKind.Opened ? Opening : null;
    }

    /// <summary>
    /// Whether this observation changed durable state.
    /// </summary>
    public bool Changed { get; }

    /// <summary>
    /// Opening link for the current or just recovered incident.
    /// </summary>
    public RunId? Opening { get; }

    /// <summary>
    /// Opening notice whose failure or recovery link must be updated.
    /// </summary>
    public RunId? ExistingOpening { get; }

    /// <summary>
    /// Latest failure associated with this incident.
    /// </summary>
    public RunId? LastFailure { get; }

    /// <summary>
    /// Event that resolved the incident, if this was a recovery.
    /// </summary>
    public RunId? Recovery { get; }

    /// <summary>
    /// Next durable incident state.
    /// </summary>
    public IncidentState State { get; }

    /// <summary>
    /// Notification associated with this metric, if any.
    /// </summary>
    public DeliveryKind? Notification { get; }
}
