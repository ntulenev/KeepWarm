# KeepWarm architecture

A single .NET 10 process serves the HTTPS console, REST and stateless Streamable HTTP MCP.
The browser uses an opaque process-local cookie. Agents use named bearer credentials.
A session and an agent have different confirmation and idempotency namespaces. The browser
uses same-origin requests with an antiforgery header, including sign-in and sign-out.
The host suppresses default providers and outbound HTTP loggers. Run history is the
operator-facing record. No request or response body is saved there.

## Configuration and dispatch

`Models` owns typed schedules, claims and half-open reporting windows. `Abstractions`
defines application and adapter interfaces. `Logic` serializes mutations with ticks,
checks preconditions, consumes challenges and publishes settings after a successful
conditional PostgreSQL write. A tick does no database work. `Persistence` applies
idempotent SQL resources at startup and stores schedule definitions only.
The single-process assumption is essential. Direct database changes are unsupported
while the process is running. Stop the host before offline recovery or schema maintenance.

`InMemory` owns a locked catalogue, a bounded work channel, immutable redacted records
and lifetime health summaries. Claims reserve capacity before enqueueing. Execution
uses independent scopes outside both locks. Completion compares the run ID and preserves
later edits. Manual attempts leave cadence unchanged. Missed slots are recorded as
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
