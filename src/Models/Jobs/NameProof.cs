namespace KeepWarm.Models;

/// <summary>
/// An exact deletion confirmation that is never trimmed or logged.
/// </summary>
public sealed class NameProof
{
    /// <summary>
    /// Preserves a bounded candidate until the challenge is consumed.
    /// </summary>
    /// <param name="candidate">
    /// Untrusted typed name, without normalization.
    /// </param>
    public NameProof(string? candidate)
    {
        _candidate = candidate is { Length: > 0 and <= JobName.LIMIT } ? candidate : null;
    }

    /// <summary>
    /// Compares the supplied text with the original name.
    /// </summary>
    /// <param name="name">
    /// Name of the job requiring confirmation.
    /// </param>
    public bool Matches(JobName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return string.Equals(_candidate, name.Value, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override string ToString() => "[redacted]";

    private readonly string? _candidate;
}
