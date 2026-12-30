using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Owns definitions, pending edits and fair dispatch order under the registry lock.
/// </summary>
internal interface IJobCatalogue
{
    /// <summary>
    /// Captures job states in insertion order.
    /// </summary>
    ImmutableArray<JobView> Read();

    /// <summary>
    /// Locates the mutable job inside the scheduling boundary.
    /// </summary>
    /// <param name="id">
    /// Schedule identity.
    /// </param>
    Job? Find(JobId id);

    /// <summary>
    /// Applies a committed definition or removes a paused job.
    /// </summary>
    /// <param name="id">
    /// Schedule identity.
    /// </param>
    /// <param name="value">
    /// Committed definition or removal.
    /// </param>
    /// <param name="now">
    /// Server time.
    /// </param>
    /// <param name="firstDue">
    /// Reserved slot.
    /// </param>
    void Apply(JobId id, Definition? value, DateTimeOffset now, DateTimeOffset? firstDue);

    /// <summary>
    /// Protects an edit from concurrent dispatch.
    /// </summary>
    /// <param name="id">
    /// Schedule identity.
    /// </param>
    /// <param name="pending">
    /// Whether a change is being written.
    /// </param>
    void Mark(JobId id, bool pending);

    /// <summary>
    /// Checks the edit guard.
    /// </summary>
    /// <param name="id">
    /// Schedule identity.
    /// </param>
    bool Changing(JobId id);

    /// <summary>
    /// Expires retained health.
    /// </summary>
    /// <param name="cutoff">
    /// Oldest retained observation.
    /// </param>
    void Expire(DateTimeOffset cutoff);

    /// <summary>
    /// Visits each job once, moving accepted claims to the back.
    /// </summary>
    /// <param name="claim">
    /// Returns true on acceptance.
    /// </param>
    void Rotate(Func<Job, bool> claim);
}
