namespace KeepWarm.Models;

/// <summary>
/// Reports a known catalogue conflict.
/// </summary>
/// <param name="code">
/// Stable failure category.
/// </param>
public sealed class RejectedException(string code) : Exception(code)
{
    /// <summary>
    /// Machine-readable failure category.
    /// </summary>
    public string Code { get; } = code;
}
