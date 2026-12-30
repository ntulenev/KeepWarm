# KeepWarm architecture

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

A single .NET 10 process serves the HTTPS console, REST and stateless Streamable HTTP MCP.
The browser uses an opaque process-local cookie. Agents use named bearer credentials.
A session and an agent have different confirmation and idempotency namespaces. The browser
uses same-origin requests with an antiforgery header, including sign-in and sign-out.
The host emits structured operational logs only for hosting components and suppresses HTTP loggers. Run history is the
operator-facing record. No request or response body is saved there.

## System overview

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

## Life of a check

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

## Configuration and dispatch

`Models` owns typed schedules, claims and half-open reporting windows. `Abstractions`
defines application and adapter interfaces. `Logic` serializes mutations, checks preconditions,
consumes challenges and publishes settings after a successful conditional PostgreSQL write.
The registry defers claims only for the schedule being changed. A rollback restores
eligibility on the original cadence. Ticks continue during writes and paused imports. `Persistence` applies
idempotent SQL resources at startup and stores job definitions, operational settings and redacted events.
The single-process assumption is essential. Direct database changes are unsupported
while the process is running. Stop the host before offline recovery or schema maintenance.

The worker alone uses `IScheduler` for initialization and ticks. Command handlers use
`ISchedules` for catalogue reads and mutations. Both share the same registry. The command
service owns its mutation semaphore and is disposed once by the host.
The host owns one database connection pool shared by the job, history and portal adapters.
Read-only queries use `IHistoryReader`. Retention administration uses `IHistory`, and the
writer and cleanup workers use `IMetricPipeline`. The three interfaces share one buffer
and one retention policy. The report service resolves visible jobs and comparable
revisions once. REST and MCP use the same projections for coverage and timeline entries.

`Change` checks the action, target, revision, draft and retry key together before
the service takes its lock. Only create commands can omit a target. Approvals retain
a command identity with the draft fingerprint. They discard the submitted payload,
confirmation token and typed name from that identity. The service rechecks the live
revision and state before writing.

The host captures immutable scheduling limits and a private copy of each network rule.
The HTTP executor owns the retry budget and deadline. `ResponseInspector` checks
the status and reads a bounded response stream. Injected `TimeProvider` instances
drive scheduling, polling, timeout and shutdown timers.

The scheduler HTTP handler observes the leaf certificate after the platform has verified
the TLS connection. The request carries its own capture object across retries. The only
certificate field stored on the run is the UTC expiry. The stream passes through unchanged.
No extra connection, certificate validation callback or external certificate service is used.

`InMemory` owns a locked catalogue, a bounded work channel, immutable redacted records
and retained health summaries. Claims reserve capacity before enqueueing. Execution
uses independent scopes outside both locks. Completion compares the run ID and preserves
later edits. A scheduled start moves the job to the end of the dispatch order. This prevents
starvation when many jobs have the same interval and start time. Manual attempts leave
cadence and dispatch order unchanged. Missed slots are recorded as
skips and coalesced into at most one current attempt. The host drains response streams
under one deadline, limits bytes and emits only classified results.

`Transport` maps definitions and snapshots to camelCase responses. The UI requests one
cutoff for counts, charts and history. Results are ordered by event time and GUID.
The job editor is the only browser path that fetches full editable settings.

## Security and operations

Only host owners can expand the network policy. Exact origins allow HTTP and exact
origin plus CIDR rules allow private networks. The connector checks resolved addresses,
rejects mixed permitted/denied answers, and passes checked IPs to the socket while TLS
uses the original hostname. Register all public proxy aliases as self hosts. Add host
egress controls for installation-specific services and translated addresses.

The process requires a dedicated database and HTTPS termination at Kestrel. Run one
instance on an always-on host. If connectivity is interrupted during a database commit,
inspect persisted state and restart the single instance before retrying ambiguous work.
Do not place target credentials in any job field. Application settings and PostgreSQL
backups require access controls appropriate for the deployment.

## Metrics, retention and recovery

