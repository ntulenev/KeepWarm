using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// An incident transition or delivery with retained evidence.
/// </summary>
/// <param name="Key">
/// Stable event or period key.
/// </param>
/// <param name="Time">
/// Event time.
/// </param>
/// <param name="Kind">
/// Notification type.
/// </param>
/// <param name="JobId">
/// Affected job for individual transitions.
/// </param>
/// <param name="Name">
/// Job name at the time of the check.
/// </param>
/// <param name="Portal">
/// Affected portal.
/// </param>
/// <param name="State">
/// Current incident disposition.
/// </param>
/// <param name="Opening">
/// Retained opening run.
/// </param>
/// <param name="Failure">
/// Last retained failure.
/// </param>
/// <param name="Recovery">
/// Retained recovery run.
/// </param>
/// <param name="Channels">
/// Safe delivery results.
/// </param>
public sealed record TimelineEntry(
    DeliveryKey Key,
    DateTimeOffset Time,
    DeliveryKind Kind,
    JobId? JobId,
    JobName? Name,
    PortalName? Portal,
    TimelineState State,
    RunId? Opening,
    RunId? Failure,
    RunId? Recovery,
    ImmutableArray<ChannelResult> Channels);
