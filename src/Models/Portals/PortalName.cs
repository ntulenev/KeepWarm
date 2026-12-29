namespace KeepWarm.Models;

/// <summary>
/// Validates the shared label used to group jobs and retained history.
/// </summary>
public static class PortalName
{
    /// <summary>
    /// Resolves a validated portal label.
    /// </summary>
    /// <param name="value">
    /// Operator supplied label.
    /// </param>
    /// <returns>
    /// Canonical name.
    /// </returns>
    public static string Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DEFAULT;
        }

        var name = value.Trim();
        const int longest = 80;
        if (name.Length > longest || name.Any(char.IsControl))
        {
            throw new InvalidFieldException("portal", "Choose a portal name up to 80 characters.");
        }

        return name;
    }

    /// <summary>
    /// Default grouping for existing jobs.
    /// </summary>
    public const string DEFAULT = "Ungrouped";
}
