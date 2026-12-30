using System.Text.Json;

using KeepWarm.Models;

namespace KeepWarm.Outbound;

/// <summary>
/// Checks bounded HTTP response content independently of retry scheduling.
/// </summary>
internal static class ResponseInspector
{
    /// <summary>
    /// Checks the size, status and optional response assertions.
    /// </summary>
    /// <param name="response">
    /// Response with unread content.
    /// </param>
    /// <param name="checks">
    /// Assertions configured for the job.
    /// </param>
    /// <param name="cap">
    /// Maximum number of bytes accepted.
    /// </param>
    /// <param name="deadline">
    /// Shared request cancellation and deadline.
    /// </param>
    internal static async Task<string?> InspectAsync(HttpResponseMessage response, ResponseChecks checks,
        int cap, CancellationToken deadline)
    {
        string? failure = null;
        using var body = await response.Content.ReadAsStreamAsync(deadline);
        const int chunk = 16 * 1024;
        using var capture = checks.Contains != null || checks.JsonPath != null ? new MemoryStream() : null;
        var buffer = new byte[chunk];
        long total = 0;
        while (await body.ReadAsync(buffer, deadline) is var read && read > 0)
        {
            total += read;
            if (total <= cap)
            {
                capture?.Write(buffer, 0, read);
                continue;
            }

            failure = RunError.OVERSIZE;
            break;
        }
        if (checks.ExpectedCode is { } expected ? (int)response.StatusCode != expected.Value : !response.IsSuccessStatusCode)
        {
            failure ??= RunError.HTTP;
        }
        else if (failure == null && capture != null && !Matches(capture, checks))
        {
            failure = RunError.CONTENT;
        }
        return failure;
    }

    private static bool Matches(MemoryStream stream, ResponseChecks checks)
    {
        var data = stream.GetBuffer().AsMemory(0, checked((int)stream.Length));
        if (checks.Contains != null && !System.Text.Encoding.UTF8.GetString(data.Span)
            .Contains(checks.Contains, StringComparison.Ordinal))
        {
            return false;
        }

        if (checks.JsonPath == null)
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(data);
            var value = document.RootElement;
            foreach (var part in checks.JsonPath.Split('.'))
            {
                if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(part, out value))
                {
                    return false;
                }
            }

            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() == checks.JsonValue,
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null
                    => value.GetRawText() == checks.JsonValue,
                JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Array => false,
                _ => false
            };
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
