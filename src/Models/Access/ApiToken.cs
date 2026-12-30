namespace KeepWarm.Models;

/// <summary>
/// An opaque agent bearer token with no serializable secret property.
/// </summary>
public sealed class ApiToken
{
    /// <summary>
    /// Checks the submitted credential without trimming or logging it.
    /// </summary>
    /// <param name="value">
    /// Unmodified agent bearer token.
    /// </param>
    public ApiToken(string? value)
    {
        _value = IsValid(value) ? value! :
            throw new InvalidFieldException("token", "Invalid credential.");
    }

    /// <summary>
    /// Rejects missing, malformed or oversized credentials.
    /// </summary>
    /// <param name="value">
    /// Unmodified credential.
    /// </param>
    public static bool IsValid(string? value) =>
        value is { Length: > 0 and <= LIMIT } &&
        !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));

    /// <summary>
    /// Returns the exact secret for the credential verifier.
    /// </summary>
    public string Reveal() => _value;

    /// <inheritdoc/>
    public override string ToString() => "[redacted]";

    /// <summary>
    /// Maximum accepted credential length.
    /// </summary>
    public const int LIMIT = 1024;
    private readonly string _value;
}
