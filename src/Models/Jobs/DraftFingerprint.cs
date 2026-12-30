namespace KeepWarm.Models;

/// <summary>
/// SHA-256 digest of the submitted draft.
/// </summary>
public sealed record DraftFingerprint
{
    /// <summary>
    /// Validates the supplied value without normalizing it.
    /// </summary>
    /// <param name="value">
    /// SHA-256 digest of the submitted draft.
    /// </param>
    public DraftFingerprint(string? value)
    {
        Value = value is { Length: SIZE } && value.All(Uri.IsHexDigit)
            ? value : throw new InvalidFieldException("fingerprint", "Invalid draft digest.");
    }

    /// <inheritdoc/>
    public override string ToString() => "[redacted]";

    private const int SIZE = 64;
    /// <summary>
    /// Exact value used for record equality within the command boundary.
    /// </summary>
    internal string Value { get; }
}
