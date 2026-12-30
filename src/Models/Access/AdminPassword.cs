namespace KeepWarm.Models;

/// <summary>
/// An opaque administrator password with no serializable secret property.
/// </summary>
public sealed class AdminPassword
{
    /// <summary>
    /// Checks the submitted credential without trimming or logging it.
    /// </summary>
    /// <param name="value">
    /// Unmodified administrator password.
    /// </param>
    public AdminPassword(string? value)
    {
        _value = IsValid(value) ? value! :
            throw new InvalidFieldException("password", "Invalid credential.");
    }

    /// <summary>
    /// Rejects missing, malformed or oversized credentials.
    /// </summary>
    /// <param name="value">
    /// Unmodified credential.
    /// </param>
    public static bool IsValid(string? value) =>
        value is { Length: > 0 and <= LIMIT } &&
        !string.IsNullOrWhiteSpace(value) && !value.Contains('\0');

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
