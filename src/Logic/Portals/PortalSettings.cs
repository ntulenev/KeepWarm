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
            var window = plan.Resolve(portal, _registry.Read());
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
        preferences.ValidateDelivery(Configured);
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
            var next = _publication.Replace(publication, _registry.Read());
            if (ReferenceEquals(next, _publication))
            {
                return;
            }

            // Finish both updates even if the caller disconnects during commit.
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
            series.ValidateReplacement(_registry.Read());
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
            var next = MaintenanceSeries.SkipReviewed(_registry.Read(), portal, revision, start);
            await CommitSeriesAsync(next, actor);
        }
        finally
        {
            _ = _changes.Release();
        }
    }

    /// <inheritdoc/>
    public Task<RiskPolicy> RisksAsync(CancellationToken token) => _store.RisksAsync(token);

    /// <inheritdoc/>
    public Task SaveRisksAsync(RiskPolicy policy, AuditActor actor, CancellationToken token) =>
        _store.SaveRisksAsync(policy, actor, token);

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
