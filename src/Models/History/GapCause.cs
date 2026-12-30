namespace KeepWarm.Models;

/// <summary>
/// Evidence that identified a break in scheduler observations.
/// </summary>
public sealed record GapCause
{
    private GapCause(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Restores the recorded evidence without inventing a cause for legacy rows.
    /// </summary>
    /// <param name="value">
    /// Stored code if available.
    /// </param>
    /// <param name="estimated">
    /// Whether the older record was inferred.
    /// </param>
    public static GapCause Restore(string? value, bool estimated) => value switch
    {
        "restart" => Restart,
        "unclean" => Unclean,
        "heartbeat" => Heartbeat,
        _ => estimated ? Unknown : Restart
    };

    /// <summary>
    /// Stable code used in history and reports.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The previous process recorded a clean stop.
    /// </summary>
    public static GapCause Restart { get; } = new("restart");

    /// <summary>
    /// A new process found an old heartbeat and no shutdown checkpoint.
    /// </summary>
    public static GapCause Unclean { get; } = new("unclean");

    /// <summary>
    /// The same process resumed after a delayed heartbeat.
    /// </summary>
    public static GapCause Heartbeat { get; } = new("heartbeat");

    /// <summary>
    /// The host is still waiting for a fresh observation.
    /// </summary>
    public static GapCause Pending { get; } = new("pending");

    /// <summary>
    /// Older evidence cannot identify the cause.
    /// </summary>
    public static GapCause Unknown { get; } = new("unknown");
}
