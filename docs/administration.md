# Administration

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

[Manage jobs](#manage-jobs) · [Response checks](#response-checks-and-retries) · [Maintenance](#schedule-portal-maintenance) · [Accounts](#accounts-and-rotation) · [Limits](#state-and-limits)

## Manage jobs

Open **Jobs → Manage jobs**. Filters determine which jobs appear for selection.
Pause and resume apply to selected jobs in the relevant state. Each action checks the
current revision. Scheduled writes still require individual confirmation. Maintenance
affects every job in each selected portal, including jobs that filters hide. Review any
skipped or failed changes before retrying. These bulk actions commit independently.

![Select multiple jobs, schedule maintenance and transfer job configurations](screenshots/management.png)

**Export all jobs** saves a versioned JSON file. It includes full URLs, request bodies and
response expectations, even for jobs outside the current filter. Store it privately.
**Import paused** adds jobs with new IDs after validating the entire file. The host accepts
up to 48 MiB for this administrator upload. A name conflict or invalid destination rejects
the batch. No HTTP calls are scheduled until you explicitly
resume the jobs. The file excludes users, tokens, host settings, operational policies,
maintenance windows and history. For a full migration, transfer the database backup and
private host settings separately.

## Response checks and retries

Expand **Response checks and retries** in the job editor. The same optional fields work on
REST and MCP drafts. Existing jobs keep standard 2xx acceptance with no retries.

| Field | Behavior |
| --- | --- |
| `expectedCode` | Accept exactly this HTTP status, 100–599 |
| `contains` | Require this case-sensitive substring in the UTF-8 body |
| `jsonPath`, `jsonValue` | Match a dotted object path such as `service.status` against a literal string such as `ready`. Use scalar JSON spelling for numbers, booleans and null |
| `slowMs` | Classify a successful response taking longer than the threshold as a failure |
| `retries` | Allow 0–2 additional GET attempts on DNS or connection failure, HTTP 408, 502, 503 or 504 |

All configured checks must pass. Failed checks and slow responses contribute to incident
alerts. Attempts share one timeout and one run ID. History records the final result,
elapsed time including backoff and retry count. HTTP status belongs to the last attempt.
A timeout before headers leaves it blank. A timeout while reading the body retains the
received status. Cancellation during backoff keeps the last response because the next
attempt has not started. Response bodies are never stored. Avoid
secrets in checks. **Portal report** compares portals on demand. **Export CSV** downloads
the filtered run history. Availability is the success percentage among completed checks.

See [notification channels](alerts.md#notification-channels) to send alerts for failed checks.

## Schedule portal maintenance

Open **Settings → Portal maintenance** and choose a portal. Start immediately for a
specified number of minutes, or choose **Schedule a one-off window** and enter UTC
start and end times. **End maintenance** clears this one-off window.

Under **Recurring maintenance**, choose daily or select weekdays. Enter the local
start, an IANA zone such as `Europe/Berlin` or `UTC`, and 1–1,439 minutes. Select
**Preview next five** to check the UTC instants before saving. A missing local
time during a clock change is skipped. A repeated local time starts once, at the
earlier instant. Durations measure elapsed time, including across midnight.

[![Weekly maintenance preview with five upcoming UTC windows](screenshots/maintenance.png)](screenshots/maintenance.png)

Removing the last job keeps the portal calendar. Look for **No jobs** in the maintenance
selector to end a one-off window or disable a recurring schedule. The job editor warns
before saving a new job or moving a job into a portal with active or upcoming maintenance.

Each portal can have one recurring rule and one one-off window. Either can suppress
scheduled calls. Manual calls remain available. **Skip next** omits the next start
without changing later dates. Only one skip can be pending. Saving a replacement
clears that skip. To pause a rule, clear **Enable schedule**, preview and save.

An administrator can announce a planned window on the public dashboard. This is
off by default. Only services already selected for publication can show times.
The page shows the current or next announced window in UTC alongside each approved
service name. The internal portal name, time zone and repeating pattern stay private.
Use **Preview dashboard** to inspect the visitor view after saving.

```mermaid
flowchart TD
    A[Scheduled slot] --> B{Portal in maintenance at due time or dispatch?}
    B -->|Yes| C[Record maintenance skip]
    B -->|No| D[Check worker availability]
    E[Manual request] --> D
    C --> F[Keep original cadence]
    D --> G[Record result or capacity skip]
    G --> F
```

## Accounts and rotation

See [host configuration](deployment.md#run-locally) to generate the initial admin password and API key.

- Add each browser user to `Access.Admins`. List reporting-only logins in
  `Access.ReadOnlyAdmins`, for example `["observer"]`. These accounts can see redacted
  reports, history, CSV and change records. The API denies writes and editable definitions.
- Map token names to absolute ISO 8601 timestamps in `Access.Expires`. Omitted tokens keep
  their previous non-expiring behavior. Expiry is checked on each request.
- Rotate an existing name in a private terminal without transcripts. The script requires
  PowerShell 7.5 or later, a clean published build and a private JSON settings file.
  It preserves permissions, replaces the stored hash and prints the new token once.
  Restart the host after updating the client. If a configuration override supplies the
  token, update that override as well. A mounted settings file may need container recreation.

```powershell
./build/Rotate-Token.ps1 -Settings $privateSettings -Name reader -Expires ([DateTimeOffset]::UtcNow.AddDays(90))
```

## State and limits

PostgreSQL stores job definitions, revisions, portal assignments, maintenance windows, history,
incident state, the schedule change log and shared settings. The host restores jobs and retained
health at startup. Enabled schedules resume at the next saved slot. Existing jobs start
under **Ungrouped**. Portal names are case-sensitive. Rename or move a job in the editor.
For checks saved before v1.14.2, a clock correction could put the recorded start after
completion. The reader treats that start as unknown and preserves the completion, measured
duration and original database row.
A historical record keeps the name, portal and revision at dispatch. Changing a destination,
portal, method, payload, timeout or response policy starts a fresh health record. Old runs
remain in history. A late completion cannot open or recover an incident on the replacement.
On the first upgrade from before v1.7.1 only the current revision seeds health, since
older definitions cannot be compared. Renames and cadence edits then preserve health.

- Editable job responses and administrator exports contain query values and request bodies. Keep credentials
  out of every job field, including descriptions and URL paths. Protect the database and backups.
- Sessions expire after eight hours. Restart clears sessions, approvals and manual retry keys.
  The host keeps a short in-memory tail for immediate lookups. A bounded queue retries failed
  metric writes every two seconds. An abrupt shutdown can lose unflushed results and an extended
  outage can overflow the queue. Neither case causes an HTTP request to be replayed.
- `Limits` defaults to 100 jobs, eight concurrent calls, 8 MiB responses and 50,000 queued
  records. The scheduler checks due slots once per second. It records a capacity skip when
  workers are full and gives skipped jobs priority over those just served on the next tick.
  For 20 sites that must all run together every ten minutes, set `Limits.Workers` to 20
  and each interval to 600 seconds. Other running requests also occupy workers.
- Intervals range from 10 seconds to 24 hours. Deadlines range from 1 to 120 seconds.
  POST and PUT accept up to 64 KiB of UTF-8 JSON or plain text. Browsing linked assets,
  JavaScript execution, outbound credentials, redirects and retries for writes are unsupported.
- Pause prevents future starts. An active request finishes with its original settings. Run now
  is also available on paused jobs. Pause and wait before removing a job. Removal never sends a request.
- By default, a 2xx exchange counts as success. A 202 means the work was accepted. Use idempotent handlers
  for recurring writes. A timeout can leave the outcome unknown at the destination.

For the [planned workload](../README.md#planned-workload), set `Limits.StaggerSeconds` to 20
to spread synchronized starts across the default eight workers. The scheduler waits a full
interval first, then offsets colliding jobs of equal cadence within the next interval.
Restarting preserves this spacing. Changing the interval or resuming a paused job
starts a new cadence. Zero disables staggering for new schedules.
