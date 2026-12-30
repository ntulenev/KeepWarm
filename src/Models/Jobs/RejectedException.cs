namespace KeepWarm.Models;

/// <summary>
/// Reports a known catalogue conflict.
/// </summary>
/// <param name="code">
/// Stable failure category.
/// </param>
public sealed class RejectedException(RejectionCode code) : Exception(code?.Value)
{
    /// <summary>
    /// Machine-readable failure category.
    /// </summary>
    public RejectionCode Code { get; } = code ?? throw new ArgumentNullException(nameof(code));
}
