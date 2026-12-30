# REST and MCP

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

[Authentication](#authentication) · [Reports](#reports) · [Commands](#commands) · [REST endpoints](#rest-endpoints) · [Example draft](#example-paused-draft)

## Authentication

Send `Authorization: Bearer <raw-token>` over HTTPS. Agents need no admin login or cookie.
Use a separate high-entropy key per agent. Browser clients use the HTTP-only session cookie and `X-CSRF`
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

[Create agent credentials](deployment.md#run-locally) or [rotate a token](administration.md#accounts-and-rotation).

## Reports

Use **`warming_status`** or **`GET /api/warming?window=7d`** with a read token.
Both return live job states, reasons, timestamps, consecutive misses, per-portal
attention counts and recorded slot totals. Optional filters are `portal`, `jobId`
and a `window` of `1h` (default), `6h`, `24h` or `7d`. For a custom range pass
`from` and `to` instead. Check `partial` before interpreting a zero. The report
omits request URLs, payloads and credentials.

Each job can include current [risk evidence](monitoring.md#upcoming-risks) in `risk`.
The optional `certificate` contains `observed`, `expires`, `days`, `warning`, `critical` and
`expired`. Latency fields include `latestMs`, `baselineMs`, `slowCount`, `degraded` and
`possibleColdStart`. A null baseline means insufficient data. These values use the retained
health period independently of the selected chart dates. Public reports omit them.

Reports with `completeness` include `completeness.monitoring` with `from`, `to`,
`percentage` and `gaps`. Each gap has inclusive `from`, exclusive `to` and `estimated`.
The value is null when no part of the range has been tracked. Overlapping gaps set
`partial` even with zero recorded failures. The separate `missing` flag covers metric
write problems.

Each gap also includes `cause` (`restart`, `unclean`, `heartbeat`, `pending` or `unknown`)
and `affected`. A null list means no schedule evidence is available. An empty list means no
known eligible slots. Each entry gives `jobId`, `name`, `portal`, `first` and `count` for the
overlap. These host-wide estimates never add outcomes to job statistics.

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
Certificate reminders appear as `tls_warning` or `tls_urgent` with a job and portal.
Their delivery keys identify notifications. They have no incident opening or recovery run.

The reader token can request the same data with `incident_timeline` or
`GET /api/incidents`. Global digests and tests only appear without job or portal
filters. Counts cover the selected range even when the newest 100 events fill the list.
Reports include `completeness` to distinguish retention limits, pending writes,
writer lag and missing results.

## Commands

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

## REST endpoints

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
| GET or PUT /api/settings/alerts | Read delivery state or set `enabled`, `threshold`, `daily`, `weekly`, `missed`, `resumed` and `certificates`. An omitted `certificates` field preserves its previous value. GET also returns the distinct `intervals` of enabled jobs in seconds for the timing preview |
| GET or PUT /api/settings/risks | Administrator session only. PUT with CSRF accepts the current `revision`, `warningDays`, `criticalDays` and `slowChecks`. A stale revision returns 412. |
| GET or PUT /api/settings/dashboard | Administrator session only. GET returns publication version and job choices. PUT with CSRF accepts `published`, `version` and the complete `jobs` array of `{id,name,portal}` public listings. Omitting `jobs` keeps the approved selection. An empty array clears it while private |
| POST /api/settings/dashboard/preview | Administrator session and CSRF. Validate the same draft and return the anonymous report without publishing |
| GET /public, GET /public/data | Anonymous status page and its JSON feed, both return 404 when private |
| GET /health, GET /ready | Public HTTPS liveness with version and dependency readiness |

## Example paused draft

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

## Revisions and confirmation

Send the quoted revision in `If-Match` on every existing-job command. A missing version returns 428
and a stale one returns 412. Generate a new `Idempotency-Key` per manual click. The server remembers
up to 4,096 receipts for five minutes. Do not retry commands automatically on connection loss.

Enabling or manually sending a write and removing a local job require separate approval.
On `confirmation_required` (HTTP 409), show the returned summary to the operator. **Only after
approval**, repeat the same request with the returned token in `X-Confirmation`. For outbound DELETE
supply the percent-encoded typed name in `X-Job-Name`. MCP uses `confirmation` and `typedName` in
its arguments. Challenges expire in two minutes and are single-use. The agent integration is
responsible for obtaining operator approval before answering a challenge.
