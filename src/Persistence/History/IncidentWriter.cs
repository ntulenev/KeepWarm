using KeepWarm.Models;

using Npgsql;

using NpgsqlTypes;

namespace KeepWarm.Persistence;

/// <summary>
/// Maps locked rows to incident snapshots and batches the resulting state and
/// outbox writes on the same connection as the accepted metrics.
/// </summary>
internal static class IncidentWriter
{
    /// <summary>
    /// Applies inserted rows in arrival order, independent of SQL result order.
    /// </summary>
    /// <param name="events">
    /// First occurrence of each event in this batch.
    /// </param>
    /// <param name="reader">
    /// Settings, locked jobs, accepted IDs and locked incident rows.
    /// </param>
    /// <param name="writes">
    /// Commands that will commit with the metrics.
    /// </param>
    /// <param name="token">
    /// Cancellation of the enclosing transaction.
    /// </param>
    internal static async Task PrepareAsync(IReadOnlyList<Run> events,
        NpgsqlDataReader reader, NpgsqlBatch writes, CancellationToken token)
    {
        if (!await reader.ReadAsync(token))
        {
            throw new InvalidOperationException("Missing alert settings.");
        }
        var threshold = (bool)reader["alerts_enabled"] ?
            new FailureThreshold((int)reader["failure_threshold"]) : null;
        var floor = new DateTimeOffset((DateTime)reader["floor_at"]);
        var revisions = new Dictionary<JobId, Revision>();
        _ = await reader.NextResultAsync(token);
        while (await reader.ReadAsync(token))
        {
            revisions.Add(new((Guid)reader["id"]), new((long)reader["health_revision"]));
        }

        var accepted = new Dictionary<RunId, (Run Metric, bool Muted)>();
        _ = await reader.NextResultAsync(token);
        while (await reader.ReadAsync(token))
        {
            // Use the rounded times the database will return on restart.
            var metric = Archive.Map(reader);
            accepted.Add(metric.Id, (metric, (bool)reader["muted"]));
        }

        var states = new Dictionary<JobId, IncidentState>();
        _ = await reader.NextResultAsync(token);
        while (await reader.ReadAsync(token))
        {
            var id = new JobId((Guid)reader["job_id"]);
            var opened = (bool)reader["opened"];
            var failures = (DateTime[])reader["failures"];
            states.Add(id, new(id, [.. failures.Select(t => new DateTimeOffset(t))],
                opened, opened ? Link(reader, "opening_id") : null,
                Link(reader, "last_failure_id")));
        }

        if (threshold == null || accepted.Count == 0)
        {
            return;
        }

        var changed = new HashSet<JobId>();
        foreach (var run in events)
        {
            if (!accepted.TryGetValue(run.Id, out var row) ||
                !revisions.TryGetValue(run.JobId, out var revision))
            {
                continue;
            }

            var before = states.GetValueOrDefault(run.JobId) ?? new(run.JobId, []);
            var result = before.Apply(row.Metric, revision, threshold, floor, row.Muted);
            if (!result.Changed)
            {
                continue;
            }
            states[run.JobId] = result.State;
            _ = changed.Add(run.JobId);
            QueueLinks(writes, result, run.Id);
        }

        foreach (var job in changed)
        {
            Save(writes, states[job]);
        }
    }

    private static RunId? Link(NpgsqlDataReader reader, string column) =>
        reader[column] is Guid id ? new(id) : null;

    private static void Save(NpgsqlBatch writes, IncidentState state)
    {
        var command = new NpgsqlBatchCommand(state.Failures.IsEmpty ? CLEAR : SAVE);
        _ = command.Parameters.AddWithValue("job", state.Job.Value);
        if (!state.Failures.IsEmpty)
        {
            _ = command.Parameters.AddWithValue("failures",
                state.Failures.Select(t => t.UtcDateTime).ToArray());
            _ = command.Parameters.AddWithValue("opened", state.Opened);
            AddLink(command, "opening", state.Opening);
            AddLink(command, "failure", state.LastFailure);
        }
        writes.BatchCommands.Add(command);
    }

    private static void QueueLinks(NpgsqlBatch writes, IncidentTransition result, RunId id)
    {
        if (result.ExistingOpening is { } opening)
        {
            var update = new NpgsqlBatchCommand(result.Recovery != null ? RECOVERY : FAILURE);
            _ = update.Parameters.AddWithValue("event", id.Value);
            _ = update.Parameters.AddWithValue("opening", opening.Value);
            writes.BatchCommands.Add(update);
        }
        if (result.Notification is { } kind)
        {
            var notice = new NpgsqlBatchCommand(NOTIFY);
            _ = notice.Parameters.AddWithValue("event", id.Value);
            _ = notice.Parameters.AddWithValue("kind", kind.Value);
            AddLink(notice, "opening", result.Opening);
            AddLink(notice, "failure", result.LastFailure);
            AddLink(notice, "recovery", result.Recovery);
            writes.BatchCommands.Add(notice);
        }
    }

    private static void AddLink(NpgsqlBatchCommand command, string name, RunId? link) =>
        _ = command.Parameters.AddWithValue(name, NpgsqlDbType.Uuid,
            (object?)link?.Value ?? DBNull.Value);

    private const string CLEAR = "DELETE FROM keepwarm_incidents WHERE job_id=@job";
    private const string SAVE = """
        INSERT INTO keepwarm_incidents(job_id, failures, opened, opening_id, last_failure_id)
        VALUES (@job, @failures, @opened, @opening, @failure)
        ON CONFLICT (job_id) DO UPDATE SET failures=excluded.failures,
            opened=excluded.opened, opening_id=excluded.opening_id,
            last_failure_id=excluded.last_failure_id
        """;
    private const string RECOVERY = """
        UPDATE keepwarm_notifications SET recovery_id=@event WHERE event_id=@opening
        """;
    private const string FAILURE = """
        UPDATE keepwarm_notifications SET last_failure_id=@event WHERE event_id=@opening
        """;
    private const string NOTIFY = """
        INSERT INTO keepwarm_notifications(event_id,kind,opening_id,last_failure_id,recovery_id)
        VALUES (@event,@kind,@opening,@failure,@recovery)
        """;
}
