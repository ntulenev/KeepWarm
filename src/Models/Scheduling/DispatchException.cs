namespace KeepWarm.Models;

/// <summary>
/// Reports a rejected scheduled claim without exposing request data.
/// </summary>
/// <param name="job">
/// First job rejected during this tick.
/// </param>
public sealed class DispatchException(JobId job) : Exception("Invalid schedule during dispatch.")
{
    /// <summary>
    /// Job to inspect in the catalogue.
    /// </summary>
    public JobId Job { get; } = job;
}
