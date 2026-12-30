using KeepWarm.Abstractions.Ports;

namespace KeepWarm.Persistence;

/// <summary>
/// Shares one store for portal settings, queued notifications and receipts.
/// </summary>
public interface IPortalBackend : IPortalStore, INotificationOutbox, IReceipts
{
}
