# History and alerts

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

[Retention](#history-retention) · [Webhook](#webhook-delivery) · [Channels](#notification-channels) · [Certificates](#certificate-expiry-reminders) · [Incident history](#incident-history)

## History retention

![Shared history, storage health and alert controls](screenshots/settings.png)

Select a Settings heading to expand or collapse that section. Drafts stay in place while
you switch sections. Each save applies to its own section and closes Settings.
Pip opens the relevant section when you select a guide topic.

**Settings → History** controls one retention window across all portals. The default is **7 days**.
Choose 1–365 whole days and review the cutoff and estimated rows affected before confirming.
A reduction immediately hides older rows, including direct links. Increasing the window later
cannot recover expired data. PostgreSQL stores the policy and applies the same window to the
schedule change log. Cleanup runs at startup and hourly, deleting metrics in 5,000-row batches.
Failed cleanup retries after one minute. Records exactly at the cutoff remain visible.

- Completion time determines when an attempt counts. A skipped slot uses its scheduled time.
  The selected range includes its start and excludes its end. Times are stored in UTC.
- Manual and scheduled counts include cancellations. Skips are separate. Success percentage,
  mean latency and nearest-rank p95 include only successful and failed attempts.
- Dashboards for ranges over a day automatically refresh every five minutes. Use the
  refresh button for a current reading. Ten to twenty sites checked every ten minutes
  generate 10,080 to 20,160 events per week before manual runs. See the
  [reporting measurements](verification.md#reporting-for-10-to-20-sites).
- A partial history notice indicates limited coverage or missing writes. Check queued and
  dropped rows and the last cleanup in **Settings**. A new database starts with empty history.
- After queue overflow the writer needs to drain the backlog and commit a fresh batch
  before readiness, heartbeat and missed-slot notifications recover. The cumulative drop
  count remains visible. Reports overlapping a known loss window stay partial until it ages
  out. The writer saves these windows when storage recovers. It keeps up to 128 windows
  and combines the oldest pair when full. A crash before storage recovers can lose evidence.

## Webhook delivery

- Set `Webhook.Endpoint` in private host settings to an HTTPS receiver and optionally set
  `Webhook.ConsoleOrigin` to the HTTPS origin of the console. Restart, open **Settings** and
  enable delivery. The default threshold is three consecutive failures. Valid values are 1–100.
  Skips and cancellations have no effect. During maintenance the incident rule ignores
  observations for the affected portal. The server measures durations from acceptance and
  records maintenance status at completion, so queued results keep that status even after
  the window changes. Ending maintenance resumes scheduled calls on cadence.
- A webhook incident notification is a JSON POST with `eventId`, `jobId`, `portal`, `kind` (`opened` or `recovered`),
  `time` and `history`. The history link is relative when the console origin is unset.
  The event ID is also the `Idempotency-Key`. A committed reservation precedes each send.
  Delivery is at most once. A crash or failed request can leave an unconfirmed notification.
  KeepWarm reserves each configured channel before sending and stores its result for
  the shared retention period. **Accepted** means the provider accepted the request
  or the SMTP relay accepted the message. Inbox delivery is outside KeepWarm’s view.
  **Rejected** means the provider returned a negative response. Timeouts and interrupted
  sends remain **unknown**. The host never retries an ambiguous delivery. Receipts
  exclude destinations, request bodies, tokens and provider responses.
  Disabling the rule clears active incident state and unsent alerts.

## Notification channels

Configure any combination of the following private channels, then restart the host.
Open **Settings → Failure and recovery alerts** to change the switches and threshold.
The timing estimate uses the intervals of enabled jobs across all portals. If more than
one interval is in use, select one to preview it. This leaves the schedules unchanged.

With ten-minute checks and three consecutive failures, a new outage usually triggers an
alert after 20–30 minutes. The first failure can take up to ten minutes to observe, followed
by two more checks. This assumes a clear streak, uninterrupted scheduling and no manual
runs. Timeouts and delivery add delay. Manual results can advance or reset the streak.

- In **Settings**, choose one configured channel and confirm **Send test**. The
  synthetic message has its own receipt. It leaves schedules and incident counts
  unchanged. Check **Incidents** before sending a second test after a timeout.
- **Notify when monitoring resumes after a gap** is off by default. Enable it for one
  notice per newly committed interruption through your configured channels. The message
  gives the time monitoring resumed and the last heartbeat or shutdown. See **Incidents**
  without portal or job filters for delivery receipts. For an alert while the host is
  offline, use the [external heartbeat monitor](deployment.md#operating-one-instance).
- **Notify after two consecutive missed slots** starts off. Every 30 seconds the
  host checks for new overdue jobs and groups them by portal. Paused jobs and
  scheduled maintenance are excluded. A scheduled attempt ends suppression,
  including one that fails. Manual calls do not reset it. The HTTP failure rule
  works independently. A new cadence starts a fresh observation period.
- Use the existing HTTPS webhook or set `Messaging.TelegramToken` and `Messaging.ChatId`
  for [Telegram delivery](https://core.telegram.org/bots/api#sendmessage).
- Set `Messaging.SmtpHost`, `Messaging.Port` (default 587), `Messaging.From` and
  `Messaging.To` for one [STARTTLS relay](https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient.enablessl?view=net-10.0).
  Set `Messaging.User` and `Messaging.Password` together if authentication is required.
- Daily summaries cover the previous UTC day. Weekly summaries cover the last closed
  Monday-to-Monday UTC week. These are independent of incident alerts. The worker reserves
  the latest eligible period once and records unconfirmed deliveries. Short or rolling
  retention may omit the start of a calendar period. Reports flag partial coverage.
  Use at least eight days of history for complete weekly summaries after midnight.
  Settings warns when weekly summaries are selected with fewer than eight saved days.
  History also warns before a reduction that would affect an enabled weekly summary.

## Certificate expiry reminders

1. Configure a [notification channel](#notification-channels) and restart the host.
2. Open **Settings → Upcoming risks**. Review the shared warning and urgent windows.
   The defaults are 30 days and 7 days. Save any changes and reopen Settings.
3. In **Failure and recovery alerts**, select **Notify when TLS certificates approach expiry**
   and **Save alerts**. This option starts off and works independently of HTTP incident alerts.
4. See **Incidents → Notification history** for each channel’s result. Select **View certificate**
   to see the latest verified expiry. After a renewal, **Run now** can confirm the replacement.

Every five minutes the host checks the most recent verified expiry still in retained history
for each enabled HTTPS job outside maintenance. It sends no extra requests to your sites.
A failed TLS handshake cannot supply a new expiry. An observation can become stale, so a
reminder refers to the last verified certificate. No observation means no reminder.

A job first seen with 18 days left gets a warning, then an urgent notice at seven days.
If the first reading is already urgent, only that notice is sent. The reservation survives
restarts, disabling and re-enabling notifications, and expiration of delivery history.
It is keyed by job, health revision and exact certificate expiry. A new expiry or a change
that resets the job’s health history can start a new sequence. The reminder state is removed
when the job is deleted or the expiry passes the history cutoff.

Webhooks use `tls_warning` and `tls_urgent` with `eventId`, `time`, `jobId`, `portal` and
`expires`. A reservation is committed before the first send. Interrupted deliveries can
remain unknown and are never replayed. A reminder has no effect on incidents or uptime.

## Incident history

Select **Incidents** above the jobs list on the dashboard. **Active incidents** shows
open problems. **Notification history** shows opening and recovery messages, tests,
summaries, certificate reminders and monitoring notices within the selected range. A failed check is visible
in **Run history → Any outcome → failure** even when it sends no message.
[Follow a failed check with Pip](monitoring.md#follow-a-failed-check-with-pip).

![Certificate reminder and incidents with webhook and SMTP results](screenshots/incidents.png)

```mermaid
flowchart TD
    Run[Completed check] --> Rule{Incident rule}
    Rule -->|Threshold reached| Open[Open incident]
    Rule -->|Success while open| Close[Link recovery to opening]
    Open --> Claim[Claim notification once]
    Close --> Claim
    Digest[Daily or weekly digest] --> Claim
    Miss[Two missed slots when enabled] --> Batch[Group new warnings by portal]
    Batch --> Claim
    TLS[Verified TLS expiry] --> Threshold{New warning or urgent level?}
    Threshold -->|Yes, when enabled| Claim
    Claim --> Reserve[Reserve channel receipts]
    Test[Confirmed admin test] -->|One channel| Reserve
    Reserve --> Send[Send each channel once]
    Send --> Result[Accepted, rejected or unknown]
    Result --> Timeline[Incidents, REST and MCP]
```

## How incident decisions are committed

The writer evaluates each new metric once, in arrival order. The domain model
uses the current job's health revision, the retention floor, maintenance status
and the configured failure threshold. The metric, updated failure streak and
any notification commit together. Retrying a committed batch leaves the streak
and pending notifications unchanged.

```mermaid
sequenceDiagram
    participant W as History writer
    participant P as PostgreSQL
    participant M as IncidentState
    participant D as Delivery worker
    W->>P: Lock settings and jobs, insert new metrics
    P-->>W: Accepted event IDs and current streaks
    loop Each accepted observation
        W->>M: Apply result to current state
        M-->>W: Next state and optional notification
    end
    W->>P: Save streaks and notification links, then commit
    D->>P: Reserve a committed notification
```

For compatibility, the database trigger still handles direct metric inserts
from older writers. KeepWarm selects the domain path only for the current
transaction. The integration suite compares both paths on the same sequence
of failures, maintenance windows and recoveries.
