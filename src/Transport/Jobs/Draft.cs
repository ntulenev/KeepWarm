using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Fields submitted by an authenticated editor.
/// </summary>
/// <param name="Name">
/// Operator label.
/// </param>
/// <param name="Description">
/// Request purpose.
/// </param>
/// <param name="Url">
/// Absolute destination.
/// </param>
/// <param name="Method">
/// HTTP verb.
/// </param>
/// <param name="IntervalSeconds">
/// Repeat period.
/// </param>
/// <param name="TimeoutSeconds">
/// Request deadline.
/// </param>
/// <param name="Enabled">
/// Activation decision.
/// </param>
public sealed record Draft(
    string? Name,
    string? Description,
    string? Url,
    string? Method,
    int IntervalSeconds,
    int TimeoutSeconds,
    bool Enabled)
{
    /// <summary>
    /// Converts external values to a validated job.
    /// </summary>
    /// <returns>
    /// Immutable configuration.
    /// </returns>
    public JobSpec Parse()
    {
        if (Method != "GET") throw new InvalidFieldException("method", "Use GET.");
        return new(new(Name), new(Description), new(Url), new(IntervalSeconds),
            new(TimeoutSeconds), Enabled);
    }
}
