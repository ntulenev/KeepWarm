using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Projects a redacted notification attempt.
/// </summary>
/// <param name="Channel">
/// Delivery channel.
/// </param>
/// <param name="Outcome">
/// Recorded delivery state.
/// </param>
/// <param name="Attempted">
/// Time of reservation.
/// </param>
/// <param name="Completed">
/// Time of completion.
/// </param>
public sealed record ChannelResponse(
    string Channel,
    string Outcome,
    DateTimeOffset? Attempted,
    DateTimeOffset? Completed)
{
    /// <summary>
    /// Selects the fields shared by HTTP and MCP clients.
    /// </summary>
    /// <param name="value">
    /// Domain result.
    /// </param>
    public static ChannelResponse From(ChannelResult value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value.Channel.Value, value.Outcome.Value, value.Attempted, value.Completed);
    }
}
