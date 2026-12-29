using System.Net.Mail;

namespace KeepWarm.Outbound;

/// <summary>
/// Private Telegram and SMTP destinations, never returned through configuration APIs.
/// </summary>
internal sealed class MessagingOptions
{
    /// <summary>
    /// Returns true when all supplied channel options are complete and valid.
    /// </summary>
    /// <returns>
    /// Whether startup can proceed.
    /// </returns>
    internal bool Valid()
    {
        if (TelegramToken != null || ChatId != null)
        {
            if (string.IsNullOrWhiteSpace(ChatId) || string.IsNullOrWhiteSpace(TelegramToken)
                || !TelegramToken.All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '_' or '-'))
            {
                return false;
            }
        }

        return SmtpHost == null
            ? From == null && To == null && User == null && Password == null
            : !string.IsNullOrWhiteSpace(SmtpHost) && Port is > 0 and <= MAX_PORT &&
              MailAddress.TryCreate(From, out _) && MailAddress.TryCreate(To, out _) &&
              ((User == null && Password == null) ||
               (!string.IsNullOrWhiteSpace(User) && !string.IsNullOrEmpty(Password)));
    }

    /// <summary>
    /// Whether a messaging channel is active.
    /// </summary>
    internal bool Configured => TelegramToken != null || SmtpHost != null;

    /// <summary>
    /// Private bot credential.
    /// </summary>
    public string? TelegramToken { get; set; }
    /// <summary>
    /// Telegram conversation identifier.
    /// </summary>
    public string? ChatId { get; set; }
    /// <summary>
    /// Administrator-provided SMTP relay.
    /// </summary>
    public string? SmtpHost { get; set; }
    /// <summary>
    /// STARTTLS submission port.
    /// </summary>
    public int Port { get; set; } = 587;
    /// <summary>
    /// Sender mailbox.
    /// </summary>
    public string? From { get; set; }
    /// <summary>
    /// Recipient mailbox.
    /// </summary>
    public string? To { get; set; }
    /// <summary>
    /// Optional SMTP account.
    /// </summary>
    public string? User { get; set; }
    /// <summary>
    /// Optional SMTP credential.
    /// </summary>
    public string? Password { get; set; }

    private const int MAX_PORT = 65535;
}
