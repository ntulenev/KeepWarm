namespace KeepWarm.Models;

/// <summary>
/// Non-secret delivery capability visible to the application.
/// </summary>
public sealed class AlertDelivery
{
    /// <summary>
    /// Whether the host has configured an alert destination.
    /// </summary>
    public bool Configured { get; init; }
}
