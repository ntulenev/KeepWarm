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
/// <param name="ExpectedCode">
/// Required HTTP response status.
/// </param>
/// <param name="Contains">
/// Required literal text.
/// </param>
/// <param name="JsonPath">
/// Dotted JSON property path.
/// </param>
/// <param name="JsonValue">
/// Expected JSON scalar.
/// </param>
/// <param name="SlowMs">
/// Slow response threshold in milliseconds.
/// </param>
/// <param name="Retries">
/// Additional GET attempts.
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
    string? Portal = null,
    int? ExpectedCode = null,
    string? Contains = null,
    string? JsonPath = null,
    string? JsonValue = null,
    int? SlowMs = null,
    int Retries = 0)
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
            new(TimeoutSeconds), Enabled, payload, new(Portal),
            new(ExpectedCode, Contains, JsonPath, JsonValue, SlowMs, Retries));
    }
}
