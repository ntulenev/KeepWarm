namespace KeepWarm.Models;

/// <summary>
/// Stable identity of a message shared by its individual channel receipts.
/// </summary>
public sealed record DeliveryKey
{
    /// <summary>
    /// Checks a bounded key before it can enter an HTTP header or the outbox.
    /// </summary>
    /// <param name="value">
    /// Event identifier or reporting period key.
    /// </param>
    public DeliveryKey(string? value)
    {
        Value = value is { Length: > 0 and <= LIMIT } &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? value : throw new InvalidFieldException("key", "Invalid notification key.");
    }

    /// <summary>
    /// The idempotency key in its stored representation.
    /// </summary>
    public string Value { get; }

    private const int LIMIT = 128;
}
