using System.Collections.Immutable;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class TestArchive(IRegistry registry) : IArchive
{
    public Task<Retention> PolicyAsync(CancellationToken token) => Task.FromResult(_policy);

    public Task<Retention> ChangeAsync(int days, int expected, DateTimeOffset now,
        CancellationToken token) => Task.FromResult(_policy = _policy with { Days = days });

    public Task<long> CountAsync(DateTimeOffset before, CancellationToken token) => Task.FromResult(0L);

    public bool Offline { get; set; }
    public List<RunId> Writes { get; } = [];

    public Task AppendAsync(IReadOnlyList<Run> batch, CancellationToken token)
    {
        if (Offline) throw new IOException();
        Writes.AddRange(batch.Select(r => r.Id));
        return Task.CompletedTask;
    }

    public Task<long> PurgeAsync(DateTimeOffset before, CancellationToken token) =>
        Offline ? throw new IOException() : Task.FromResult(0L);

    public Task<ImmutableArray<Run>> PageAsync(HistoryFilter filter, CancellationToken token) =>
        Task.FromResult(Select(filter).ToImmutableArray());

    public Task<Report> MeasureAsync(HistoryFilter filter, DateTimeOffset cutoff,
        IReadOnlyList<JobId> jobs, CancellationToken token)
    {
        var rows = Select(filter).ToImmutableArray();
        return Task.FromResult(new Report(Statistics.Measure(rows),
            rows.Count(r => r.Due == null), rows.Count(r => r.Due != null && r.Skip == null),
            rows.LastOrDefault()?.Time, [], rows));
    }

    public Task<ImmutableArray<Health>> RestoreAsync(DateTimeOffset cutoff, CancellationToken token) =>
        Task.FromResult(ImmutableArray<Health>.Empty);

    private IEnumerable<Run> Select(HistoryFilter f) => registry.Read().Runs.Reverse()
        .Where(f.Period.Includes).Where(r => f.Job == null || r.JobId == f.Job)
        .Where(r => f.Run == null || r.Id == f.Run)
        .Where(r => f.Outcome == null || r.Outcome == f.Outcome);

    public Task<ImmutableArray<Maintenance>> WindowsAsync(CancellationToken token) =>
        Task.FromResult(ImmutableArray<Maintenance>.Empty);

    public Task WindowAsync(string portal, Maintenance? window, CancellationToken token) =>
        Task.CompletedTask;

    private Retention _policy = new(7, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
}
