using System.Collections.Immutable;

using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Keeps portal suppression independent of job rotation.
/// </summary>
internal sealed class WindowCalendar : IWindowCalendar
{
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

        if (window == null)
        {
            _ = _windows.Remove(portal);
        }
        else
        {
            _windows[portal] = window;
        }
    }

    private readonly Dictionary<PortalName, Maintenance> _windows = [];
}