Attempts use completion time and skipped slots use due time. UTC intervals are half-open.
A chart period has a positive, whole-second bucket width and at most 168 buckets.
A direct event lookup requires an event ID and can span the full retained history.
A period clipped entirely by retention becomes an empty interval at its original end.
A bounded channel decouples completion from PostgreSQL. The writer retries a batch of up to
128 records under its original event IDs. Duplicate IDs have no effect. Every dashboard
request aggregates matching events in a repeatable-read transaction. The server fills empty
time buckets and fetches at most 20 marks per current job. Direct links also consult the
active requests and a bounded tail of up to 256 recent events.

The monitoring worker starts after the scheduler has loaded the catalogue. It samples
the dispatch heartbeat every ten seconds outside the scheduler lock. One SQL statement
advances a singleton checkpoint and inserts any interruption ending at that instant.
A repeated or older checkpoint cannot create another interruption. Reports read the
immutable in-memory snapshot through `IMonitoringReader` and clip gaps to their half-open
range and retention boundary. Public reports receive only incomplete-hour flags.
A missing heartbeat after a crash gives an estimated start. Clean shutdown records a
final boundary before dispatch stops. No job outcomes are synthesized during recovery.

The dashboard sends two SQL statements together. The first totals UTC bucket counts and
computes the exact nearest-rank p95 once over the entire range. The second retrieves recent
marks and attaches up to 40 scheduled slots and the latest verified expiry once per
visible job, even when there are no marks in the selected window. The domain model evaluates
warnings using these observations and the saved policy. Anonymous reports omit the risk data.
The live job snapshot supplies retained streaks to every view, including jobs
without marks in the requested period. Each open streak keeps one UTC timestamp per
consecutive failure. The registry expires individual timestamps at the shared cutoff,
includes pending completions immediately and clears the streak on success.
The Jobs screen needs only this second statement. The MCP weekly summary needs only a
single aggregate query. The history screen reads its page and portal-wide counts together,
including when a filter leaves the page empty. Older pages reuse the original time bounds
and the event timestamp plus ID cursor. Each request reads committed events without a cache
or precomputed summaries.

At startup the host reloads the latest completed attempt, success and failure timestamps and
failure streak for each retained job. A scheduled event advances the stored deadline in the
same transaction as the event. Manual runs, duplicate events and completions from an older
cadence cannot shift it. At startup the scheduler advances the saved deadline by whole
intervals to the first slot at or after startup. It never replays elapsed HTTP calls.
Increasing the shared retention window preserves a persistent lower
boundary so that previously hidden rows cannot reappear while waiting for cleanup.

A PostgreSQL trigger records opening and recovery transitions in the same transaction as
the first insertion of an event. Completions capture maintenance for the original portal
under the registry lock. The trigger uses this decision even when a write is retried
after maintenance changes. Older writers without a captured value use the stored window.
Deletion cascades to the notification. The notifier
reserves each send in the database. Webhooks and Telegram use the restricted HTTP client.
Email uses the configured STARTTLS relay. All enabled channels must acknowledge delivery.
Workers create a `DeliveryMessage` for one transition, missed-check episode, digest or
diagnostic. The coordinator reserves all configured channels before dispatching to the
webhook, Telegram and SMTP senders. Each sender receives the same event identity.
A timeout leaves the outcome unknown. Caller cancellation propagates to the worker.

Daily and weekly summaries have separate period reservations that survive restarts. Unconfirmed delivery needs operator investigation.
The single-host worker does not retry an ambiguous webhook.

## Scheduled health and forecasts

The dashboard, REST warming report and MCP reader share the same history query.
The first statement counts eligible outcomes and chart buckets in the requested period.
The second reads visible jobs’ marks and the latest scheduled evidence in one batch.
A partial index orders each job’s scheduled events by due time. The retention floor
and current health revision bound the evidence independently of the chart range.
The system never reconstructs past slots from a job’s current cadence.

