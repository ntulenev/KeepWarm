namespace KeepWarm.Models;

/// <summary>
/// One supported external notification destination.
/// </summary>
public sealed record DeliveryChannel
{
    /// <summary>
    /// Validates the channel before use.
    /// </summary>
    /// <param name="value">
    /// External channel.
    /// </param>
    public DeliveryChannel(string? value)
    {
        Value = value is "webhook" or "telegram" or "smtp"
            ? value
            : throw new InvalidFieldException("channel", "Unknown channel.");
    }

    /// <summary>
    /// Stable spelling used by external adapters.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// The webhook channel.
    /// </summary>
    public static DeliveryChannel Webhook { get; } = new("webhook");

    /// <summary>
    /// The telegram channel.
    /// </summary>
    public static DeliveryChannel Telegram { get; } = new("telegram");

    /// <summary>
    /// The smtp channel.
    /// </summary>
    public static DeliveryChannel Smtp { get; } = new("smtp");
}
