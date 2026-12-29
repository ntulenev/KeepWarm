namespace KeepWarm.Hosting;

/// <summary>
/// Optional HTTPS monitor receiving a pulse only while the host is ready.
/// </summary>
internal sealed class HeartbeatOptions
{
    /// <summary>
    /// Destination configured privately by the host owner.
    /// </summary>
    public Uri? Endpoint { get; set; }

    /// <summary>
    /// Seconds between scheduler health checks and pulses.
    /// </summary>
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>
    /// Validates the monitor destination and cadence.
    /// </summary>
    /// <returns>
    /// Whether both values are supported.
    /// </returns>
    internal bool Valid() => IntervalSeconds is >= MIN and <= MAX &&
        (Endpoint == null || (Endpoint.IsAbsoluteUri && Endpoint.Scheme == Uri.UriSchemeHttps &&
            Endpoint.UserInfo.Length == 0 && Endpoint.Fragment.Length == 0));

    private const int MIN = 10;
    private const int MAX = 3600;
}
