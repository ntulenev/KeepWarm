using System.Collections.Frozen;
using System.Security.Cryptography;

using KeepWarm.Abstractions.Application;
using KeepWarm.Models;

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
        var settings = options.Value;
        _clock = clock;
        _admins = settings.Admins.ToFrozenDictionary(p => new AdminLogin(p.Key), p => p.Value);
        _readers = settings.ReadOnlyAdmins.Select(name => new AdminLogin(name))
            .ToFrozenSet();
        _tokens = settings.Tokens.ToFrozenDictionary(p => new AgentName(p.Key),
            p => Convert.FromHexString(p.Value));
        _expires = settings.Expires.ToFrozenDictionary(p => new AgentName(p.Key), p => p.Value);
        _permissions = settings.Permissions.ToFrozenDictionary(p => new AgentName(p.Key),
            p => p.Value.Select(v => new AgentGrant(v)).ToFrozenSet());
    }

    /// <inheritdoc/>
    public bool Verify(AdminLogin login, AdminPassword password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var known = _admins.TryGetValue(login, out var hash);
        return Credentials.Matches(hash ?? _admins.First().Value, password.Reveal()) && known;
    }

    /// <inheritdoc/>
    public AgentName? Agent(ApiToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        var digest = Convert.FromHexString(Credentials.Digest(token.Reveal()));
        foreach (var pair in _tokens)
        {
            if (CryptographicOperations.FixedTimeEquals(digest, pair.Value))
            {
                return _expires.TryGetValue(pair.Key, out var expiry) &&
                    _clock.GetUtcNow() >= expiry ? null : pair.Key;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Allows(AgentName name, AgentGrant permission) =>
        _permissions.TryGetValue(name, out var grants) && grants.Contains(permission);

    /// <inheritdoc/>
    public bool IsReadOnly(AdminLogin login)
    {
        ArgumentNullException.ThrowIfNull(login);
        return _readers.Any(reader => reader.Value.Equals(login.Value, StringComparison.OrdinalIgnoreCase));
    }

    private readonly TimeProvider _clock;
    private readonly FrozenDictionary<AdminLogin, string> _admins;
    private readonly FrozenSet<AdminLogin> _readers;
    private readonly FrozenDictionary<AgentName, byte[]> _tokens;
    private readonly FrozenDictionary<AgentName, DateTimeOffset> _expires;
    private readonly FrozenDictionary<AgentName, FrozenSet<AgentGrant>> _permissions;
}
