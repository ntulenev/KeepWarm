using System.Text;

namespace KeepWarm.Models;

/// <summary>
/// Accepted job or attempt.
/// </summary>
/// <param name="View">
/// Current job state.
/// </param>
/// <param name="Run">
/// Accepted manual attempt.
/// </param>
public sealed record Receipt(
    JobView? View,
    RunId? Run);
