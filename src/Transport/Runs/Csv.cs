using System.Globalization;

using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// Projects redacted run history to spreadsheet-safe UTF-8 CSV.
/// </summary>
public static class Csv
{
    /// <summary>
    /// Writes one heading or event record, with quoted and escaped fields.
    /// </summary>
    /// <param name="run">
    /// Event to export, or null for the heading.
    /// </param>
    /// <returns>
    /// CSV record without the line terminator.
    /// </returns>
    public static string Row(Run? run)
    {
        if (run == null)
        {
            return "Event ID,Job ID,Time UTC,Portal,Job,Method,Trigger,Outcome,HTTP,Duration ms,Retries,Reason";
        }

        return string.Join(',', run.Id.Value, run.JobId.Value, run.Time.ToString("O", CultureInfo.InvariantCulture),
            Field(run.Portal.Value), Field(run.Name.Value), run.Method.Value, run.Due == null ? "manual" : "scheduled",
            run.Outcome.Value, run.Result?.Code?.Value, run.Result?.DurationMs, run.Result?.Retries, Field(run.Skip?.Value ?? run.Result?.Error?.Value ?? ""));
    }

    private static string Field(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0]))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
