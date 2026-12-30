using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal sealed class NoticeQueue(bool rejectAcknowledgment = false) : INotificationOutbox
{
    internal Notice Pending { get; } = new(new(Guid.NewGuid()), new(Guid.NewGuid()), new("Shop"),
        DeliveryKind.Opened, DateTimeOffset.UtcNow);
    internal TaskCompletionSource<(RunId Id, bool Sent)> Receipt { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource PolledAgain { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<Notice?> ClaimAsync(IReadOnlyList<PortalName> blocked, CancellationToken token)
    {
        if (!_claimed)
        {
            _claimed = true;
            return Task.FromResult<Notice?>(Pending);
        }

        _ = PolledAgain.TrySetResult();
        return Task.FromResult<Notice?>(null);
    }

    public Task AcknowledgeAsync(RunId id, bool success, CancellationToken token)
    {
        Receipt.SetResult((id, success));
        return rejectAcknowledgment ? Task.FromException(new IOException()) : Task.CompletedTask;
    }

    public Task<bool> ReserveAsync(DigestCadence cadence, DateTimeOffset until, CancellationToken token) =>
        throw new NotSupportedException();

    public Task RecordAsync(DigestCadence cadence, DateTimeOffset until, bool success, CancellationToken token) =>
        throw new NotSupportedException();

    private bool _claimed;
}