```mermaid
flowchart LR
    A[Snapshot] --> D[Schedule status]
    B[Retained results] --> C[Current target and scheduled slots]
    C --> D
    B --> E[Counts in selected window]
    D --> F[Shared warming report]
    E --> F
    F --> G[Dashboard]
    F --> H[GET /api/warming]
    F --> I[MCP warming_status]
```

A change to the request, response rules, timeout or portal starts a new health
revision. Name, description and interval edits preserve it. The in-memory completion
path and database trigger check this boundary. A completion from an old revision stays
in historical reports and cannot create an incident for the replacement target.

The browser administrator can post a draft or ordered resume IDs to
`/api/jobs/preview`. The forecast reuses the registry’s anchor and next-due rules,
groups projected starts by one-second ticks, excludes planned maintenance and
compares peak demand with the current free workers. The estimate assumes current
occupancy and does not reserve capacity.

## Authorization

A named token always permits redacted queries. Separate run and manage grants control
manual execution and configuration changes. Full browser administrators alone can change global
policy and portal maintenance windows. The audit insert uses the same PostgreSQL statement
as the revision-checked job mutation. Changes to maintenance, retention and channel policy also include
the operator label and an operational description in the same transaction. Session IDs,
query values and request bodies stay out of the audit log. Schedule imports validate all
destinations and names under the scheduler mutation lock, then commit paused jobs together.

## Maintenance calendar

`MaintenanceSeries` expands a local weekday and wall time only for the dates required.
It checks every local date spanned by the elapsed duration, including short spring days.
The server uses the same calculation for dispatch, completion, previews, capacity,
missed-check classification and notification reservations. No separate timer opens or
closes a window. An active one-off window and a recurring window can overlap.

A replacement or skip commits with an expected revision and an audit row in one
statement. The live calendar changes only after commit. A skip also compares the
reviewed UTC start to the next start at acceptance. The host restores rules before
dispatch. Disabled rules can still be previewed.

Anonymous reports include an optional pair of UTC timestamps per approved job.
Announcement is opt-in. Editing a window increments the calendar version. Cached and
in-flight reports recheck this version and the selected job revisions before reuse.

## Public dashboard policy

A publication binds approved job IDs to stable public service and portal labels.
The administrator edits a versioned snapshot. A single transaction checks the version,
replaces the selection and writes a redacted audit entry. The foreign key removes
approvals when jobs are deleted. Migration 018 seeds the selection only on the first
upgrade of an already published instance.

The public report intersects that selection with the live registry before loading
metrics. The anonymous route and administrator preview use the same projection.
A preview bypasses the visitor cache. A policy change replaces the immutable instance
used as the cache key. Reads recheck the policy and live membership after a database
wait. The browser receives no schedule keys or target configuration.

## Ownership of live state

When a type reaches 15–20 instance fields, review what changes together. Count
auto-property storage as well as explicit fields. Trace who reads and mutates each
group, which invariants span them, and which operations must stay atomic. A group
with an independent lifecycle or policy can become a component. An external request
format may need to stay flat for compatibility.

One registry owns the scheduling lock. A claim, its worker reservation and the corresponding
job state change under that same lock. The catalogue owns edit guards and fair rotation.
The dispatch queue tracks capacity through completion. The run buffer owns recent evidence,
the bounded writer channel and loss checkpoints. The portal calendar owns maintenance.
These components live inside one registry and have no independent lifetime. Only the narrow
ports used by the scheduler, workers, history, dashboard and portal settings enter host DI.

The host exposes one history service through `IHistory`, `IHistoryReader` and
`IMetricPipeline`. Workers request the pipeline. Each `History` instance creates its own
internal drain using the same buffer, archive and clock as its reports. The drain owns
batching, retries, shutdown flushing and recovery. This keeps the queue consumer and
its recovery checkpoints together.

Shared application and infrastructure contracts belong in `Abstractions`. Keep interfaces
used only by a component and its collaborators internal to their project. Check which
layer calls the operations before exposing a new contract through host DI.

Runs retain a redacted request snapshot. The flat draft
is the wire contract shared by REST, imports and agent tools. Parsing splits it into a job
definition, request payload and response policy before it reaches scheduling.
