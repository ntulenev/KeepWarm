namespace KeepWarm.Transport;

/// <summary>
/// Administrator credentials submitted over HTTPS.
/// </summary>
/// <param name="LoginName">
/// Configured operator name.
/// </param>
/// <param name="Password">
/// Unhashed input for verification.
/// </param>
public sealed record Login(string? LoginName, string? Password);
