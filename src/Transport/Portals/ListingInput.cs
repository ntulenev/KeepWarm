using KeepWarm.Models;

namespace KeepWarm.Transport;

/// <summary>
/// One approved job in the administrator's publication draft.
/// </summary>
/// <param name="Id">
/// Private job key.
/// </param>
/// <param name="Name">
/// Visitor-facing name.
/// </param>
/// <param name="Portal">
/// Public portal label.
/// </param>
public sealed record ListingInput(Guid Id, string? Name, string? Portal)
{
    /// <summary>
    /// Validates the identifier and both public labels.
    /// </summary>
    public PublicListing Parse()
    {
        if (string.IsNullOrWhiteSpace(Portal))
        {
            throw new InvalidFieldException("portal", "Enter a public portal name.");
        }

        return new(new(Id), new(Name), new(Portal));
    }
}
