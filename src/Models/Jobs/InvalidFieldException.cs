namespace KeepWarm.Models;

/// <summary>
/// Reports a rejected job field using a safe validation message.
/// </summary>
/// <param name="field">
/// Input member.
/// </param>
/// <param name="message">
/// Operator-facing reason.
/// </param>
public sealed class InvalidFieldException(string field, string message) : Exception(message)
{
    /// <summary>
    /// Name of the rejected input member.
    /// </summary>
    public string Field { get; } = field;
}
