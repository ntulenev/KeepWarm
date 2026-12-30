namespace KeepWarm.Models;

/// <summary>
/// Identifies a transition, reporting period or synthetic test without its payload.
/// </summary>
/// <param name="Key">
/// Stable idempotency key.
/// </param>
/// <param name="Kind">
/// Public event category.
/// </param>
/// <param name="Time">
/// Retention timestamp in UTC.
/// </param>
public sealed record DeliveryEvent(DeliveryKey Key, DeliveryKind Kind, DateTimeOffset Time)
{
    /// <summary>
    /// Unique delivery key.
    /// </summary>
    public DeliveryKey Key { get; } = Key ?? throw new ArgumentNullException(nameof(Key));

    /// <summary>
    /// Notification category.
    /// </summary>
    public DeliveryKind Kind { get; } = Kind ?? throw new ArgumentNullException(nameof(Kind));
}
