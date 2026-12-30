namespace KeepWarm.Tests;

internal sealed class InterruptedBody : MemoryStream
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        throw new OperationCanceledException();
}
