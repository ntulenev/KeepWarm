using System.Text.Json;

using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Fields submitted by an authenticated editor.
/// </summary>
/// <param name="Name">
/// Operator label.
/// </param>
/// <param name="Description">
/// Request purpose.
/// </param>
/// <param name="Url">
/// Absolute destination.
/// </param>
/// <param name="Method">
/// HTTP verb.
/// </param>
/// <param name="IntervalSeconds">
/// Repeat period.
/// </param>
/// <param name="TimeoutSeconds">
/// Request deadline.
/// </param>
/// <param name="Enabled">
/// Activation decision.
/// </param>
/// <param name="Body">
/// Exact outbound text.
/// </param>
/// <param name="ContentType">
/// Optional body type.
/// </param>
/// <param name="Portal">
/// Optional grouping.
/// </param>
public sealed record Draft(
    string? Name,
    string? Description,
    string? Url,
    string? Method,
    int IntervalSeconds,
    int TimeoutSeconds,
    bool Enabled,
    string? Body,
    string? ContentType,
    string? Portal = null)
{
    /// <summary>
    /// Converts external values to a validated job.
    /// </summary>
    /// <returns>
    /// Immutable configuration.
    /// </returns>
    public JobSpec Parse()
    {
        var payload = new Payload(Method, Body, ContentType);
        if (ContentType == "application/json")
        {
            try
            { using var valid = JsonDocument.Parse(Body!); }
            catch (JsonException)
            {
                throw new InvalidFieldException("body", "Enter valid JSON.");
            }
        }
        return new(new(Name), new(Description), new(Url), new(IntervalSeconds),
            new(TimeoutSeconds), Enabled, payload, PortalName.Parse(Portal));
    }
}
