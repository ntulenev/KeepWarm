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
    /// <param name="clock">
    /// Host clock for token expiry.
    /// </param>
    public Access(IOptions<AccessOptions> options, TimeProvider clock)
    {
        _settings = options.Value;
        _clock = clock;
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
                return _settings.Expires.TryGetValue(pair.Key, out var expiry) &&
                    _clock.GetUtcNow() >= expiry ? null : pair.Key;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Allows(string name, string permission) =>
        _settings.Permissions.TryGetValue(name, out var grants) && grants.Contains(permission);

    /// <inheritdoc/>
    public bool IsReadOnly(string login) =>
        _settings.ReadOnlyAdmins.Contains(login, StringComparer.OrdinalIgnoreCase);

    private readonly TimeProvider _clock;
    private readonly AccessOptions _settings;
}
