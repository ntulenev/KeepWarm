using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Logic;

/// <summary>
/// Coordinates persisted policy and the live scheduler without holding a lock during
/// dispatch.
/// </summary>
public sealed class PortalSettings : IPortalSettings, IDisposable
{
    /// <summary>
    /// Connects portal administration to the scheduler.
    /// </summary>
    /// <param name="registry">
    /// Live schedules.
    /// </param>
    /// <param name="store">
    /// Durable portal policy.
    /// </param>
    /// <param name="options">
    /// Host delivery capability.
    /// </param>
    public PortalSettings(IPortalRegistry registry, IPortalStore store, IOptions<AlertDelivery> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _registry = registry;
        _store = store;
        Configured = options.Value.Configured;
    }

    /// <inheritdoc/>
    public bool Configured { get; }

    /// <inheritdoc/>
    public async Task InitializeAsync(CancellationToken token)
    {
        _publication = await _store.PublicationAsync(token);
        foreach (var series in await _store.SeriesAsync(token))
        {
            _registry.SetSeries(series);
        }
        foreach (var window in await _store.WindowsAsync(token))
        {
            _registry.SetWindow(window.Portal, window);
        }
    }

    /// <inheritdoc/>
    public async Task MaintainAsync(PortalName portal, MaintenancePlan plan, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(actor);
        await _changes.WaitAsync(token);
        try
        {
            var snapshot = _registry.Read();
            var window = plan.Resolve(portal, snapshot.Now);
            if (window != null && !snapshot.Jobs.Any(j => j.Job.Spec.Portal == portal))
            {
                throw new RejectedException(RejectionCode.Missing);
            }

            await _store.WindowAsync(portal, window, actor, token);
            _registry.SetWindow(portal, window);
        }
        finally
        {
            _ = _changes.Release();
        }
    }

    /// <inheritdoc/>
    public Task<AlertRule> AlertsAsync(CancellationToken token) => _store.AlertsAsync(token);

    /// <inheritdoc/>
    public Task AlertsAsync(AlertPreferences preferences, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(actor);
        if (!Configured && (preferences.Enabled || preferences.Daily == true ||
            preferences.Weekly == true || preferences.Missed == true))
        {
            throw new RejectedException(RejectionCode.WebhookMissing);
        }

        return _store.AlertsAsync(preferences, actor, token);
    }

    /// <inheritdoc/>
    public void Dispose() => _changes.Dispose();

    /// <inheritdoc/>
    public DashboardPublication Publication => _publication;

    /// <inheritdoc/>
    public async Task PublishAsync(DashboardPublication publication, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        await _changes.WaitAsync(token);
        try
        {
            ArgumentNullException.ThrowIfNull(publication);
            var prior = _publication;
            if (prior.Version != publication.Version)
            {
                throw new RejectedException(RejectionCode.Stale);
            }

            var live = _registry.Read().Jobs.Select(j => j.Job.Id).ToHashSet();
            if (publication.Jobs.Any(j => !live.Contains(j.Job)))
            {
                throw new RejectedException(RejectionCode.Missing);
            }

            if (prior.Enabled == publication.Enabled && prior.Jobs.SequenceEqual(publication.Jobs))
            {
                return;
            }

            // Complete the durable write and in-process update even if the client leaves.
            var next = new DashboardPublication(publication.Enabled,
                new(checked(prior.Version.Value + 1)), publication.Jobs);
            await _store.PublishAsync(next, actor, CancellationToken.None);
            _publication = next;
        }
        finally
        {
            _ = _changes.Release();
        }
    }

    /// <inheritdoc/>
    public async Task SaveSeriesAsync(MaintenanceSeries series, AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(actor);
        await _changes.WaitAsync(token);
        try
        {
            var snapshot = _registry.Read();
            var current = snapshot.Series.FirstOrDefault(s => s.Portal == series.Portal);
            if (series.Revision.Value != (current?.Revision.Value ?? 0) + 1)
            {
                throw new RejectedException(RejectionCode.Stale);
            }

            if ((current == null || series.Enabled) && !snapshot.Jobs.Any(j => j.Job.Spec.Portal == series.Portal))
            {
                throw new RejectedException(RejectionCode.Missing);
            }

            await CommitSeriesAsync(series, actor);
        }
        finally
        {
            _ = _changes.Release();
        }
    }

    /// <inheritdoc/>
    public async Task SkipNextAsync(PortalName portal, Revision revision, DateTimeOffset start,
        AuditActor actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(actor);
        await _changes.WaitAsync(token);
        try
        {
            var snapshot = _registry.Read();
            var current = snapshot.Series.FirstOrDefault(s => s.Portal == portal);
            if (current == null || current.Revision != revision)
            {
                throw new RejectedException(RejectionCode.Stale);
            }

            await CommitSeriesAsync(current.SkipNext(snapshot.Now, start), actor);
        }
        finally
        {
            _ = _changes.Release();
        }
    }

    private async Task CommitSeriesAsync(MaintenanceSeries series, AuditActor actor)
    {
        await _store.SaveSeriesAsync(series, actor, CancellationToken.None);
        _registry.SetSeries(series);
    }

    private volatile DashboardPublication _publication = DashboardPublication.Private;
    private readonly SemaphoreSlim _changes = new(1, 1);
    private readonly IPortalRegistry _registry;
    private readonly IPortalStore _store;
}
