namespace KeepWarm.Models;

/// <summary>
/// Redacted provider outcome.
/// </summary>
/// <param name="Channel">
/// Destination type or combined legacy result.
/// </param>
/// <param name="Outcome">
/// Provider acknowledgement category.
/// </param>
/// <param name="Attempted">
/// Reservation time, if claimed.
/// </param>
/// <param name="Completed">
/// Time the provider response was recorded.
/// </param>
public sealed record ChannelResult(
    RecordedChannel Channel,
    RecordedOutcome Outcome,
    DateTimeOffset? Attempted,
    DateTimeOffset? Completed)
{
    /// <summary>
    /// Delivery channel or historical aggregate.
    /// </summary>
    public RecordedChannel Channel { get; } = Channel ?? throw new ArgumentNullException(nameof(Channel));

    /// <summary>
    /// Redacted result of the attempt.
    /// </summary>
    public RecordedOutcome Outcome { get; } = Outcome ?? throw new ArgumentNullException(nameof(Outcome));
}
