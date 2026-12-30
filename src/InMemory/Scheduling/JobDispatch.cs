using System.Threading.Channels;

using KeepWarm.Models;

namespace KeepWarm.InMemory;

/// <summary>
/// Tracks occupancy across the interval between claiming and completion.
/// </summary>
/// <param name="workers">
/// Maximum simultaneous claims.
/// </param>
internal sealed class JobDispatch(int workers) : IJobDispatch
{
    /// <inheritdoc/>
    public bool Stopped { get; private set; }

    /// <inheritdoc/>
    public bool Available => !Stopped && _active < workers;

    /// <inheritdoc/>
    public void Accept(Attempt attempt)
    {
        if (!Available || !_queue.Writer.TryWrite(attempt))
        {
            throw new InvalidOperationException("Worker capacity exceeded.");
        }

        _active++;
    }

    /// <inheritdoc/>
    public void Release() => _active--;

    /// <inheritdoc/>
    public ValueTask<Attempt> TakeAsync(CancellationToken token) => _queue.Reader.ReadAsync(token);

    /// <inheritdoc/>
    public void Stop(Action<Attempt> cancel)
    {
        Stopped = true;
        while (_queue.Reader.TryRead(out var pending))
        {
            cancel(pending);
        }
    }

    private readonly Channel<Attempt> _queue = Channel.CreateBounded<Attempt>(workers);
    private int _active;
}
