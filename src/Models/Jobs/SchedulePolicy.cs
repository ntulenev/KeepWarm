using System.Collections.Immutable;

namespace KeepWarm.Models;

/// <summary>
/// Validates changes against one catalogue, including the other jobs in a batch.
/// </summary>
public static class SchedulePolicy
{
    /// <summary>
    /// Checks capacity and name uniqueness for preview and execution.
    /// </summary>
    /// <param name="jobs">
    /// Existing schedules.
    /// </param>
    /// <param name="limit">
    /// Maximum job count.
    /// </param>
    /// <param name="id">
    /// Identity being replaced, or absent on creation.
    /// </param>
    /// <param name="spec">
    /// Proposed settings.
    /// </param>
    public static void Validate(IReadOnlyCollection<JobView> jobs, int limit,
        JobId? id, JobSpec spec)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(spec);
        if (id == null && jobs.Count >= limit)
        {
            throw new RejectedException(RejectionCode.Limit);
        }
        if (jobs.Any(j => j.Job.Id != id &&
            Names.Equals(j.Job.Spec.Name.Value, spec.Name.Value)))
        {
            throw new InvalidFieldException("name", "A job already uses this name.");
        }
    }

    /// <summary>
    /// Builds a complete, paused import before any jobs can be published.
    /// </summary>
    /// <param name="jobs">
    /// Existing schedules.
    /// </param>
    /// <param name="limit">
    /// Maximum job count.
    /// </param>
    /// <param name="specs">
    /// Imported settings.
    /// </param>
    public static ImmutableArray<Definition> Import(IReadOnlyCollection<JobView> jobs,
        int limit, IReadOnlyList<JobSpec> specs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(specs);
        if (specs.Count == 0 || specs.Count > limit - jobs.Count)
        {
            throw new RejectedException(RejectionCode.Limit);
        }
        var names = jobs.Select(j => j.Job.Spec.Name.Value).ToHashSet(Names);
        var batch = ImmutableArray.CreateBuilder<Definition>(specs.Count);
        foreach (var spec in specs)
        {
            ArgumentNullException.ThrowIfNull(spec);
            if (!names.Add(spec.Name.Value))
            {
                throw new InvalidFieldException("name", "Name already used. No jobs imported.");
            }
            batch.Add(new(new(Guid.NewGuid()), new(1), spec with { Enabled = false }));
        }
        return batch.MoveToImmutable();
    }

    private static StringComparer Names => StringComparer.OrdinalIgnoreCase;
}
