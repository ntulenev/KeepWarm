# Monitoring and run history

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

[First check](#try-a-public-health-check) · [Scheduled checks](#are-the-checks-running) · [Risks](#upcoming-risks) · [Coverage](#monitoring-coverage) · [Failures](#investigate-a-failure) · [Public dashboard](#publish-a-read-only-dashboard)

## Meet Pip

Pip opens after the first successful load of the signed-in console. Select her in the
lower-right corner to reopen the guide. Pick a topic or use **Back** and **Next** to
highlight the relevant control. The guide follows the current page and moves into open
dialogs. Read-only accounts get reporting and inspection topics.

![Pip highlighting the request activity chart in KeepWarm](screenshots/pip.png)

### Follow a failed check with Pip

1. On **Dashboard**, select **Find notifications** in Pip’s **Guide topic** menu.
   Pip highlights **Incidents** above the job list. Open it for **Active incidents**.
   **View opening** shows the check that crossed the threshold. **Latest failure**
   opens the most recent failed check for that incident.
2. Choose **Trace delivery** in Pip’s guide. Under **Notification history** each
   configured channel has its own result. [See the delivery example](alerts.md#incident-history).
   Widen the time range and clear filters to find older or host-wide messages.
3. Close the dialog and choose **Find failures** in Pip’s guide. In **Run history**,
   set **Any outcome** to **failure** and pick a row. A check appears here even if
   notifications are disabled or the threshold has not been reached.

[![Pip highlighting Notification history in the Incidents panel](screenshots/pip-deliveries.png)](screenshots/pip-deliveries.png)

With a threshold of three and notifications enabled, the first two consecutive
failures appear in history. The third opens an incident and triggers a notification.
More failures keep the same incident open. The next success sends one recovery.
Both scheduled and manual results count. Skips, cancellations and results during
maintenance leave the incident streak unchanged.

Administrators can open **Settings** and choose **Set up notifications** or
**Check delivery** in Pip’s guide. If the switches are unavailable, configure a
[private channel](alerts.md#notification-channels) and restart. **Queued** and
**unconfirmed** describe outgoing messages. Use **Run history** for failure counts.

### Try a public health check

1. As an administrator, open Pip on **Dashboard** or **Jobs** and choose **Try GitHub Status**.
   This opens an editable draft for the [public GitHub Status API](https://www.githubstatus.com/api#status).
2. Review the GET URL `https://www.githubstatus.com/api/v2/status.json`, ten-minute interval,
   ten-second timeout and zero retries. Under **Response checks and retries** look for HTTP
   200 and a JSON path of `status.indicator` with expected value `none`. A different indicator
   means the check fails even when the status page responds successfully.
3. Choose **Save paused**. The saved job opens in its details panel. **Run now** sends one
   real request from the KeepWarm host to GitHub. Inspect the result and leave the job paused
   or remove it when finished. **Resume** starts recurring checks.

![Pip explaining the HTTP and JSON checks in the GitHub Status example](screenshots/example.png)

Opening Pip and filling the draft send no traffic to GitHub. The normal destination rules
and network restrictions still apply. The guide remembers only the first visit flag
`keepwarm.pip.seen` in browser storage. When storage is unavailable, open Pip manually.

## Are the checks running?

Use **Refresh** on Dashboard, Jobs or Run history to reload the latest data without
starting a check. The arrow spins while the page loads and briefly turns into a
green check mark on success. If the refresh fails, the last data stays visible
with its timestamp and a retry message. Select **Refresh** again to retry.

Hover, tap or focus the **?** beside **Scheduled checks**, **Needs attention** or
**Monitoring coverage** for a short explanation. Press Escape to dismiss it.
When no runs appear, clear active filters or use **Show last 7 days** in Run history.

**Scheduled checks** shows how many recorded slots ran and how many passed in the
selected range. Both percentages use the same denominator. Failures, cancellations
and unexpected skips count against the pass rate. Manual runs, active calls and
maintenance skips stay out of both rates. An empty range has no percentage.

For example, four capacity skips and a successful manual check show **Ran 0/4** and
**Passed 0/4**. The existing completed-check success rate is still 100%.

**Needs attention** shows current conditions, even when you select a past range.
A skipped slot leaves a preceding failed or cancelled scheduled attempt visible.
After enabling a job or changing its interval, KeepWarm waits for the new first
due time plus the request timeout and five seconds before reporting missing results.
The deadline survives a restart. Manual checks do not clear scheduled failures.
Choose **View runs** for that job’s scheduled history. Open the job to see its last
scheduled attempt, last scheduled success, consecutive misses and next due time.

| State | What it means |
| --- | --- |
| Healthy | The latest scheduled check passed. |
| Degraded | A check failed, was cancelled or missed one slot. Failures and cancellations appear in Needs attention immediately. |
| Overdue | Two or more unexpected skips in a row. A manual success cannot clear this warning. |
| Unknown | Waiting for the first check, missing recent results or having trouble recording history. |
| Maintenance or paused | Warnings are suppressed while scheduled checks are intentionally suspended. |

The default outbound alert threshold remains three consecutive failures. Missed-slot
warnings appear in the console. Outbound warnings for two consecutive unexpected misses
are off by default. A successful response means the configured checks passed.
The application’s internal cache state may still be unknown.

**Preview schedule** estimates the next three starts using the host’s stagger setting.
Single and bulk resume show the first due times and peak demand before you confirm. For example,
20 simultaneous starts with eight workers free could miss 12 checks on one tick.
Occupancy and timing can change before dispatch. A preview sends no site requests,
saves no changes and never adjusts worker settings.

## Upcoming risks

The signed-in dashboard lists enabled jobs that may need attention soon. Select a job to
see its latest evidence. Changes to the chart range leave this panel on current observations.
These warnings leave uptime and incident rules unchanged. Administrators can opt into
[certificate expiry reminders](alerts.md#certificate-expiry-reminders). Latency warnings
appear only in private reports.

| Warning | How to interpret it |
| --- | --- |
| TLS expiry | The last verified leaf certificate expires within 30 days by default. Renewal becomes urgent at seven days. Job details show the exact UTC expiry and observation time. After a renewal, use **Run now** to check the replacement. |
| Slower than usual | Three consecutive scheduled successes by default took at least twice the earlier median and at least 250 ms longer. For a 100 ms baseline, the threshold is 350 ms. |
| Possible cold start | A normal reading was followed by a response at least four times the median and at least one second longer. Network delays or server load can also explain the spike. Check application logs to confirm a restart. |

KeepWarm reads the certificate during an ordinary verified HTTPS connection. HTTP jobs have no
certificate. A failed handshake cannot update the last verified expiry. If that observation
ages out of history, the date becomes unknown.

For latency, KeepWarm examines up to 40 recent scheduled slots for the same health
configuration. It compares the latest checks with the median of up to 20 earlier successes.
It needs at least five earlier samples. Manual runs do not affect the baseline. Failures,
skips, cancellations, retries and maintenance break the streak and stay out of the median.
A sustained slowdown can eventually become the new baseline. Use the job’s absolute
response-time check for a fixed limit.

Administrators can change **Settings → Upcoming risks** for all portals. Choose a warning
window of 2–365 days, an urgent window of at least one day and shorter than the warning
window, and a streak of 2–10 slow checks. Saved changes appear in the change log.

## Monitoring coverage

**Monitoring coverage** measures the percentage of tracked time when KeepWarm could
confirm scheduler activity. For example, 30 minutes without monitoring during a tracked
hour gives 50% coverage. If all recorded calls passed, service uptime remains 100%.

Orange stripes in **Request activity** mark periods with gaps. Expand the gap count to see
the times, durations and likely cause. A recorded shutdown followed by startup is a restart.
A startup without a shutdown record gives an estimated interruption. A delayed heartbeat
can also happen without a restart.

When observation resumes, KeepWarm estimates which jobs were due during the gap. It uses
the schedules and maintenance windows known at recovery. The estimate follows the selected
time range. It cannot prove a particular request was missed. Older and still-open gaps may
lack schedule evidence. The public dashboard marks affected hours as incomplete and
keeps internal timing details private. A pause or maintenance window applies to jobs,
while monitoring coverage describes the whole host.

- One shared checkpoint runs every ten seconds. A clean stop records a shutdown time.
  After an abrupt stop, a restart at least ten seconds after the last checkpoint records
  an estimated gap from that checkpoint. Shorter interruptions can go undetected.
- More than twenty seconds between observations while running also indicates uncertainty,
  including when checkpoint writes are unavailable. Reports mark the gap while the
  heartbeat is overdue. A gap does not prove a site failed.
- Tracking begins on the first v1.16.0 startup. Reports show the tracked portion of the
  range within global history retention. Gaps expire with the same cutoff as metrics.
  Restarting never replays requests or manufactures missed slots.

```mermaid
flowchart LR
    Tick[Scheduler heartbeat] --> Sample[Shared checkpoint]
    Sample --> Save[(Last observation)]
    Save --> Resume{Activity resumed after a gap?}
    Resume -->|Yes| Log[Record interruption]
    Log --> Report[Dashboard, REST and MCP]
    Log --> Public[Mark public hours incomplete]
    Log --> Notice[Optional resumption notice]
    Resume -->|No| Sample
```

## Investigate a failure

1. Select **7d** or **Custom**, then choose the portal. Check the coverage notice before interpreting a quiet period.
2. Select a failed bar or open **Run history**. Filter by job, outcome, trigger or HTTP status.
3. Open a run for its UTC timestamps and diagnostic. Open the job to check its failure streak, recent durations and next due time.
4. Before planned work, [schedule portal maintenance](administration.md#schedule-portal-maintenance). Scheduled slots are recorded as skips until the window ends.

| Recent failures | Job details |
| --- | --- |
| [![Run history filtered to failed calls](screenshots/history.png)](screenshots/history.png) | [![Job details with failure streak and recent latency](screenshots/job.png)](screenshots/job.png) |

These screenshots use synthetic data in the published backoffice. Select a screenshot to enlarge it.

History auto-refreshes on the first page. Loading older runs pins the time range and pauses
automatic refresh so you can inspect a run without losing your place. Select **Refresh** to
return to the first page and include late records. CSV reads the selected range again at export.

On the history screen, manual and scheduled totals describe the whole selected portal and time
range. Job, outcome, status, trigger and cursor filters apply to the rows.

## Publish a read-only dashboard

Publishing is **off by default**. Only a signed-in administrator can change it.

1. Open **Settings → Public access → Choose public jobs**. Pick individual jobs or select
   a portal to include its current jobs. New and imported jobs always start private.
2. Check each **Public name** and **Public portal**. For example, visitors can see
   *Product search* while the team keeps its internal job name *Catalog search*.
   Use distinct names within a public portal and keep private information out of labels.
3. Choose **Preview dashboard**. Review the services, additions and removals. **Back to
   selection** leaves the live page unchanged. **Publish now** opens `/public` to anyone.
4. To revise a live page, preview the new selection and choose **Save changes**. Clear
   **Publish dashboard** to close both public routes immediately and keep the saved selection.

[![Choosing public jobs and labels in Settings](screenshots/publication.png)](screenshots/publication.png)

![Visitor view of the selected services with hourly uptime](screenshots/public.png)

The page shows scheduled status and 24 hours of uptime in hourly blocks. Uptime is
the share of successful checks among successful and failed scheduled checks for the
current target. Manual, skipped and cancelled checks are excluded. A dash means no
completed checks. A selected paused job stays visible as paused.

Striped hours and an asterisk mark incomplete coverage. Uptime still measures recorded
checks. A gap in shared history can affect any service, so every row shows the warning.
Select at least one live job to publish. Removing the last approved job closes the page.

The public feed at `/public/data` omits internal identifiers, URLs, descriptions, request and
response data and diagnostics. Address-like labels containing `://` or `www.` get a generic
suggestion and cannot be saved as public names. Visitors share a report for up to 15 seconds.
Selection and calendar changes invalidate cached reports immediately. Open pages refresh every 30 seconds
and clear their data on the next refresh after publication stops.

**Upgrading from v1.12.x** preserves a published page by approving the jobs visible at upgrade
once. A private installation starts with no selection. Internal renames never change approved
labels. Deleting a job also deletes its approval, even if another job later reuses the name.
The configuration log records who made a change, when, the switch state and the approved count.

```mermaid
flowchart LR
    A[Administrator] --> S[Select jobs and public labels]
    S --> P[Visitor preview]
    P -->|Confirm| C[Save selection and clear cache]
    V[Visitor] --> G{Published?}
    G -->|No| N[404]
    G -->|Yes| R[Read approved jobs only]
    C --> R
    R --> H[Status and 24 hourly uptime blocks]
```
