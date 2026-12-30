namespace KeepWarm.Models;

/// <summary>
/// Client key for retrying one manual run.
/// </summary>
public sealed record IdempotencyKey
{
    /// <summary>
    /// Validates the supplied value without normalizing it.
    /// </summary>
    /// <param name="value">
    /// Client key for retrying one manual run.
    /// </param>
    public IdempotencyKey(string? value)
    {
        Value = value is { Length: <= LIMIT } &&
            !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl)
            ? value : throw new InvalidFieldException("idempotencyKey", "Supply a unique Idempotency-Key.");
    }

    /// <inheritdoc/>
    public override string ToString() => "[redacted]";

    private const int LIMIT = 128;
    /// <summary>
    /// Exact value used for record equality within the command boundary.
    /// </summary>
    internal string Value { get; }
}
