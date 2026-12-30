namespace KeepWarm.Models;

/// <summary>
/// Category of an incident, scheduled summary or diagnostic message.
/// </summary>
public sealed record DeliveryKind
{
    /// <summary>
    /// Validates the kind before use.
    /// </summary>
    /// <param name="value">
    /// External kind.
    /// </param>
    public DeliveryKind(string? value)
    {
        Value = value is "opened" or "recovered" or "missed" or "test" or "daily" or "weekly" or "resumed"
            or "tls_warning" or "tls_urgent"
            ? value
            : throw new InvalidFieldException("kind", "Unknown kind.");
    }

    /// <summary>
    /// Stable spelling used by external adapters.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The opened kind.
    /// </summary>
    public static DeliveryKind Opened { get; } = new("opened");

    /// <summary>
    /// The recovered kind.
    /// </summary>
    public static DeliveryKind Recovered { get; } = new("recovered");

    /// <summary>
    /// The missed kind.
    /// </summary>
    public static DeliveryKind Missed { get; } = new("missed");

    /// <summary>
    /// Scheduler observations resumed after an interruption.
    /// </summary>
    public static DeliveryKind Resumed { get; } = new("resumed");

    /// <summary>
    /// First notice of an approaching certificate expiry.
    /// </summary>
    public static DeliveryKind CertificateWarning { get; } = new("tls_warning");

    /// <summary>
    /// Final reminder for an urgent or elapsed verified expiry.
    /// </summary>
    public static DeliveryKind CertificateUrgent { get; } = new("tls_urgent");

    /// <summary>
    /// The test kind.
    /// </summary>
    public static DeliveryKind Test { get; } = new("test");

    /// <summary>
    /// The daily kind.
    /// </summary>
    public static DeliveryKind Daily { get; } = new("daily");

    /// <summary>
    /// The weekly kind.
    /// </summary>
    public static DeliveryKind Weekly { get; } = new("weekly");
}
