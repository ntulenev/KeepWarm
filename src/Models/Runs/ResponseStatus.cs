namespace KeepWarm.Models;

/// <summary>
/// An HTTP response status code.
/// </summary>
public sealed record ResponseStatus
{
    /// <summary>
    /// Checks the status range.
    /// </summary>
    /// <param name="value">
    /// Numeric code received from the server.
    /// </param>
    public ResponseStatus(int value)
    {
        Value = IsValid(value) ? value :
            throw new InvalidFieldException("code", "Enter an HTTP status from 100 to 599.");
    }

    /// <summary>
    /// Checks the status range before recording an external response.
    /// </summary>
    /// <param name="value">
    /// HTTP status received from the transport.
    /// </param>
    public static bool IsValid(int value) => value is >= MINIMUM and <= MAXIMUM;

    /// <summary>
    /// Validated status.
    /// </summary>
    public int Value { get; }

    private const int MINIMUM = 100;
    private const int MAXIMUM = 599;
}
