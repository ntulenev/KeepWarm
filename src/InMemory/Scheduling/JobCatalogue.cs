using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Keeps job mutations and fair rotation together.
/// </summary>
/// <param name="stagger">
/// Maximum spacing in seconds.
/// </param>
internal sealed class JobCatalogue(int stagger) : IJobCatalogue
{
    /// <inheritdoc/>
    public ImmutableArray<JobView> Read() => [.. _jobs.Values.Select(j => j.State)];

    /// <inheritdoc/>
    public Job? Find(JobId id) => _jobs.GetValueOrDefault(id);

    /// <inheritdoc/>
    public void Apply(JobId id, Definition? value, DateTimeOffset now, DateTimeOffset? firstDue)
    {
        if (value != null && value.Id != id)
        {
            throw new ArgumentException("Mismatched schedule identifier.", nameof(value));
        }

        if (value == null)
        {
            if (_jobs.TryGetValue(id, out var removed))
            {
                if (removed.State.Active != null)
                {
                    throw new InvalidOperationException("Cannot remove a running job.");
                }

                _ = _jobs.Remove(id);
                _ = _rotation.Remove(removed);
            }
        }
        else if (_jobs.TryGetValue(id, out var job))
        {
            job.Apply(value, firstDue.HasValue ? now : Anchor(value, now), firstDue);
        }
        else
        {
            firstDue ??= value.ResumeAt(now);
            var anchor = firstDue.HasValue ? now : Anchor(value, now);
            var created = new Job(value, anchor, firstDue);
            _jobs.Add(id, created);
            _ = _rotation.AddLast(created);
        }
    }

    /// <inheritdoc/>
    public void Mark(JobId id, bool pending) => _ = pending ? _changing.Add(id) : _changing.Remove(id);

    /// <inheritdoc/>
    public bool Changing(JobId id) => _changing.Contains(id);

    /// <inheritdoc/>
    public void Expire(DateTimeOffset cutoff)
    {
        foreach (var job in _jobs.Values)
        {
            job.Expire(cutoff);
        }
    }

    /// <inheritdoc/>
    public void Rotate(Func<Job, bool> claim)
    {
        DispatchException? failure = null;
        var node = _rotation.First;
        for (var remaining = _rotation.Count; remaining > 0 && node != null; remaining--)
        {
            var current = node;
            node = node.Next;
            try
            {
                if (claim(current.Value))
                {
                    _rotation.Remove(current);
                    _rotation.AddLast(current);
                }
            }
            catch (InvalidFieldException)
            {
                failure ??= new DispatchException(current.Value.State.Job.Id);
            }
        }

        if (failure != null)
        {
            throw failure;
        }
    }

    private DateTimeOffset Anchor(Definition job, DateTimeOffset now) =>
        CapacityPreview.Anchor(job, now, _jobs.Values.Select(j => j.State), stagger);

    private readonly HashSet<JobId> _changing = [];
    private readonly Dictionary<JobId, Job> _jobs = [];
    private readonly LinkedList<Job> _rotation = new();
}
