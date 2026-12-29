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
public sealed record DeliveryEvent(string Key, string Kind, DateTimeOffset Time);
