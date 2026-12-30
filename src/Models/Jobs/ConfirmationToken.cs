namespace KeepWarm.Models;

/// <summary>
/// Single-use command confirmation.
/// </summary>
public sealed record ConfirmationToken
{
    /// <summary>
    /// Validates the supplied value without normalizing it.
    /// </summary>
    /// <param name="value">
    /// Single-use command confirmation.
    /// </param>
    public ConfirmationToken(string? value)
    {
        Value = value is { Length: SIZE } && value.All(Uri.IsHexDigit)
            ? value : throw new RejectedException(RejectionCode.InvalidConfirmation);
    }

    /// <summary>
    /// Reveals the one-time token to the requesting transport.
    /// </summary>
    public string Reveal() => Value;

    /// <inheritdoc/>
    public override string ToString() => "[redacted]";

    private const int SIZE = 64;
    /// <summary>
    /// Exact value used for record equality within the command boundary.
    /// </summary>
    internal string Value { get; }
}
