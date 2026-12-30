using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Scheduled health evidence and hourly totals for the public dashboard.
/// </summary>
/// <param name="Schedules">
/// Latest scheduled evidence by current job.
/// </param>
/// <param name="Buckets">
/// Hourly counts for the last day.
/// </param>
public sealed record UptimeReport(
    ImmutableDictionary<JobId, ScheduleEvidence> Schedules,
    ImmutableArray<UptimeBucket> Buckets);
