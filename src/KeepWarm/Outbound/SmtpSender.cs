using System.Net;
using System.Net.Mail;

using KeepWarm.Models;

using Microsoft.Extensions.Options;

namespace KeepWarm.Outbound;

/// <summary>
/// Delivers a notification using SMTP.
/// </summary>
/// <param name="settings">
/// Validated destination settings.
/// </param>
internal sealed class SmtpSender(IOptions<MessagingOptions> settings) : IChannelSender
{
    /// <inheritdoc/>
    public DeliveryChannel Channel => DeliveryChannel.Smtp;

    /// <inheritdoc/>
    public bool Configured => settings.Value.SmtpHost != null;

    /// <inheritdoc/>
    public async Task<bool> SendAsync(DeliveryMessage message, CancellationToken token)
    {
        var options = settings.Value;
        using var relay = new SmtpClient(options.SmtpHost!, options.Port) { EnableSsl = true };
        if (options.User != null)
        {
            relay.Credentials = new NetworkCredential(options.User, options.Password);
        }

        using var mail = new MailMessage(options.From!, options.To!, "KeepWarm monitoring", message.Text);
        try
        {
            await relay.SendMailAsync(mail, token);
            return true;
        }
        catch (SmtpException error) when (error.StatusCode != SmtpStatusCode.GeneralFailure)
        {
            return false;
        }
    }
}
