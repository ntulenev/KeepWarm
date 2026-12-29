using System.Diagnostics.CodeAnalysis;

namespace KeepWarm.Models;

/// <summary>
/// A case-sensitive portal label with a canonical default for legacy jobs.
/// </summary>
public readonly record struct PortalName
{
    /// <summary>
    /// Trims and validates a label at the application boundary.
    /// </summary>
    /// <param name="value">
    /// Operator label or null to use the default portal.
    /// </param>
    public PortalName(string? value)
    {
        var label = value?.Trim();
        if (string.IsNullOrEmpty(label) || label == DEFAULT)
        {
            Value = null;
            return;
        }

        if (label.Length > LIMIT || label.Any(char.IsControl))
        {
            throw new InvalidFieldException("portal", "Choose a portal name up to 80 characters.");
        }

        Value = label;
    }

    /// <summary>
    /// Distinguishes an omitted filter from the default portal.
    /// </summary>
    /// <param name="value">
    /// Optional query parameter.
    /// </param>
    /// <returns>
    /// A validated label or null to match every portal.
    /// </returns>
    public static PortalName? Filter(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : new PortalName(value);

    /// <summary>
    /// Normalized display and storage representation.
    /// </summary>
    [AllowNull]
    public string Value => field ?? DEFAULT;

    private const int LIMIT = 80;
    private const string DEFAULT = "Ungrouped";
}
