namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Lists configured channel types and allows one synthetic delivery.
/// </summary>
public interface IChannelDiagnostics
{
    /// <summary>
    /// Configured destination types without private addresses.
    /// </summary>
    string[] Channels { get; }

    /// <summary>
    /// Sends a marked test without creating a run or incident.
    /// </summary>
    /// <param name="channel">
    /// One configured destination type.
    /// </param>
    /// <param name="token">
    /// Request cancellation.
    /// </param>
    Task<string> TestAsync(string channel, CancellationToken token);
}
