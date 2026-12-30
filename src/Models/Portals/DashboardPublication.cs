namespace KeepWarm.Models;

/// <summary>
/// Immutable publication policy replaced on each administrator change.
/// </summary>
/// <param name="Enabled">
/// Allow anonymous dashboard reads.
/// </param>
public sealed record DashboardPublication(bool Enabled);
