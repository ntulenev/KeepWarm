# KeepWarm

<a href="#meet-pip"><img align="right" src="src/KeepWarm/wwwroot/pip.png" width="80" alt="Meet Pip, KeepWarm’s onboarding guide"></a>

*A little heat for your sleeping apps.*

KeepWarm calls HTTP endpoints on a schedule and shows operators which calls failed, why,
and when they recovered. Run the .NET 10 host alongside PostgreSQL on an always-on server.
The backoffice, REST clients and MCP agents share the same schedules and retained results.

![KeepWarm dashboard showing six jobs, an eight-minute monitoring gap and recent results](docs/screenshots/dashboard.png)

## Planned workload

KeepWarm targets a **single always-on instance monitoring 10–20 websites**, typically one
HTTP request per site every ten minutes with a shared seven-day history window.

| Sites | Scheduled checks per day | Events per week |
| ---: | ---: | ---: |
| 10 | 1,440 | 10,080 |
| 20 | 2,880 | 20,160 |

Each additional endpoint is another job. These estimates assume continuous operation and
exclude manual runs. A retry adds an HTTP request to the same history entry. Skipped slots
also create history entries. The default 100-job catalogue limit caps configuration size.
The tested reporting workload covers 10 and 20 sites. See the
[measured reporting performance](docs/verification.md#reporting-for-10-to-20-sites).

Set `Limits.StaggerSeconds` to 20 for this workload to spread synchronized starts while
keeping the default eight workers. The scheduler waits a full interval first, then offsets
colliding jobs of equal cadence within the next interval. It uses best-effort spacing and
keeps the assigned cadence until a scheduling edit or restart. Zero preserves aligned starts.

## Monitoring coverage

**Monitoring coverage** measures the percentage of tracked time when KeepWarm could
confirm scheduler activity. For example, 30 minutes without monitoring during a tracked
hour gives 50% coverage. If all recorded calls passed, service uptime remains 100%.

Striped bars in **Request activity** mark periods with gaps. Expand the gap count to see
the times and durations. The public dashboard marks affected hours as incomplete and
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

## Are the checks running?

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

[![Choosing public jobs and labels in Settings](docs/screenshots/publication.png)](docs/screenshots/publication.png)

![Visitor view of the selected services with hourly uptime](docs/screenshots/public.png)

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

## Meet Pip

Pip opens after the first successful load of the signed-in console. Select her in the
lower-right corner to reopen the guide. Pick a topic or use **Back** and **Next** to
highlight the relevant control. The guide follows the current page and moves into open
dialogs. Read-only accounts get reporting and inspection topics.

![Pip highlighting the request activity chart in KeepWarm](docs/screenshots/pip.png)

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

![Pip explaining the HTTP and JSON checks in the GitHub Status example](docs/screenshots/example.png)

Opening Pip and filling the draft send no traffic to GitHub. The normal destination rules
and network restrictions still apply. The guide remembers only the first visit flag
`keepwarm.pip.seen` in browser storage. When storage is unavailable, open Pip manually.

## Investigate a failure

1. Select **7d** or **Custom**, then choose the portal. Check the coverage notice before interpreting a quiet period.
2. Select a failed bar or open **Run history**. Filter by job, outcome, trigger or HTTP status.
3. Open a run for its UTC timestamps and diagnostic. Open the job to check its failure streak, recent durations and next due time.
4. Before planned work, [schedule portal maintenance](#schedule-portal-maintenance). Scheduled slots are recorded as skips until the window ends.

| Recent failures | Job details |
| --- | --- |
| [![Run history filtered to failed calls](docs/screenshots/history.png)](docs/screenshots/history.png) | [![Job details with failure streak and recent latency](docs/screenshots/job.png)](docs/screenshots/job.png) |

These screenshots use synthetic data in the published backoffice. Select a screenshot to enlarge it.

## How it works

```mermaid
flowchart LR
    Browser[Backoffice] -->|HTTPS session| Host[KeepWarm]
    Host -->|Only when published| Status[Read-only status and uptime]
    Status --> Visitor[Anonymous visitor]
    Agent[Chat agent] -->|Bearer token via MCP or REST| Host
    Host -->|Save schedules and settings| DB[(PostgreSQL)]
    DB -->|Restore jobs and health| Timer[Scheduler]
    Host -->|Manual run| Timer
    Timer -->|Due slot| Pool[Bounded workers]
    Pool -->|HTTP request| Service[Portal endpoint]
    Pool -->|Outcome| Writer[Metric writer]
    Timer -->|Skipped slot| Writer
    Writer -->|Redacted batches| DB
    DB -->|Aggregates and history| Host
    DB -->|Incident transition| Sender[Notification worker]
    Sender -->|Opening or recovery| Receiver[Alert receiver]
    Cleanup[Cleanup worker] -->|Expire old rows| DB
```

```mermaid
sequenceDiagram
    participant S as Scheduler
    participant W as Worker
    participant P as Portal
    participant D as PostgreSQL
    participant A as Alert receiver
    S->>S: Advance next due time
    alt Maintenance, overlap or no capacity
        S-->>D: Queue a skipped slot and reason
    else Worker available
        S->>W: Reserve the job and freeze its revision
        W->>P: Check endpoint under one deadline
        P-->>W: HTTP response or timeout
        W-->>D: Queue a redacted result keyed by run ID
        opt Alerts enabled outside maintenance
            alt Failure threshold reached
                D-->>A: Notification worker sends opening
            else First success after an open incident
                D-->>A: Notification worker sends recovery
            end
        end
    end
```

## Run locally

Install .NET SDK 10, Node.js 24 with npm, PowerShell 7 and PostgreSQL 15 or newer. Use a dedicated empty database
owned by the application role. The role needs permission to create and alter its own tables and indexes.
Run a single instance. No default administrator, token or jobs are provided.

```powershell
npm ci
dotnet restore src/KeepWarm.slnx
dotnet build src/KeepWarm.slnx -c Release --no-restore
dotnet dev-certs https --trust
Copy-Item src/KeepWarm/appsettings.example.json src/KeepWarm/appsettings.json
dotnet src/KeepWarm/bin/Release/net10.0/KeepWarm.dll password
dotnet src/KeepWarm/bin/Release/net10.0/KeepWarm.dll api-key
```

These last two commands print newly generated secrets **once** and their storage hashes. Run them
in a private terminal without transcripts. Use `hash-password` instead of `password` to enter an
existing password invisibly (12 or more characters). Never put a secret in command arguments.

Edit the ignored `src/KeepWarm/appsettings.json` before starting the host.

- Use 1 to 100 characters for admin logins and agent names. Avoid control characters,
  colons and leading or trailing whitespace. Passwords and tokens are limited to 1,024
  characters. The CLI requires at least 12 characters for new passwords.
- Under `Access.Admins`, add one property per login with the Identity v3 password hash as its value.
- Under `Access.Tokens`, add one property per agent name with the **token hash** as its value.
  Keep the raw bearer token in the agent's secret store. Leave this object empty to disable agent access.
- Every named token has read access. Add privileges per name under `Access.Permissions`.
  For example, `{"dispatcher":["read","run"],"editor":["read","manage"]}` grants two different roles.
  Tokens carried over from v0.1.0 default to read-only until assigned permissions.
- Set `Database.ConnectionString` to an Npgsql connection string containing Host, Database, Username
  and the local connection credentials. Restrict file access to the service account.
- Set `Network.SelfHosts` to every hostname that routes to this deployment. The default allows
  public HTTPS destinations. For a private exception, add an object to `Network.Origins`, for example
  `{"Address":"https://service.example.test","Ranges":["10.42.0.0/24"]}`. HTTP also requires an exact
  origin. Loopback and link-local addresses are never enabled in the production host.
- Restart after changing host settings or rotating credentials. Local settings are excluded from publish.
  Standard environment overrides such as `Database__ConnectionString` are also supported.

```powershell
dotnet run --project src/KeepWarm -c Release --no-build
```

Open [the console](https://localhost:7443). For a safe demo, add a GET to
`https://shop.example.test/catalog` with a purpose and **Save paused**. This sends no traffic.
Use the isolated test suite below to see a real loopback exchange. Only enable live jobs for
destinations and operations you are authorized to use. Host KeepWarm separately from services
that can sleep. Regular HTTP traffic cannot prevent a deployment, shutdown or forced recycle.

## History and alerts

![Shared history, storage health and alert controls](docs/screenshots/settings.png)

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
  [reporting measurements](docs/verification.md#reporting-for-10-to-20-sites).
- A partial history notice indicates limited coverage or missing writes. Check queued and
  dropped rows and the last cleanup in **Settings**. A new database starts with empty history.
- After queue overflow the writer needs to drain the backlog and commit a fresh batch
  before readiness, heartbeat and missed-slot notifications recover. The cumulative drop
  count remains visible. Reports overlapping a known loss window stay partial until it ages
  out. The writer saves these windows when storage recovers. It keeps up to 128 windows
  and combines the oldest pair when full. A crash before storage recovers can lose evidence.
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

### How incident decisions are committed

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

### Schedule portal maintenance

Open **Settings → Portal maintenance** and choose a portal. Start immediately for a
specified number of minutes, or choose **Schedule a one-off window** and enter UTC
start and end times. **End maintenance** clears this one-off window.

Under **Recurring maintenance**, choose daily or select weekdays. Enter the local
start, an IANA zone such as `Europe/Berlin` or `UTC`, and 1–1,439 minutes. Select
**Preview next five** to check the UTC instants before saving. A missing local
time during a clock change is skipped. A repeated local time starts once, at the
earlier instant. Durations measure elapsed time, including across midnight.

[![Weekly maintenance preview with five upcoming UTC windows](docs/screenshots/maintenance.png)](docs/screenshots/maintenance.png)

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

### Incident history

![Opening and recovery runs with webhook and SMTP results](docs/screenshots/incidents.png)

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
    Claim --> Reserve[Reserve channel receipts]
    Test[Confirmed admin test] -->|One channel| Reserve
    Reserve --> Send[Send each channel once]
    Send --> Result[Accepted, rejected or unknown]
    Result --> Timeline[Incidents, REST and MCP]
```

## Response checks and notification channels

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

Configure any combination of the following private channels, then restart the host.
Only the switches and incident threshold are edited in **Settings**.

- In **Settings**, choose one configured channel and confirm **Send test**. The
  synthetic message has its own receipt. It leaves schedules and incident counts
  unchanged. Check **Incidents** before sending a second test after a timeout.
- **Notify when monitoring resumes after a gap** is off by default. Enable it for one
  notice per newly committed interruption through your configured channels. The message
  gives the time monitoring resumed and the last heartbeat or shutdown. See **Incidents**
  without portal or job filters for delivery receipts. For an alert while the host is
  offline, use the independent external heartbeat monitor.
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

## State and limits

PostgreSQL stores job definitions, revisions, portal assignments, maintenance windows, history,
incident state, the schedule change log and shared settings. The host restores jobs and retained
health at startup. Enabled schedules wait at least one full interval after loading. Existing jobs start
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

## Administration

Open **Jobs → Manage jobs**. Filters determine which jobs appear for selection.
Pause and resume apply to selected jobs in the relevant state. Each action checks the
current revision. Scheduled writes still require individual confirmation. Maintenance
affects every job in each selected portal, including jobs that filters hide. Review any
skipped or failed changes before retrying. These bulk actions commit independently.

![Select multiple jobs, schedule maintenance and transfer job configurations](docs/screenshots/management.png)

**Export all jobs** saves a versioned JSON file. It includes full URLs, request bodies and
response expectations, even for jobs outside the current filter. Store it privately.
**Import paused** adds jobs with new IDs after validating the entire file. The host accepts
up to 48 MiB for this administrator upload. A name conflict or invalid destination rejects
the batch. No HTTP calls are scheduled until you explicitly
resume the jobs. The file excludes users, tokens, host settings, operational policies,
maintenance windows and history. For a full migration, transfer the database backup and
private host settings separately.

### Accounts and rotation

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

## REST and MCP

Send `Authorization: Bearer <raw-token>` over HTTPS. Agents need no admin login or cookie.
Use a separate
high-entropy key per agent. Browser clients use the HTTP-only session cookie and `X-CSRF`
returned by `GET /api/session`. Sign in with `POST /api/session` using `loginName` and `password`,
then bootstrap again. The session returns the signed-in browser user's `loginName` for the
label beside **Sign out**. It returns `null` without a valid browser session.
Sign out with `DELETE /api/session`.

Point a Streamable HTTP MCP client supporting a static Authorization header at
`https://localhost:7443/mcp`. Use a reachable HTTPS URL when the agent runs elsewhere.

| Permission | MCP tools and REST access |
| --- | --- |
| read | `jobs` without an ID, `warming_status`, `weekly_summary`, `diagnose_failures`, `incident_summary`, `incident_timeline`, `history`, `changes`, `maintenance` and corresponding redacted GET routes |
| run | `command` with action `run`, including confirmed manual writes |
| manage | `jobs` with a job ID for editable fields, and create, edit, pause, resume or remove commands. This includes enabling scheduled writes. `maintenance_command` previews and saves private recurring rules and skips the next start. |
| Read-only browser user | Redacted reads, including CSV and change records |
| Browser administrator | All operations, including shared retention, maintenance and alerts |

The run and manage grants are independent. Keep agent credentials separate.
Use **`warming_status`** or **`GET /api/warming?window=7d`** with a read token.
Both return live job states, reasons, timestamps, consecutive misses, per-portal
attention counts and recorded slot totals. Optional filters are `portal`, `jobId`
and a `window` of `1h` (default), `6h`, `24h` or `7d`. For a custom range pass
`from` and `to` instead. Check `partial` before interpreting a zero. The report
omits request URLs, payloads and credentials.

Reports with `completeness` include `completeness.monitoring` with `from`, `to`,
`percentage` and `gaps`. Each gap has inclusive `from`, exclusive `to` and `estimated`.
The value is null when no part of the range has been tracked. Overlapping gaps set
`partial` even with zero recorded failures. The separate `missing` flag covers metric
write problems.

Use `weekly_summary` for counts, rate and latency over the last seven days. It accepts
`portal`, `jobId`, `from`, `to`, `outcome`, `trigger` and `code`. The `history` tool accepts the
same filters plus `runId` and `cursor`. A history page returns at most 100 records.
Reuse its `from`, `to`, filters and `cursor` to read the next page. Use ISO 8601 timestamps
with a UTC offset. The change log covers committed schedule mutations, imports, retention,
notification policies and maintenance. It excludes payloads, session IDs and manual runs.

Use `diagnose_failures` to group the latest 100 failed checks from the last seven days by
job and cause. It identifies the latest failed run and suggests what to check. Use
`incident_summary` for aggregate failures, recoveries, affected jobs, recorded incident
openings, recoveries and unconfirmed deliveries. Both accept `portal` and `jobId`.
Alert transitions depend on whether notifications were enabled at the time.
Open **Incidents** to follow a failure through recovery. **Active incidents** shows
unresolved alerts across the retained evidence for the selected portal or job, independent
of the date filter. The opening time, duration and delivery status disappear with the
opening record. A recent failure keeps the incident visible until recovery, a reset or
expiry. REST and MCP expose the same live list in `active`. The notification history uses the selected
time range and portal, plus the job filter on Run history. **Superseded** means
the target or check criteria changed. Earlier combined results cannot identify
individual channels. A run link disappears once its evidence expires.
The reader token can request the same data with `incident_timeline` or
`GET /api/incidents`. Global digests and tests only appear without job or portal
filters. Counts cover the selected range even when the newest 100 events fill the list.
Reports include `completeness` to distinguish retention limits, pending writes,
writer lag and missing results.

The command actions are `create`, `edit`, `pause`, `resume`, `run` and `remove`. Supply `id` and
`revision` on existing jobs, a unique `key` on run, and a complete `draft` on create and edit.

Use the `maintenance` MCP tool with an optional `portal` to read the calendar.
For `maintenance_command` send `action` of `preview` or `save` with a `draft` like this
example. The REST preview and save endpoints take the draft directly.

```json
{
  "portal": "Shop",
  "frequency": "weekly",
  "days": ["Sunday"],
  "localTime": "02:30",
  "zone": "Europe/Berlin",
  "durationMinutes": 45,
  "enabled": true
}
```

For daily schedules omit `days`. To edit, include the current `revision` from the saved
rule. For `action` of `skip`, replace `draft` with `skip` containing `portal`, `revision` and
the first upcoming UTC start as `start`. A stale version or occurrence returns
`stale` (HTTP 412). Reload before retrying. Only a browser administrator can set
`announce` to true. A rule saved privately replaces any previous announcement.

| REST endpoint | Operation |
| --- | --- |
| GET or POST /api/configuration | Browser administrator only. Export or import a version 1 schedule file |
| GET /api/incidents | Latest 100 deliveries with full counts. Accepts `jobId`, `portal`, `window` or `from` and `to`. Defaults to seven days |
| GET /api/dashboard | 1h (default), 6h, 24h or 7d via `window`, or `from` and `to`. Accepts the history filters. Job details add `jobId` and `comparable=true` to exclude earlier targets and check criteria. Full history includes every retained revision |
| GET /api/jobs | Filter by `portal`, `search`, `method`, `enabled`, `outcome` |
| GET /api/jobs/{id} | Read editable job and ETag |
| POST /api/jobs, PUT /api/jobs/{id} | Create or replace a job |
| POST /api/jobs/{id}/pause, /resume, /run | Change state or request immediate execution |
| DELETE /api/jobs/{id} | Remove the local schedule |
| GET /api/catalogue | Jobs, retained failure streaks and recent marks for the selected window and portal |
| GET /api/runs | Last hour by default. Accepts `window`, `portal`, `jobId`, `from`, `to`, `outcome`, `trigger`, `code` and `cursor`. Add `includeSummary=true` for portal counts and coverage |
| GET /api/runs.csv | Download filtered history as UTF-8 CSV using the same time and row filters |
| GET /api/portals | Availability, success, failure, skip and cancellation counts, mean and p95 per portal with retained events in the selected window |
| GET /api/runs/{id} | Inspect a redacted run or skip |
| GET /api/changes | Return up to 100 changes. Supply the returned `before` for older entries |
| GET /api/settings/history?days=2 | Preview a reduction with `expected`, `cutoff` and `count` |
| PUT /api/settings/history | Send integer `days`, previous `expected` and `confirmed` after reviewing the reduction |
| GET /api/settings/maintenance | List one-off windows and recurring rules with their next five starts. Optional `portal` filter |
| PUT /api/settings/maintenance | Administrator only. Send `portal` with `durationMinutes` from server time, or `ends` and optional `starts`. Omit both duration and end to clear |
| POST /api/settings/maintenance/preview | Validate the proposed recurring rule and return projected UTC windows without saving |
| PUT /api/settings/maintenance/series | Save a recurring rule. Omit `revision` for creation and send the current value for updates |
| POST /api/settings/maintenance/skip | Send `portal`, current `revision` and `start` from the saved rule’s first upcoming window |
| POST /api/settings/notifications/test | Admin session and CSRF only. Select one configured `channel` and set `confirmed` to true |
| GET or PUT /api/settings/alerts | Read delivery state or set `enabled`, `threshold`, `daily`, `weekly`, `missed` and `resumed` |
| GET or PUT /api/settings/dashboard | Administrator session only. GET returns publication version and job choices. PUT with CSRF accepts `published`, `version` and the complete `jobs` array of `{id,name,portal}` public listings. Omitting `jobs` keeps the approved selection. An empty array clears it while private |
| POST /api/settings/dashboard/preview | Administrator session and CSRF. Validate the same draft and return the anonymous report without publishing |
| GET /public, GET /public/data | Anonymous status page and its JSON feed, both return 404 when private |
| GET /health, GET /ready | Public HTTPS liveness with version and dependency readiness |

History auto-refreshes on the first page. Loading older runs pins the time range and pauses
automatic refresh so you can inspect a run without losing your place. Select **Refresh** to
return to the first page and include late records. CSV reads the selected range again at export.

On the history screen, manual and scheduled totals describe the whole selected portal and time
range. Job, outcome, status, trigger and cursor filters apply to the rows.

Example paused draft

```json
{
  "name": "Catalog search",
  "portal": "Storefront",
  "description": "Warm the catalogue before visitors arrive.",
  "method": "GET",
  "url": "https://shop.example.test/catalog",
  "intervalSeconds": 300,
  "timeoutSeconds": 10,
  "enabled": false,
  "body": null,
  "contentType": null
}
```

Send the quoted revision in `If-Match` on every existing-job command. A missing version returns 428
and a stale one returns 412. Generate a new `Idempotency-Key` per manual click. The server remembers
up to 4,096 receipts for five minutes. Do not retry commands automatically on connection loss.

Enabling or manually sending a write and removing a local job require separate approval.
On `confirmation_required` (HTTP 409), show the returned summary to the operator. **Only after
approval**, repeat the same request with the returned token in `X-Confirmation`. For outbound DELETE
supply the percent-encoded typed name in `X-Job-Name`. MCP uses `confirmation` and `typedName` in
its arguments. Challenges expire in two minutes and are single-use. The agent integration is
responsible for obtaining operator approval before answering a challenge.

## Operating one instance

The public `/ready` probe checks scheduler heartbeat, overdue work, stalled requests,
cleanup, writer lag, drops and database connectivity. **Settings → Scheduler** shows active,
overdue and stalled claims and the last five minutes of unexpected skips and peak delay
from the bounded event tail (up to 256 events). Maintenance skips are expected.
Structured JSON logs include operational counters, execution errors and the shutdown drain
result. They omit destinations, response bodies, headers and credentials.

Set `Heartbeat.Endpoint` in private host settings to your independent monitor's HTTPS GET
URL. The default `Heartbeat.IntervalSeconds` is 60 (10–3,600). Configure the monitor to
alert after missing pulses. A healthy scheduler, writer, cleanup and database are required.
No destination is configured by default. Allow at least 30 seconds for a graceful stop.
Dispatch closes first, workers finish or cancel, then the writer retries unflushed batches
for up to ten seconds. An abrupt kill or prolonged database outage can still lose results.
Restart restores retained health and starts fresh intervals without replaying HTTP requests.

### PowerShell deployment and recovery

Publish as shown below. Use a protected directory outside the checkout. Supply credentials
through libpq's password file and set `PGHOST`, `PGPORT`, `PGUSER`, `PGDATABASE` and
`PGBIN` for the PostgreSQL utilities. Confirm the source database matches the application.
Use a fresh destination for each backup and restore only trusted archives.

```powershell
./build/Deploy.ps1 -Destination $install -Settings $privateSettings
./build/Run.ps1 -Destination $install
# Stop the old host and publish the next version before upgrading.
./build/Deploy.ps1 -Destination $install -Settings $privateSettings -UpgradeBackup $backup
./build/Run.ps1 -Destination $install
# Independent backup and recovery rehearsal
./build/Backup.ps1 -File $newBackup
./build/Restore.ps1 -File $newBackup -NewDatabase keepwarm_rehearsal
```

Deployment copies a new release and its private settings, then switches `current.txt`.
Start the service separately and verify `/ready`. Older releases retain private settings.
For rollback follow [recovery](docs/recovery.md) with a compatible database and release.

### Docker Compose

Publish to `artifacts/publish`. Set `KEEPWARM_PRIVATE` to an absolute, protected directory
outside this checkout. Place a database password in `db-password`, the matching private
`appsettings.json` beside it and your TLS certificate in its `tls` directory. Use host
`database`, database and username `keepwarm`, and the same password for the connection.
Configure `Kestrel.Certificates.Default.Path` as `/tls/server.pfx` and its password privately.
Allow the container's `app` account to read the settings and certificate. Run
`docker compose up -d` and check `https://localhost:7443/ready` with a trusted certificate.
The port binds to loopback. Override it with `KEEPWARM_PORT`. PostgreSQL uses a named
volume. Stop the service before changing the mounted build. Keep the volume across upgrades.

## Verification and release

Run these commands from the repository root after installing the dependencies above.
The coverage and browser suites each start a temporary PostgreSQL cluster on a free loopback
port. Set `PGBIN` to the directory containing `initdb` and `pg_ctl` if needed. The Windows default
is PostgreSQL 15. Use a non-root account and a development HTTPS certificate.

```powershell
npm ci
dotnet restore src/KeepWarm.slnx
dotnet build src/KeepWarm.slnx -c Release --no-restore
dotnet format src/KeepWarm.slnx --verify-no-changes --no-restore
node tests/e2e/coverage.js
./build/Test-Coverage.ps1
npm run typecheck
npm run test:client
dotnet publish src/KeepWarm/KeepWarm.csproj -c Release --no-build -o artifacts/publish
npx playwright install chromium --only-shell
npm run test:e2e
./build/Verify-Rules.ps1
./build/Test-Clean.ps1
./build/Clean.ps1
./build/Clean.ps1 -Apply
dotnet restore src/KeepWarm.slnx
```

The shared [Roslyn analyzers](src/Analyzers) run during normal builds. They check service
and transport boundaries, named results, business values, immutable snapshots, domain
dependencies and use of the service clock. KW016 flags positional domain record
parameters used by throwing property initializers when an automatic public init setter
can bypass validation. Review related fields and custom copy paths together. The business value rule recognizes known names
and types. Review new concepts when changing application or storage contracts.
After building the solution, `./build/Verify-Rules.ps1 -NoDependencies` can reuse the
compiled project references for the positive and negative compiler probes.

After a successful coverage run, `Test-Coverage.ps1` checks the newest report for at least
90% line and 85% branch coverage across production .NET assemblies. Pass `-Report` with
a Cobertura file path to check a specific run. Browser and Node tests run separately.
For Chromium function coverage, run `node tests/e2e/clientCoverage.js` in place of
`npm run test:e2e`. It counts functions reported by V8 for the published client bundle
once across all page loads. The output files contain only offsets and execution counts.

The coverage script runs the .NET tests including database integration tests and saves a
Cobertura report under `artifacts/coverage/full`. A standalone `dotnet test` skips the tests
that require the isolated cluster.

The cleanup preview reports sizes. Only `-Apply` deletes untracked project-local bin and obj
directories after path, link and tracked-file checks. Run it manually after each implementation
stage with the server and builds stopped. Restore packages before rebuilding.

For a published deployment place a separately provisioned `appsettings.json` beside
`KeepWarm.dll`. Configure an HTTPS certificate for the deployment hostname. Change to the
publish directory and run `dotnet KeepWarm.dll`. The app creates its schema on first startup.
No GitHub Actions are used.

Before upgrading an existing deployment, follow [backup and recovery](docs/recovery.md).
Run `node tests/e2e/screenshots.js` after publishing to refresh the illustrated examples.
Run `node tests/e2e/reporting.js` for the ten-minute cadence and seven-day window. This uses
`pg_stat_statements` in a temporary cluster. The production database needs no extension.
The separate `node tests/e2e/benchmark.js` stress test provisions a disposable six-million-row
database. Reserve several GiB of free space and allow time for index creation.

See [architecture](docs/architecture.md) and [release verification](docs/verification.md).
