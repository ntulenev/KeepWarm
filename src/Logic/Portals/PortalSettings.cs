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
    public PortalSettings(IRegistry registry, IPortalStore store, IOptions<AlertDelivery> options)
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
        foreach (var window in await _store.WindowsAsync(token))
        {
            _registry.SetWindow(window.Portal, window);
        }
    }

    /// <inheritdoc/>
    public async Task MaintainAsync(PortalName portal, DateTimeOffset? starts,
        DateTimeOffset? ends, CancellationToken token, string actor = "system",
        int? durationMinutes = null)
    {
        await _changes.WaitAsync(token);
        try
        {
            var snapshot = _registry.Read();
            if (durationMinutes is { } minutes)
            {
                if (minutes < 1 || starts != null || ends != null ||
                    minutes > (DateTimeOffset.MaxValue - snapshot.Now).TotalMinutes)
                {
                    throw new InvalidFieldException("durationMinutes",
                        "Use a positive duration without explicit times.");
                }

                ends = snapshot.Now.AddMinutes(minutes);
            }

            Maintenance? window = null;
            if (ends is { } end)
            {
                if (!snapshot.Jobs.Any(j => j.Job.Spec.Portal == portal))
                {
                    throw new RejectedException("missing");
                }

                var start = starts ?? snapshot.Now;
                if (end <= start || end <= snapshot.Now)
                {
                    throw new InvalidFieldException("ends",
                        "Choose a future end after the start.");
                }

                window = new(portal, start, end);
            }

            await _store.WindowAsync(portal, window, token, actor);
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
    public Task AlertsAsync(bool enabled, int threshold, CancellationToken token,
        bool? daily = null, bool? weekly = null, string actor = "system", bool? missed = null)
    {
        if ((enabled || daily == true || weekly == true || missed == true) && !Configured)
        {
            throw new RejectedException("webhook_missing");
        }

        const int maxThreshold = 100;
        if (threshold is < 1 or > maxThreshold)
        {
            throw new InvalidFieldException("threshold", "Choose 1 to 100 consecutive failures.");
        }

        return _store.AlertsAsync(enabled, threshold, token, daily, weekly, actor, missed);
    }

    /// <inheritdoc/>
    public void Dispose() => _changes.Dispose();

    private readonly SemaphoreSlim _changes = new(1, 1);
    private readonly IRegistry _registry;
    private readonly IPortalStore _store;
}
