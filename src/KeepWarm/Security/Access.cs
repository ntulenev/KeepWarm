using System.Security.Cryptography;

using KeepWarm.Abstractions.Application;

using Microsoft.Extensions.Options;

namespace KeepWarm.Security;

/// <summary>
/// Verifies administrator and agent credentials without returning secrets.
/// </summary>
internal sealed class Access : IAccess
{
    /// <summary>
    /// Binds to the validated authentication settings.
    /// </summary>
    /// <param name="options">
    /// Host identities.
    /// </param>
    public Access(IOptions<AccessOptions> options)
    {
        _settings = options.Value;
    }

    /// <inheritdoc/>
    public bool Verify(string? login, string? password)
    {
        var known = _settings.Admins.TryGetValue(login ?? "", out var hash);
        return Credentials.Matches(hash ?? _settings.Admins.First().Value, password ?? "")
            && known;
    }

    /// <inheritdoc/>
    public string? Agent(string token)
    {
        var digest = Convert.FromHexString(Credentials.Digest(token));
        foreach (var pair in _settings.Tokens)
        {
            if (CryptographicOperations.FixedTimeEquals(
                digest, Convert.FromHexString(pair.Value)))
            {
                return pair.Key;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Allows(string name, string permission) =>
        _settings.Permissions.TryGetValue(name, out var grants) && grants.Contains(permission);

    private readonly AccessOptions _settings;
}
