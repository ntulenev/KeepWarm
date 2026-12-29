using System.Security.Cryptography;

using KeepWarm.Models;

namespace KeepWarm.Logic;

/// <summary>
/// Bounded single-use challenges and idempotent run receipts under the command gate.
/// </summary>
internal sealed class Approvals
{
    /// <summary>
    /// Checks a manual retry before consuming any confirmation.
    /// </summary>
    /// <param name="change">
    /// Pending operation.
    /// </param>
    /// <param name="now">
    /// Server clock.
    /// </param>
    /// <returns>
    /// Previously accepted receipt or null.
    /// </returns>
    internal Receipt? Previous(Change change, DateTimeOffset now)
    {
        Prune(now);
        if (change.Action != "run")
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(change.Key) || change.Key.Length > MAX_KEY)
        {
            throw new InvalidFieldException("idempotencyKey", "Supply a unique Idempotency-Key.");
        }

        if (!_runs.TryGetValue((change.Actor, change.Key), out var entry))
        {
            return null;
        }

        if (!Same(change, entry.Change))
        {
            throw new RejectedException("key_reused");
        }

        return entry.Receipt;
    }

    /// <summary>
    /// Issues or consumes approval for a write or removal.
    /// </summary>
    /// <param name="change">
    /// Requested action.
    /// </param>
    /// <param name="spec">
    /// Exact proposed job.
    /// </param>
    /// <param name="now">
    /// Current UTC time.
    /// </param>
    internal void Require(Change change, JobSpec spec, DateTimeOffset now)
    {
        if (change.Confirmation is { } answer)
        {
            if (!_tokens.Remove(answer, out var item) || !Same(change, item.Change))
            {
                throw new RejectedException("invalid_confirmation");
            }

            if (change.Action != "remove" && spec.Payload.Method == "DELETE"
                && change.TypedName != spec.Name.Value)
            {
                throw new InvalidFieldException("typedName", "Type the exact job name.");
            }

            return;
        }
        if (_tokens.Count >= CAPACITY)
        {
            _ = _tokens.Remove(_tokens.Keys.First());
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(KEY_BYTES));
        _tokens.Add(token, (now + _challengeLife, Minimal(change)));
        throw new ConfirmationException(token, change.Action, spec);
    }

    /// <summary>
    /// Stores only the receipt and operation binding for a manual call.
    /// </summary>
    /// <param name="change">
    /// Accepted manual request.
    /// </param>
    /// <param name="id">
    /// Dispatched attempt.
    /// </param>
    /// <param name="now">
    /// Server clock.
    /// </param>
    /// <returns>
    /// Accepted receipt.
    /// </returns>
    internal Receipt Remember(Change change, RunId id, DateTimeOffset now)
    {
        var receipt = new Receipt(null, id);
        if (_runs.Count >= CAPACITY)
        {
            _ = _runs.Remove(_runs.Keys.First());
        }

        _runs.Add((change.Actor, change.Key!), (now + _retryLife, Minimal(change), receipt));
        return receipt;
    }

    private static Change Minimal(Change change) =>
        change with { Draft = null, Confirmation = null, TypedName = null };

    private static bool Same(Change change, Change prior) => Minimal(change) == prior;

    private void Prune(DateTimeOffset now)
    {
        foreach (var pair in _tokens)
        {
            if (pair.Value.End <= now)
            {
                _ = _tokens.Remove(pair.Key);
            }
        }

        foreach (var pair in _runs)
        {
            if (pair.Value.End <= now)
            {
                _ = _runs.Remove(pair.Key);
            }
        }
    }

    private const int MAX_KEY = 128;
    private const int CAPACITY = 4096;
    private const int KEY_BYTES = 32;
    private static readonly TimeSpan _challengeLife = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _retryLife = TimeSpan.FromMinutes(5);
    private readonly Dictionary<string, (DateTimeOffset End, Change Change)> _tokens = [];
    private readonly Dictionary<(string, string),
        (DateTimeOffset End, Change Change, Receipt Receipt)> _runs = [];
}
