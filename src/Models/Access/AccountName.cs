namespace KeepWarm.Models;

/// <summary>
/// Shared spelling rules for account keys in host configuration.
/// </summary>
public static class AccountName
{
    /// <summary>
    /// Checks a login or agent name without rewriting its spelling.
    /// </summary>
    /// <param name="value">
    /// Proposed account key.
    /// </param>
    internal static bool Valid(string? value) =>
        value is { Length: > 0 and <= LIMIT } && !value.Contains(':') &&
        value == value.Trim() && !value.Any(char.IsControl);

    private const int LIMIT = 100;
}
