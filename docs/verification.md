# Release verification

Run the [local release checks](../README.md#verification-and-release) from the repository root.
This release was exercised on Windows with .NET 10, PostgreSQL 15, PowerShell 7, Node.js and Chromium.
All test credentials were generated locally. Fixtures use disposable databases and mock destinations.

## What was exercised

| Area | Evidence |
| --- | --- |
| Release build and static checks | Clean restore, Release build, formatting, JavaScript type checks and build-rule probes |
| Scheduling | 34 .NET tests including exact retention cutoff, retry after storage failure, overlap, cadence, write confirmation, cancellation and maintenance |
| Browser | Three client tests and three published-host Playwright scenarios including desktop and mobile layouts |
| PostgreSQL | Stored result and streak across restart, shared seven-to-two-day reduction, immediate link expiry, cleanup on restart and pagination through tied timestamps |
| Alerts | Database transitions through failure, maintenance, restart and recovery. The outbound JSON sender was also tested with a loopback fixture in the test host |
| Agent access | REST and MCP scope checks, weekly totals compared with browser counts, and named change log entries |
| Upgrade | Fresh test database created with the v0.1.0 schema and sample jobs. IDs, revisions and enabled flags checked after upgrade and custom-format dump and restore |
| Operations | Database stopped and restarted during readiness checks. The version displayed in the backoffice was checked when generating screenshots |

## Weekly volume rehearsal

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

**Large reports remain slow.** The first full-volume rehearsal returned HTTP 500 on the
weekly dashboard. After switching chart buckets to PostgreSQL date bins and allowing up
to 180 seconds for a report command, both full-week queries completed. The rolling
cutoff had moved by the time they ran, so they covered 6,042,500 and 6,042,100 scheduled
successes respectively. The measurements include startup, shared-host contention and a
test-only trigger used to sample write delays. They do not establish a latency target.
The test did not verify that all pending records drained before the disposable host was stopped.
Prefer a narrow time range or a filtered history page for interactive work at this volume.

The previous MVP results remain available in the
[v0.1.0 verification record](https://github.com/ntulenev/KeepWarm/blob/v0.1.0/docs/verification.md).
