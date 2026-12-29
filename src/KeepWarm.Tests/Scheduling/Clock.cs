namespace KeepWarm.Tests;

internal sealed class Clock : TimeProvider
{
    internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

    public override DateTimeOffset GetUtcNow() => Now;

    internal void Advance(int seconds) => Now = Now.AddSeconds(seconds);
}
