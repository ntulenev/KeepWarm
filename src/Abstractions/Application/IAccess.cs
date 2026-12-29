namespace KeepWarm.Abstractions.Application;

/// <summary>
/// Verifies the two independent access mechanisms.
/// </summary>
public interface IAccess
{
    /// <summary>
    /// Verifies an interactive login.
    /// </summary>
    /// <param name="login">
    /// Submitted name.
    /// </param>
    /// <param name="password">
    /// Submitted password.
    /// </param>
    /// <returns>
    /// Whether the administrator credentials match.
    /// </returns>
    bool Verify(string? login, string? password);

    /// <summary>
    /// Identifies the caller presenting an API key.
    /// </summary>
    /// <param name="token">
    /// Bearer credential.
    /// </param>
    /// <returns>
    /// Configured agent name or null.
    /// </returns>
    string? Agent(string token);

    /// <summary>
    /// Checks one named agent's permissions.
    /// </summary>
    /// <param name="name">
    /// Token owner.
    /// </param>
    /// <param name="permission">
    /// Requested operation.
    /// </param>
    /// <returns>
    /// Whether explicitly granted.
    /// </returns>
    bool Allows(string name, string permission);

    /// <summary>
    /// Determines whether an authenticated browser operator can only read.
    /// </summary>
    /// <param name="login">
    /// Configured operator name.
    /// </param>
    /// <returns>
    /// True for read-only access.
    /// </returns>
    bool IsReadOnly(string login);
}
