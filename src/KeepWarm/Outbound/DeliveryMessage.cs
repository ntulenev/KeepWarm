using System.Collections.Immutable;
using System.Text.Json;

using KeepWarm.Models;

namespace KeepWarm.Outbound;

/// <summary>
/// Builds matching receipt, text and webhook data from a single notification.
/// </summary>
internal sealed record DeliveryMessage
{
    private DeliveryMessage(DeliveryEvent item, string text, JsonElement webhook)
    {
        Item = item;
        Text = text;
        Webhook = webhook;
    }

    /// <summary>
    /// Creates a diagnostic with a fresh delivery key.
    /// </summary>
    /// <param name="now">
    /// Time reported by the host clock.
    /// </param>
    internal static DeliveryMessage Test(DateTimeOffset now)
    {
        var item = new DeliveryEvent(new(Guid.NewGuid().ToString()), DeliveryKind.Test, now);
        const string message = "KeepWarm channel test. No incident or job was changed.";
        return new(item, message, JsonSerializer.SerializeToElement(
            new { kind = item.Kind.Value, message, eventId = item.Key.Value, item.Time },
            JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Formats an incident without the request target or body.
    /// </summary>
    /// <param name="notice">
    /// Reserved incident transition.
    /// </param>
    /// <param name="console">
    /// Optional origin of the operator console.
    /// </param>
    internal static DeliveryMessage Incident(Notice notice, Uri? console)
    {
        var origin = console?.GetLeftPart(UriPartial.Authority);
        var history = origin + "/#history?detail=run&id=" + notice.EventId.Value;
        var text = $"KeepWarm {notice.Kind.Value} · {notice.Portal.Value} · job {notice.JobId.Value} · {notice.Time:u}";
        var item = new DeliveryEvent(new(notice.EventId.Value.ToString()), notice.Kind, notice.Time);
        return new(item, origin == null ? text : text + " " + history, JsonSerializer.SerializeToElement(new
        {
            eventId = notice.EventId.Value,
            jobId = notice.JobId.Value,
            portal = notice.Portal.Value,
            kind = notice.Kind.Value,
            notice.Time,
            history
        }, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Formats the totals of a closed reporting window.
    /// </summary>
    /// <param name="cadence">
    /// Daily or weekly delivery.
    /// </param>
    /// <param name="period">
    /// Window represented by the digest.
    /// </param>
    /// <param name="counts">
    /// Totals for that window.
    /// </param>
    /// <param name="partial">
    /// Whether the report covers only part of the window.
    /// </param>
    internal static DeliveryMessage Digest(DigestCadence cadence, Period period, Statistics counts, bool partial)
    {
        var kind = cadence.Value;
        var end = period.To;
        var item = new DeliveryEvent(new($"{kind}-{end:yyyyMMdd}"), new(kind), end);
        var text = $"KeepWarm {kind} to {end:u} · {counts.Success} passed · {counts.Failed} failed · " +
            $"{counts.Skipped} skipped · {counts.Cancelled} cancelled" + (partial ? " · partial coverage" : "");
        return new(item, text, JsonSerializer.SerializeToElement(new
        {
            kind,
            period.From,
            period.To,
            partial,
            counts.Success,
            counts.Failed,
            counts.Skipped,
            counts.Cancelled,
            counts.Rate,
            counts.Average,
            counts.P95
        }, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Formats a claimed episode for one portal.
    /// </summary>
    /// <param name="item">
    /// Missed-check reservation.
    /// </param>
    /// <param name="portal">
    /// Affected portal.
    /// </param>
    /// <param name="jobIds">
    /// Schedules included in the reservation.
    /// </param>
    internal static DeliveryMessage Missed(DeliveryEvent item, PortalName portal, ImmutableArray<JobId> jobIds)
    {
        if (item.Kind != DeliveryKind.Missed || jobIds.IsDefaultOrEmpty)
        {
            throw new InvalidFieldException("kind", "Expected missed checks for at least one job.");
        }

        var text = $"KeepWarm missed checks · {portal.Value} · {jobIds.Length} affected · {item.Time:u}";
        return new(item, text, JsonSerializer.SerializeToElement(new
        {
            eventId = item.Key.Value,
            kind = item.Kind.Value,
            item.Time,
            portal = portal.Value,
            jobIds = jobIds.Select(id => id.Value)
        }, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Projects certificate reminders without the requested URL or response content.
    /// </summary>
    /// <param name="alert">
    /// Reserved reminder.
    /// </param>
    internal static DeliveryMessage Certificate(CertificateAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var item = alert.Item;
        var level = item.Kind == DeliveryKind.CertificateUrgent ? "urgent" : "warning";
        var text = $"KeepWarm TLS {level} · {alert.Portal.Value} · job {alert.Job.Value} · " +
            $"last verified certificate expiry {alert.Expires:u}";
        return new(item, text, JsonSerializer.SerializeToElement(new
        {
            eventId = item.Key.Value,
            kind = item.Kind.Value,
            item.Time,
            jobId = alert.Job.Value,
            portal = alert.Portal.Value,
            alert.Expires
        }, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Describes a monitoring interruption without target or incident details.
    /// </summary>
    /// <param name="gap">
    /// Newly recorded gap.
    /// </param>
    internal static DeliveryMessage Resumed(MonitoringGap gap)
    {
        ArgumentNullException.ThrowIfNull(gap);
        var item = new DeliveryEvent(new(Guid.NewGuid().ToString()), DeliveryKind.Resumed, gap.To);
        var qualifier = gap.Estimated ? "last heartbeat" : "shutdown";
        var text = $"KeepWarm monitoring resumed at {gap.To:u} · {qualifier} at {gap.From:u}";
        return new(item, text, JsonSerializer.SerializeToElement(new
        {
            eventId = item.Key.Value,
            kind = item.Kind.Value,
            item.Time,
            gap.From,
            gap.To,
            gap.Estimated
        }, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Reservation identity and time.
    /// </summary>
    internal DeliveryEvent Item { get; }

    /// <summary>
    /// Redacted human-readable message.
    /// </summary>
    internal string Text { get; }

    /// <summary>
    /// Webhook fields selected for this notification kind.
    /// </summary>
    internal JsonElement Webhook { get; }
}
