# Release verification

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

Run the [local release checks](development.md#verification-and-release) from the repository root.

## v1.19.2 release checks

All 272 .NET tests, 17 client tests and 16 Chromium browser tests passed.
Production coverage reached 95.27% of lines and 89.13% of branches.
The Release build, formatting, Roslyn probes, type checks and cleanup checks passed.

The refresh test also passed in WebKit. It covers slow and fast responses, repeated
keyboard activation, reduced motion, retry after failure, background polling and
navigation during a request. The console test passed on rerun after the history
fixture started waiting for the updated timestamp before removing its request handler.

## v1.19.1 release checks

All 272 .NET tests, 17 client tests and 15 Chromium browser tests passed.
Production coverage reached 95.27% of lines and 89.13% of branches.
The Release build, formatting, Roslyn probes, type checks and cleanup checks passed.

The mobile test also passed in WebKit. It checks the space available for filter
labels on Dashboard, Jobs and Run history at eight widths from 320 to 844 px.
It exercises touch navigation, rotation, job and run details, management, the
editor and expanded Settings. A separate 320 px WebKit check confirmed that a
long service name wraps in both the visitor preview and the public dashboard.

## v1.19.0 release checks

All 272 .NET tests, 17 client tests and 14 browser tests passed. Production coverage
reached 95.27% of lines and 89.13% of branches.

- With an isolated PostgreSQL database and a simulated webhook, a ten-day certificate
  produced a single warning across a restart. Moving the urgent threshold to eleven
  days sent one escalation. Two simultaneous reservations for a replacement expiry
  yielded one winner. A renewal invalidated a pending reminder.
- Tests covered saving as an administrator, rejection of agent writes, existing
  clients that omit the new preference, suppression during maintenance and a host
  without delivery channels. The browser opened the job from a certificate receipt
  and checked interval selection and settings layout at 320 px.

## v1.18.3 release checks

All 269 .NET tests, 17 client tests and 14 browser tests passed. Production coverage
reached 95.26% of lines and 89.06% of branches. Checks included keyboard navigation,
Pip opening a collapsed section, draft preservation, estimates for one and three failures,
and weekly coverage warnings on both sides of the eight-day boundary.

## v1.18.2 release checks

All 269 .NET tests, 17 client tests and 14 browser tests passed. Production coverage
reached 95.29% of lines and 89.05% of branches. The browser checks covered a fresh
console, a paused job, filters with no results and keyboard dismissal of metric help.

## v1.18.1 release checks

The Release build, formatting, Roslyn probes, client type checks and cleanup checks passed.
All 269 .NET tests, 17 client tests and 14 browser tests passed. Production coverage reached
95.29% of lines and 89.05% of branches.

The new browser check reproduced the crowded **Upcoming risks** fields on v1.18.0.
At 1,440, 390 and 320 px it now verifies that labels clear the inputs, the three fields
align and the help text stays on separate rows. At 320 px it also exercises the error for
equal TLS thresholds, corrects the urgent threshold and saves the changes.

## v1.18.0 release checks

The Release build, formatting, Roslyn probes, client type checks and cleanup checks passed.
All 269 .NET tests, 17 client tests and 14 browser tests passed. Production coverage reached
95.29% of lines and 89.05% of branches.

- An isolated TLS server returned a valid certificate and one for the wrong host. The
  executor captured only the verified expiry. Database tests covered renewal thresholds,
  retention, changed targets, a time range with no marks, streaks and isolated spikes.
- Browser checks exercised audited settings, reader access, REST and MCP agreement,
  private risk data, a delayed job-list response and both desktop and mobile layouts.
- The [reporting benchmark](development.md#screenshots-and-reporting-benchmarks) used
  10,080 and 20,160 events. With risks included, the dashboard used two metric statements
  per read. Jobs, run history and the MCP weekly summary used one each. Forty concurrent
  public reads shared two metric statements, including with just two of 20 jobs listed.

## v1.17.0 release checks

All 258 .NET tests, 17 client tests and 13 browser tests passed. Production coverage reached
95.73% of lines and 89.12% of branches. PostgreSQL tests covered repeated starts, manual
checks, duplicate writes, a changed interval and maintenance during downtime. The browser
test verified interruption details, mobile layout and matching REST and MCP reports after
two restarts without adding failed or skipped checks.

## v1.16.3 release checks

The Release build, formatting, client type checks, Roslyn probes and cleanup checks passed.
All 256 .NET tests, 17 client tests and 13 browser tests passed. Production coverage reached
95.80% of lines and 89.40% of branches.

The sign-in and sidebar checks cover both motion preferences. The coil brightens and cools
without moving the label. With reduced motion enabled, the original icon stays still.

## v1.16.0 release checks

Version 1.16.0 was exercised on Windows with .NET 10, PostgreSQL 15, PowerShell 7, Node.js and Chromium.
All test credentials were generated locally. Fixtures use disposable databases and mock destinations.

The Release build, formatting, client type checks, Roslyn probes and PowerShell
cleanup checks passed. The local suite passed 256 .NET tests including PostgreSQL
integration tests, 17 client tests and 13 Chromium scenarios.

- **v1.15.1** restored a database with a historical start later than its finish.
  The original row was preserved and the host became ready.
- **v1.15.2** exercised removal of the last job in a portal, calendar inheritance,
  cancellation of a paused save and disabling maintenance from the empty portal.
- **v1.15.3** compared cancellation counts across the dashboard, portal API and MCP.
- **v1.15.4** covered contradictory restored health, tied result timestamps, failure
  rows without causes and inconsistent totals.
- **v1.16.0** stopped the published host for over 21 seconds during a ten-second
  schedule. The offline range reported zero monitoring coverage, no invented slots
  and partial history. REST and MCP agreed after restart. A second restart preserved
  the gap. Separate checks exercised clean shutdown, the opt-in notice, receipt
  storage, retention and incomplete public hours.

With 10 and 20 sites, `node tests/e2e/reporting.js` verified the expected number
of metric statements for a seven-day window. Each dashboard request used two.
Catalogue, run history and MCP weekly summaries used one each. A burst of 40 public
requests shared two metric queries, including when only two of 20 jobs were public.
The shared monitoring checkpoint is a separate background write.

## v1.15.0 release checks

249 .NET tests, 17 client tests and eleven Chromium scenarios passed.
Chromium exercised 208 of 243 reported functions (85.60%). The Release build,
formatting, client type checks, Roslyn probes and PowerShell cleanup checks passed.

Before switching the application writer, the domain predicted the same notification
events as the existing database trigger. The final suite compared the application
and direct insert paths, including exact timestamps, suppression, recovery links
and the retained streak. A forced notification failure rolled back all three writes.
Two concurrent retries of that event committed a single metric, streak and notification.

## v1.14.6 release checks

245 .NET tests, 17 client tests and eleven Chromium scenarios passed.
Response tests covered transient statuses, GET retry limits, explicit expected
codes and precedence among response size, HTTP, content and latency failures.

## v1.14.5 release checks

240 .NET tests, 17 client tests and eleven Chromium scenarios passed.
Checks covered DELETE name confirmation, publication changes after removal,
calendar revisions and confirmation of irreversible retention changes.

## v1.14.4 release checks

238 .NET tests, 17 client tests and eleven Chromium scenarios passed.
Schedule projections and writes use the same domain calculation. Checks covered
target changes, metadata edits, paused imports and case-insensitive uniqueness.

## v1.14.3 release checks

237 .NET tests, 17 client tests and eleven Chromium scenarios passed.
Both protocols rejected extra manual-run keys before creation and refused
previews against missing portals and outdated calendar revisions.

## v1.14.2 release checks

237 .NET tests, 17 client tests and eleven Chromium scenarios passed.
Regression checks covered revision bounds, restored health, empty identifiers,
response evidence, failure ordering, recurrence skips and invalid totals.
The Release build, formatting, compiler probes and cleanup tests passed.

## v1.14.1 release checks

All 233 .NET tests, 17 client tests and eleven Chromium scenarios passed. Chromium
exercised 209 of 243 bundle functions (86.01%). The Release build, full formatting
check, client type checks, compiler probes and PowerShell cleanup checks passed.

The host composition test queued one run, observed it through the reporting interface,
and confirmed a single archive write and an empty queue after shutdown. The published
Logic assembly exposes one public History constructor. Both drain types are internal.
The REST and MCP contracts are unchanged.

## v1.14.0 release checks

All 231 .NET tests, 17 client tests and eleven Chromium scenarios passed. Chromium
exercised 208 of 243 bundle functions (85.60%). The Release build, full formatting
check, client type checks, compiler probes and PowerShell cleanup checks passed.

Tests covered clock changes in Europe/Berlin, midnight crossings, a long window
spanning three local dates, manual calls, deferred alerts, and resuming on cadence.
PostgreSQL tests checked stale revisions, skip persistence and audit entries.
The phone-sized browser scenario checked previews, permissions, dashboard notices
and restart. A separate test revoked an announcement during a report read.
A metadata scan across seven published assemblies found 220 named types. Only the
16-field job request draft reached the 15-field review threshold.

## v1.13.4 release checks

All 223 .NET tests, 17 client tests and ten Chromium scenarios passed. Chromium
exercised 188 of 223 bundle functions. Reflection over the published assemblies counted
nine instance fields on Registry, twelve on History and eleven on Run. Only the flat
job draft still has 15 or more fields. Its wire format remains compatible.

## v1.13.3 release checks

All 223 .NET tests, 17 client tests and ten Chromium scenarios passed. Chromium
exercised 188 of 223 bundle functions. The compiler rejected the positional record
whose first bound could change independently and accepted the get-only version.
The Settings modules passed browser checks for history, notifications and publishing.

## v1.13.2 release checks

All 222 .NET tests, 17 client tests and ten Chromium scenarios passed. PostgreSQL
tests cover a retention reduction before cleanup, an expired opening with a recent
failure and recovery after purge. Chromium exercised 185 of 219 bundle functions.

## v1.13.1 release checks

All 221 .NET tests, 17 client tests and ten Chromium scenarios passed. A delayed
PostgreSQL read overlapping a label change returned the new report and polling
continued. Tests also cover revocation, an empty selection and an hour containing
a known gap. Chromium exercised 184 of 217 bundle functions.

## v1.13.0 release checks

The Release build passed 221 .NET tests including isolated PostgreSQL integration,
17 client tests and ten Chromium scenarios. Production coverage reached 95.62% of
lines and 88.72% of branches. Chromium exercised 184 of 217 bundle functions (84.79%).

The checks cover upgrades from both private and published installations, selecting
two of twenty jobs, renaming and deleting approved jobs, import defaults, stale edits
and revocation during a report read. The browser test checks the mobile preview,
public labels, access restrictions, persistence after restart and removal of the
preview dialog when the administrator returns to the selection.

## v1.12.2 release checks

The final build passed 217 .NET tests including isolated PostgreSQL integration,
17 client tests and ten Chromium scenarios. Production coverage reached 95.54% of lines
and 88.53% of branches. Chromium exercised 156 of 187 bundle functions. The checks
cover overflow, drain, recovery, loss windows over restart and cleanup, retry status,
legacy rows without start times, and invalid run transitions.

## v1.12.1 release checks

The scheduler release passed 210 .NET tests including database integration, 17 client
tests and ten Chromium scenarios. Production coverage reached 95.40% of lines and
88.30% of branches. Chromium exercised 156 of 187 bundle functions. The new cases
cover the hosted worker with two jobs, escaped international URLs, history reload,
manual and skipped slots, and commits crossing a stagger boundary. A late commit
coalesces older missed slots and starts at most one call.

## v1.12.0 release checks

The Release run passed 202 .NET tests including isolated PostgreSQL integration,
17 Node tests and ten Chromium scenarios. Chromium ran 156 of 187 (83.42%)
reported functions in the published bundle.

| Release | .NET tests | Regression checks |
| --- | ---: | --- |
| v1.11.2 | 175 | Route service lookups, factory resolution, shared DI instances and nested response projections |
| v1.11.3 | 181 | Typed history, query-free URLs, response status bounds and legacy delivery outcomes |
| v1.11.4 | 182 | Immutable snapshots and policy isolation after mutating host, origin and range arrays |
| v1.11.5 | 184 | Core dependencies, controlled request deadlines and diagnostic timestamps |
| v1.12.0 | 202 | Command shape, revision checks, record copies, empty retention windows and independent channel receipts |

The [compiler probes](../build/Verify-Rules.ps1) exercise the 15 build rules. They
include accepted examples and intentional violations. KW012 checks known business
names and primitive signatures. A separate recursive test follows model properties
reachable from application and repository contracts. Adding a new business concept
still requires deciding which values belong in a dedicated type.

## v1.11.1 release checks

The Release run passed 175 .NET tests including isolated PostgreSQL integration,
17 Node tests and ten Chromium scenarios. Chromium ran 156 of 187 (83.42%)
reported functions in the published bundle.

The retention preview now returns a named `RetentionPreview` from `IHistory`. Its count is
nonnegative and its cutoff uses UTC. The tests check that an event exactly at the boundary
is retained, the preview leaves the existing policy in place and the HTTP response keeps
the same three fields (`expected`, `count` and `cutoff`).

Build rule `KW011` checks public method and property results for tuple types, including
nested results in tasks, collections and arrays. Private helper methods may use tuples.
Both the .NET CLI and Visual Studio MSBuild rejected an intentional public tuple return.

## v1.11.0 release checks

The Release run passed 173 .NET tests including isolated PostgreSQL integration,
17 Node tests and ten Chromium scenarios. Chromium ran 156 of 187 (83.42%)
reported functions in the published bundle.

- Publication starts off and persists across restart. The browser test covers cancelling
  publication, administrator confirmation, anonymous reads on a phone-sized screen and
  disabling publication with the page still open. Viewers and agent tokens cannot publish.
- The anonymous JSON test checks the complete set of fields. It uses a job with a private
  query string and literal HTML in the name. The tests also cover URL-like names,
  empty hours, weighted uptime and expiry of old samples.

## v1.10.0 release checks

The Release run passed 169 .NET tests including isolated PostgreSQL integration,
17 Node tests and nine Chromium scenarios. Chromium ran 152 of 180 (84.44%)
reported functions in the published bundle. The contract checks cover credential
redaction, invalid and oversized inputs, permission snapshots, retry keys and typed
identifiers. The browser and REST tests verify that missing job revisions still return HTTP 428.

## v1.9.0 release checks

The Release run passed 164 .NET tests including isolated PostgreSQL integration,
17 Node tests and nine Chromium scenarios. Chromium ran 152 of 180 (84.44%)
reported functions in the published bundle.

- **v1.8.1** kept a failed check visible after a capacity skip and a manual success.
  Restarting after a shorter interval or a resume preserved the new first deadline.
  Closing the editor before preview completed left the saved job paused.
- **v1.8.2** separated current-target statistics from older history. A retained
  eight-day-old run opened under a 30-day policy. Cancelling a single resume left
  the job revision unchanged.
- **v1.9.0** recorded channel outcomes independently, retained an interrupted
  reservation across a restart and expired old receipts. REST and MCP agreed on
  openings, failures and recoveries. A separate published-host check returned
  100 complete entries for 106 matching events. Narrowing the period to one hour
  returned all 59 matches. An older combined result stayed identifiable.
- A confirmed administrator test sent only to the selected local fixture.
  The viewer account and the reader token could inspect the timeline and
  could not send tests. No production provider or mailbox was contacted.
- Two jobs in one portal produced one missed-check warning. Paused jobs and
  maintenance were excluded. Restarting preserved suppression. A scheduled
  HTTP failure rearmed the warning and independently opened an incident.

## v1.8.0 release checks

The Release run passed 160 .NET tests including isolated PostgreSQL integration,
17 Node tests and eight Playwright scenarios. Chromium ran 136 of 164 (82.93%) reported
functions in the published bundle. Browser coverage measures executed functions
separately from .NET line and branch coverage.

- **v1.7.1** isolated the new target’s health after a change of destination, response
  rule or portal. Tests cover late completion, restart, renamed jobs and incident thresholds.
- **v1.7.2** kept older pages stable while viewing a run and restarted pagination
  on Refresh. Chromium reached 201 distinct records after a delayed insert and 321
  after another 120 arrivals. The CSV respected the time range and portal filter.
- **v1.8.0** kept a four-slot warning visible after a successful manual call. A reader
  inspected the four scheduled events from the dashboard. REST and MCP agreed on job
  states and counts and omitted private request details.
- With 20 simultaneous starts and eight free workers, the preview estimated 12 missed
  starts. With seven free it estimated 13. Staggering gave 20 distinct starts, matching
  the registry. Cancelling bulk resume left the selected schedules paused.

The checks used disposable fixtures. They did not contact production destinations or
exercise external notification delivery.

## v1.7.0 release checks

The Release run passed 151 .NET tests including isolated PostgreSQL integration, 13 Node
tests and seven Playwright scenarios. Notification tests used local fixtures. The published
hashing command accepted 12 characters, rejected 11 and never echoed either input. The
interactive keyboard prompt and live SMTP delivery remain untested.

- The editor preserves line endings in required text, JSON paths and expected values
  on a metadata edit. Explicit edits, empty JSON strings and clearing a check are covered.
- A history refresh after 120 arrivals made all 320 distinct runs reachable. The test
  also checks CSV export during a window change, reuses a removed job's name and
  verifies that historical portals stay out of maintenance settings.
- MCP tests cover paging, partial ranges, grouped failures, incidents, read permissions,
  command approval and repeat requests with the same idempotency key.
- Delivery tests exercise failed sends, failed acknowledgments and cancellation during
  a send. Request tests cover retry decisions, response parsing and failure categories.

Chromium executed 119 of the 157 bundle functions reported by V8 (75.80%).
The Node tests separately covered every line and branch of the history paging and export
helper. These two measurements have different scopes and exclude the .NET host.

## v1.6.0 regression checks

The Release run passed 101 .NET tests including isolated PostgreSQL integration, seven
client tests and six Playwright scenarios on the published host. The console test compares
the version in the backoffice and `/health` with the project version across a restart.

- Slow configuration writes leave unrelated schedules running. Commit, cancellation,
  conflict and import tests advance a controlled clock while the store is waiting.
- Editing metadata preserves CRLF, LF, empty and absent HTTP bodies. An intentional
  payload edit replaces the saved text.
- A partial expiry shortens a failure streak immediately. Tests cover pending writes,
  recovery at the cutoff and startup restoration. Job history retains custom dates.
- Both maintenance screens submit durations. Delayed writes keep the suppression decision
  made at completion, including across cleared and replaced windows.
- Retry validation covers request changes and schedule-only copies. The build probes
  check all ten project diagnostics and distinguish invalid XML parameters, formatting
  and indentation from valid inherited documentation.

## Companion and health checks

The v1.5.0 Release run passed 81 .NET tests including database integration, six client
tests and five published-host Playwright scenarios. The new walkthrough covers the first
visit, topic navigation, form edits, saving a paused draft, switching to a mobile viewport,
signing out and read-only access. The automated test ends the example before sending a
public request. Local HTTP fixtures cover the JSON match and mismatch cases introduced
with the v1.4.1 fix for numeric, boolean and null values.

In a separate manual check with a disposable database, Pip prepared the GitHub Status
example. Saving paused produced zero events. One explicit manual run returned HTTP 200,
matched `status.indicator` against `none` and left the schedule paused. The result describes
one observation. GitHub’s reported status can change.

## What was exercised in v1.4.0

| Area | Evidence |
| --- | --- |
| Release build and static checks | Clean restore, Release build, formatting, JavaScript type checks and build-rule probes |
| Scheduling and application | 73 .NET tests including simultaneous dispatch for 10 and 20 sites, staggering, exact cutoff, retries, response checks, overlap, cadence, write confirmation, cancellation, maintenance, domain invariants and DI scopes |
| Browser | Three client tests and four published-host Playwright scenarios including desktop and mobile layouts |
| PostgreSQL | Stored result and streak across restart, shared seven-to-two-day reduction, immediate link expiry, cleanup on restart and pagination through tied timestamps |
| Alerts | Failure, maintenance, restart and recovery. Loopback webhook and heartbeat, simulated Telegram, SMTP option validation and duplicate daily and weekly summary suppression. No live messages were sent |
| Administration | Bulk operations, paused imports above 512 KiB, transaction rollback, audit entries, read-only browser permissions, token expiry and rotation across restart |
| Agent access | REST and MCP scope checks, failure diagnosis, incident summary, weekly totals compared with browser counts and named change log entries |
| Upgrade | Fresh test database created with the v0.1.0 schema and sample jobs. IDs, revisions and enabled flags checked after upgrade and custom-format dump and restore |
| Operations | Database stopped and restarted during readiness checks. PowerShell deployment and Docker Compose smoke tests with a disposable PostgreSQL 17 database, HTTPS readiness and a clean writer shutdown. Backoffice version checked while generating screenshots |

## .NET coverage

[Test-Coverage.ps1](../build/Test-Coverage.ps1) reads class-level Cobertura counts from
production assemblies. The local thresholds are 90% of lines and 85% of branches.

| Release | Production lines | Production branches | Skipped tests |
| --- | ---: | ---: | ---: |
| v1.14.1 | 4,721 / 4,933 (95.70%) | 2,864 / 3,231 (88.64%) | 0 |
| v1.14.2 | 4,775 / 4,988 (95.73%) | 2,950 / 3,333 (88.51%) | 0 |
| v1.14.3 | 4,786 / 4,999 (95.74%) | 2,952 / 3,335 (88.52%) | 0 |
| v1.14.4 | 4,808 / 5,018 (95.82%) | 2,966 / 3,343 (88.72%) | 0 |
| v1.14.5 | 4,836 / 5,045 (95.86%) | 2,974 / 3,347 (88.86%) | 0 |
| v1.14.6 | 4,839 / 5,048 (95.86%) | 2,984 / 3,359 (88.84%) | 0 |
| v1.15.0 | 4,976 / 5,187 (95.93%) | 3,100 / 3,477 (89.16%) | 0 |
| v1.15.1 | 4,979 / 5,191 (95.92%) | 3,103 / 3,481 (89.14%) | 0 |
| v1.15.2 | 4,986 / 5,202 (95.85%) | 3,114 / 3,493 (89.15%) | 0 |
| v1.15.3 | 4,988 / 5,204 (95.85%) | 3,114 / 3,493 (89.15%) | 0 |
| v1.15.4 | 5,015 / 5,231 (95.87%) | 3,141 / 3,519 (89.26%) | 0 |
| v1.16.0 | 5,218 / 5,447 (95.80%) | 3,254 / 3,640 (89.40%) | 0 |
| v1.17.0 | 5,355 / 5,594 (95.73%) | 3,335 / 3,742 (89.12%) | 0 |
| v1.18.0 | 5,526 / 5,799 (95.29%) | 3,398 / 3,816 (89.05%) | 0 |
| v1.18.2 | 5,526 / 5,799 (95.29%) | 3,398 / 3,816 (89.05%) | 0 |
| v1.18.3 | 5,526 / 5,801 (95.26%) | 3,402 / 3,820 (89.06%) | 0 |
| v1.19.0 | 5,641 / 5,921 (95.27%) | 3,451 / 3,872 (89.13%) | 0 |
| v1.14.0 | 4,719 / 4,931 (95.70%) | 2,860 / 3,227 (88.63%) | 0 |
| v1.13.4 | 4,416 / 4,625 (95.48%) | 2,620 / 2,960 (88.51%) | 0 |
| v1.13.3 | 4,335 / 4,544 (95.40%) | 2,604 / 2,940 (88.57%) | 0 |
| v1.13.2 | 4,313 / 4,522 (95.38%) | 2,581 / 2,914 (88.57%) | 0 |
| v1.13.1 | 4,291 / 4,487 (95.63%) | 2,574 / 2,898 (88.82%) | 0 |
| v1.13.0 | 4,274 / 4,470 (95.62%) | 2,557 / 2,882 (88.72%) | 0 |
| v1.12.2 | 4,133 / 4,326 (95.54%) | 2,461 / 2,780 (88.53%) | 0 |
| v1.12.1 | 4,022 / 4,216 (95.40%) | 2,384 / 2,700 (88.30%) | 0 |
| v1.12.0 | 4,005 / 4,189 (95.61%) | 2,363 / 2,680 (88.17%) | 0 |
| v1.11.5 | 3,828 / 4,007 (95.53%) | 2,279 / 2,584 (88.20%) | 0 |
| v1.11.4 | 3,828 / 4,007 (95.53%) | 2,279 / 2,584 (88.20%) | 0 |
| v1.11.3 | 3,822 / 4,001 (95.53%) | 2,269 / 2,574 (88.15%) | 0 |
| v1.11.2 | 3,730 / 3,919 (95.18%) | 2,095 / 2,337 (89.64%) | 0 |
| v1.11.1 | 3,721 / 3,903 (95.34%) | 2,095 / 2,335 (89.72%) | 0 |
| v1.11.0 | 3,713 / 3,895 (95.33%) | 2,095 / 2,335 (89.72%) | 0 |
| v1.10.0 | 3,549 / 3,732 (95.10%) | 2,026 / 2,261 (89.61%) | 0 |
| v1.9.0 | 3,330 / 3,489 (95.44%) | 1,783 / 1,992 (89.51%) | 0 |
| v1.8.2 | 3,099 / 3,246 (95.47%) | 1,740 / 1,946 (89.41%) | 0 |
| v1.8.1 | 3,085 / 3,226 (95.63%) | 1,728 / 1,926 (89.72%) | 0 |
| v1.8.0 | 3,050 / 3,191 (95.58%) | 1,695 / 1,886 (89.87%) | 0 |
| v1.7.0 | 2,815 / 2,960 (95.10%) | 1,531 / 1,746 (87.69%) | 0 |
| v1.6.0 | 2,512 / 2,931 (85.70%) | 1,323 / 1,728 (76.56%) | 0 |

The v1.5.0 Release run covered 2,439 of 2,880 production lines (84.69%) with no skipped tests.

The v1.4.0 Release run exercised 2,436 of 2,883 production lines (84.5%), including 519 of
556 persistence lines (93.3%). There were no skipped tests. Coverage excludes the browser
scenarios, which run against a separate published host.

The v1.1.0 Release run exercised 1,962 of 2,272 production lines (86.4%) in the Cobertura
report, including 448 of 454 persistence lines (98.7%). The v1.0.0 baseline covered 1,321
of 2,083 production lines (63.4%) in 34 tests. Since v1.1.0 the suite has included PostgreSQL
adapters in the instrumented test process.

## Reporting for 10 to 20 sites

One scheduled check per site every ten minutes produces 1,008 events per site in seven days.

For v1.14.0, the public dashboard served 40 concurrent reads with two metric queries
in total at each load, including the case with only two of twenty sites published.
The fixture used 10,080 and 20,160 events. Each row represents 40 warm reads on this
machine. Timings include the HTTP round trip and can vary with other local work.

| v1.14.0 | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 27.69 / 59.06 | 45.65 / 58.87 |
| Jobs | 1 | 9.76 / 15.73 | 28.21 / 32.71 |
| Run history | 1 | 11.98 / 23.93 | 21.29 / 26.03 |
| MCP weekly summary | 1 | 9.12 / 10.71 | 19.68 / 29.79 |

For v1.13.0, a cold public report served 40 concurrent reads with **two metric queries
in total** in each of three cases. We published all 10 sites, all 20 sites, then just 2 of
20 sites. Every response matched the approved count and the expected 24 hourly blocks
and uptime. The table shows 40 warm reads per operation on this machine with 10,080
and 20,160 events respectively.

| v1.13.0 | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 19.61 / 23.76 | 45.90 / 64.82 |
| Jobs | 1 | 15.90 / 20.58 | 26.39 / 33.75 |
| Run history | 1 | 13.30 / 17.70 | 30.97 / 39.85 |
| MCP weekly summary | 1 | 13.76 / 15.94 | 31.20 / 37.12 |

For v1.12.0, the local benchmark loaded 10,080 and 20,160 events. Each measurement
covers 40 warm reads while other checks ran. These figures describe this machine
and test run. At each load, the cold public dashboard served 40 concurrent reads
with **two metric queries in total**.

| v1.12.0 | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 27.24 / 39.88 | 63.46 / 75.67 |
| Jobs | 1 | 14.50 / 22.85 | 28.43 / 57.19 |
| Run history | 1 | 14.02 / 18.59 | 22.23 / 26.69 |
| MCP weekly summary | 1 | 12.94 / 15.86 | 19.34 / 25.94 |

For v1.11.0, `node tests/e2e/reporting.js` starts with a cold public report and issues
40 concurrent anonymous requests. At both 10 and 20 sites, PostgreSQL executed **two
metric queries for the entire burst**. One groups completed attempts by job and hour.
The other reads the latest scheduled evidence. All 40 responses matched. The ordinary
dashboard still used two metric queries per read, and Jobs, history and the MCP weekly
summary used one each.

The v1.9.0 run used 10,080 and 20,160 events. Each measurement covers 40 warm
requests while other checks ran. Opening the incident timeline issues a separate
query on demand. Dashboard and history reads kept their existing statement counts.

| v1.9.0 | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 21.23 / 25.59 | 49.50 / 60.22 |
| Jobs | 1 | 13.76 / 16.23 | 19.39 / 21.95 |
| Run history | 1 | 14.74 / 16.18 | 21.14 / 22.84 |
| MCP weekly summary | 1 | 12.03 / 15.68 | 23.05 / 25.88 |

The v1.8.0 run checked the new scheduled slot counts, rates and live job count
alongside the existing report assertions. Each cell covers 40 warm local requests
on a shared development machine. Other builds and browser checks ran concurrently.
The number of metric statements stayed constant at both sizes. Timings are local
observations and can vary with load.

| v1.8.0 | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 44.24 / 71.91 | 92.56 / 120.80 |
| Jobs | 1 | 20.60 / 30.50 | 43.86 / 58.21 |
| Run history | 1 | 23.13 / 31.00 | 69.95 / 221.19 |
| MCP weekly summary | 1 | 22.06 / 26.44 | 54.87 / 288.60 |

The v1.6.2 run included the retained job and portal selectors. History grouped events by
job and portal, then looked up the latest names using the job and time index. Each row
below summarizes 40 warm local requests per workload on a shared host.

| v1.6.2 | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 36.76 / 66.08 | 60.74 / 87.81 |
| Jobs | 1 | 16.00 / 33.24 | 20.41 / 46.05 |
| Run history | 1 | 22.07 / 28.05 | 37.80 / 48.49 |
| MCP weekly summary | 1 | 17.56 / 22.37 | 35.42 / 52.22 |

The v1.6.0 run verified the totals, chart buckets, history page, per-job streaks and MCP
summary at both sizes. It confirmed two metric queries per dashboard read and one each
for Jobs, Run history and the MCP weekly summary. This check targets consistency and
statement counts. Local latency varies with other work on the host.

| v1.6.0 after build checks | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 60.08 / 94.62 | 122.02 / 291.45 |
| Jobs | 1 | 33.29 / 59.80 | 68.35 / 182.64 |
| Run history | 1 | 23.79 / 31.19 | 38.52 / 88.61 |
| MCP weekly summary | 1 | 26.19 / 31.76 | 40.61 / 59.19 |

The 20-site dashboard p95 varied from 369.42 ms during build checks to 291.45 ms
afterward. The earlier v1.5.3 run measured 138.32 ms. Use a controlled host with
comparable background load before drawing performance conclusions between releases.

The **v1.4.0** run seeded 10,080 and 20,160 events. It verified totals against the dashboard,
history and MCP results, then counted queries for 40 warm reads per view at each size.
These are local HTTPS response times on a shared machine. Use them as a reference for sizing.

| View | Metric SELECTs per read | 10 sites, median / p95 (ms) | 20 sites, median / p95 (ms) |
| --- | ---: | ---: | ---: |
| Dashboard | 2 | 18.99 / 24.27 | 34.21 / 42.91 |
| Jobs | 1 | 14.31 / 17.87 | 15.07 / 16.85 |
| Run history | 1 | 12.58 / 14.57 | 11.43 / 13.41 |
| MCP weekly summary | 1 | 17.92 / 19.57 | 19.25 / 23.51 |

### Historical comparison

The local comparison used v1.0.3 as the baseline and v1.1.0 for the revised reporting queries.
Both builds used the default seven-day retention. The fixture seeded paused jobs, alternating
between two portals, with successful requests and HTTP 503 failures. No live websites were called.

| View | Metric SELECTs before → after | 10 sites, median ms before → after | 20 sites, median ms before → after | 20 sites, p95 ms before → after |
| --- | ---: | ---: | ---: | ---: |
| Dashboard | 4 → 2 | 17.39 → 15.29 | 31.73 → 26.49 | 39.70 → 31.58 |
| Jobs | 4 → 1 | 21.37 → 9.24 | 37.78 → 15.40 | 43.17 → 18.48 |
| Run history | 5 → 1 | 32.90 → 8.15 | 36.79 → 10.70 | 45.29 → 12.77 |
| MCP weekly summary | 4 → 1 | 17.16 → 8.26 | 27.09 → 14.17 | 31.90 → 17.88 |

Each measurement includes local HTTPS, server work and response parsing for one view.
After five warmups, the harness timed 40 sequential reads of the full week per operation.
The p95 in this table measures report latency. The p95 in the application measures website
duration. PostgreSQL statement counters exclude transaction control, unrelated background
work and setup. Several statements can share one database round trip. Run history previously
made two HTTP requests per refresh and now makes one. The dashboard still makes two passes
over the selected events. Computing a separate p95 for every bucket during a single pass
was slower in this test.

These results describe 10,080 and 20,160 events on a shared Windows host with a warm database.
Hardware, query filters, concurrent writers, network latency and cache state affect timings.
No precomputed tables, extra indexes or cache invalidation are needed for this workload.

Run `node tests/e2e/reporting.js` after publishing. The script starts a private PostgreSQL
cluster with `pg_stat_statements`, verifies counts, marks, streaks and aggregate results, then
removes its cluster. To repeat the baseline comparison, pass the path to a separate published
v1.0.3 directory as the first argument. That mode simulates the original Jobs and Run history
request sequences. The application does not load the extension.

## Weekly volume rehearsal

The following stress-test results are from **v1.0.0**, before the reporting changes.
The larger workload was outside the v1.1.0 target and was not rerun.

Run `node tests/e2e/benchmark.js` after publishing. This is a local sizing example on a shared
machine. Timings depend on disk, cache, PostgreSQL settings, concurrent activity and the data mix.

The fixture bulk-loaded **6,048,000** narrow success rows, representing 100 schedules every ten
seconds for seven days. It rebuilt secondary indexes after seeding. Loading bypassed per-event
triggers only in the temporary database. The metric table and indexes occupied **2,546,761,728
bytes (2.37 GiB)** before adding 300,000 expired rows to exercise cleanup. Individual descriptions
and longer paths can materially change storage needs.

The scheduler ran against a portal in maintenance. This exercises slot accounting and database
writes without sending outbound traffic. The delay probe measured wall-clock time from scheduled
slot to database insertion, including scheduling and writer latency. This exercise measures
retained-volume queries and cleanup. It does not simulate a week of network requests.

| Measurement | Observed value |
| --- | --- |
| First one-hour dashboard | 7.64 s |
| Seven-day dashboards | 33.56 s during cleanup and 57.57 s on the repeat query |
| Latest 100 runs | 35 ms |
| Sampled host working set | 90.9, 113.5 and 114.8 MiB, excluding PostgreSQL |
| Startup cleanup | 305,300 deleted rows, including seed rows that aged out |
| Scheduled slot to database insertion | 200 observed maintenance skips, mean 5.485 s and maximum 23.005 s |
| Final diagnostics sample | 461 ms heartbeat age, 300 pending writes, 28.94 s oldest batch age and zero reported drops |

**Large reports were slow in v1.0.0.** The first full-volume rehearsal returned HTTP 500 on the
weekly dashboard. After switching chart buckets to PostgreSQL date bins and allowing up
to 180 seconds for a report command, both full-week queries completed. The rolling
cutoff had moved by the time they ran, so they covered 6,042,500 and 6,042,100 scheduled
successes respectively. The measurements include startup, shared-host contention and a
test-only trigger used to sample write delays. They do not establish a latency target.
The test did not verify that all pending records drained before the disposable host was stopped.
Prefer a narrow time range or a filtered history page for interactive work at this volume.

The previous MVP results remain available in the
[v0.1.0 verification record](https://github.com/ntulenev/KeepWarm/blob/v0.1.0/docs/verification.md).
