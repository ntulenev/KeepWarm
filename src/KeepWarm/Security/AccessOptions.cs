using KeepWarm.Models;

namespace KeepWarm.Security;

/// <summary>
/// Host-owned authentication settings, loaded once at startup.
/// </summary>
internal sealed class AccessOptions
{
    /// <summary>
    /// Maps unique administrator logins to password hashes.
    /// </summary>
    public Dictionary<string, string> Admins { get; set; } = [];

    /// <summary>
    /// Maps independent agent identities to token digests.
    /// </summary>
    public Dictionary<string, string> Tokens { get; set; } = [];

    /// <summary>
    /// Explicit extra permissions for named tokens. The default is read only.
    /// </summary>
    public Dictionary<string, string[]> Permissions { get; set; } = [];

    /// <summary>
    /// Administrators restricted to reporting and history.
    /// </summary>
    public string[] ReadOnlyAdmins { get; set; } = [];

    /// <summary>
    /// Optional absolute expiry per named bearer token.
    /// </summary>
    public Dictionary<string, DateTimeOffset> Expires { get; set; } = [];

    /// <summary>
    /// Validates every identity before allowing the host to accept traffic.
    /// </summary>
    /// <returns>
    /// Whether all configured credentials are well formed.
    /// </returns>
    internal bool Valid()
    {
        const int digestLength = 64;
        return ReadOnlyAdmins.All(name => AdminLogin.IsValid(name) && Admins.ContainsKey(name))
            && Expires.Keys.All(Tokens.ContainsKey)
            && Permissions.All(p => Tokens.ContainsKey(p.Key)
                && p.Value != null && p.Value.All(AgentGrant.IsValid))
            && Tokens.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() == Tokens.Count
            && Admins.Count > 0 && Admins.All(p => AdminLogin.IsValid(p.Key)
            && Credentials.Valid(p.Value))
            && Tokens.All(p => AgentName.IsValid(p.Key)
                && p.Value is { Length: digestLength } && p.Value.All(Uri.IsHexDigit));
    }
}
