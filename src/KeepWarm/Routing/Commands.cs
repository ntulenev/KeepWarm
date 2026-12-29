using System.Security.Cryptography;
using System.Text.Json;

using KeepWarm.Models;
using KeepWarm.Transport;

namespace KeepWarm.Routing;

/// <summary>
/// Shared protocol boundary for agent and browser commands.
/// </summary>
internal static class Commands
{
    /// <summary>
    /// Binds a command to its caller, exact input and expected revision.
    /// </summary>
    /// <param name="http">
    /// Authenticated request.
    /// </param>
    /// <param name="action">
    /// Requested verb.
    /// </param>
    /// <param name="id">
    /// Existing schedule.
    /// </param>
    /// <param name="revision">
    /// Version read by the caller.
    /// </param>
    /// <param name="draft">
    /// Optional replacement settings.
    /// </param>
    /// <param name="key">
    /// Manual command identity.
    /// </param>
    /// <param name="confirmation">
    /// One-time approval token.
    /// </param>
    /// <param name="typedName">
    /// Explicit outbound DELETE confirmation.
    /// </param>
    /// <returns>
    /// Bound command.
    /// </returns>
    internal static Change Create(HttpContext http, string action, Guid? id, long? revision,
        Draft? draft, string? key, string? confirmation, string? typedName)
    {
        if (action is not ("create" or "edit" or "pause" or "resume" or "run" or "remove")
            || action == "create" != (id == null)
            || (action is "create" or "edit") != (draft != null))
        {
            throw new InvalidFieldException("action", "Check action, id and draft.");
        }

        if (draft != null && Uri.TryCreate(draft.Url, UriKind.Absolute, out var address)
            && address.IdnHost.TrimEnd('.').Equals(http.Request.Host.Host.TrimEnd('.'),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidFieldException("url", "KeepWarm cannot call itself.");
        }

        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(draft));
        return new(action, id == null ? null : new(id.Value),
            revision == null ? null : new(revision.Value), draft?.Parse(),
            http.User.Identity!.Name!, Convert.ToHexString(digest),
            key, confirmation, typedName, http.User.FindFirst("actor")!.Value);
    }
}
