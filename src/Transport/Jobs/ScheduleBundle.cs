using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Portable job configuration without host credentials, IDs or run history.
/// </summary>
/// <param name="Format">
/// File format version.
/// </param>
/// <param name="Jobs">
/// Schedule drafts to validate and create paused.
/// </param>
public sealed record ScheduleBundle(int Format, Draft[] Jobs)
{
    /// <summary>
    /// Validates the version and job list.
    /// </summary>
    /// <returns>
    /// Drafts that can be processed together.
    /// </returns>
    public IReadOnlyList<Draft> Validate()
    {
        if (Format != 1 || Jobs == null || Jobs.Length == 0 || Jobs.Any(d => d == null))
        {
            throw new InvalidFieldException("jobs", "Choose a version 1 file containing jobs.");
        }

        return Jobs;
    }
}
