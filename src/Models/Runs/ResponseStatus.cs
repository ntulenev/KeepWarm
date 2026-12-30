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
        Value = value is >= MINIMUM and <= MAXIMUM ? value :
            throw new InvalidFieldException("code", "Enter an HTTP status from 100 to 599.");
    }

    /// <summary>
    /// Validated status.
    /// </summary>
    public int Value { get; }

    private const int MINIMUM = 100;
    private const int MAXIMUM = 599;
}
