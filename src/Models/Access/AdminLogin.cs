namespace KeepWarm.Models;

/// <summary>
/// The exact administrator login used for account lookup.
/// </summary>
public sealed record AdminLogin
{
    /// <summary>
    /// Rejects an invalid administrator login.
    /// </summary>
    /// <param name="value">
    /// Configured or submitted account name.
    /// </param>
    public AdminLogin(string? value)
    {
        Value = IsValid(value) ? value! :
            throw new InvalidFieldException("loginName", "Invalid administrator login.");
    }

    /// <summary>
    /// Checks the name without throwing on malformed input.
    /// </summary>
    /// <param name="value">
    /// Candidate account name.
    /// </param>
    public static bool IsValid(string? value) => AccountName.Valid(value);

    /// <summary>
    /// Case-sensitive account key.
    /// </summary>
    public string Value { get; }
}
