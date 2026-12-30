using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Keeps portal suppression independent of job rotation.
/// </summary>
internal sealed class WindowCalendar : IWindowCalendar
{
    /// <inheritdoc/>
    public long Version { get; private set; }

    /// <inheritdoc/>
    public ImmutableArray<Maintenance> Read() => [.. _windows.Values];

    /// <inheritdoc/>
    public Maintenance? Find(PortalName portal) => _windows.GetValueOrDefault(portal);

    /// <inheritdoc/>
    public void Set(PortalName portal, Maintenance? window)
    {
        if (window != null && window.Portal != portal)
        {
            throw new ArgumentException("Window belongs to a different portal.", nameof(window));
        }

        Version++;
        if (window == null)
        {
            _ = _windows.Remove(portal);
        }
        else
        {
            _windows[portal] = window;
        }
    }

    /// <inheritdoc/>
    public ImmutableArray<MaintenanceSeries> Series { get; private set; } = [];

    /// <inheritdoc/>
    public MaintenanceSeries? Recurring(PortalName portal) => _series.GetValueOrDefault(portal);

    /// <inheritdoc/>
    public void SetSeries(MaintenanceSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        Version++;
        _series[series.Portal] = series;
        Series = [.. _series.Values];
    }

    private readonly Dictionary<PortalName, MaintenanceSeries> _series = [];
    private readonly Dictionary<PortalName, Maintenance> _windows = [];
}
