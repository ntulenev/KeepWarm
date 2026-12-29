# v0.1.0 verification

Local release checks on Windows with .NET SDK 10.0.404, Node 24, PostgreSQL 15,
PowerShell 7 and Playwright Chromium. Reproduce from the repository root using the
[setup and verification commands](../README.md#verification-and-release).
No CI service or live third-party target is used.

| Check | Result |
| --- | --- |
| npm ci and dotnet restore | Passed from clean project output directories |
| Release build | Passed with zero warnings and errors |
| dotnet format --verify-no-changes | Passed with zero files requiring changes |
| dotnet test | 31 passed, zero skipped |
| npm run typecheck | Passed |
| npm run test:client | 3 passed |
| dotnet publish and npm run test:e2e | Passed against an isolated copy of the publish directory and a temporary PostgreSQL cluster |
| build/Verify-Rules.ps1 | Negative probes passed on dotnet and Visual Studio MSBuild, including the test documentation exemption |
| build/Test-Clean.ps1 | Passed disposable checkout checks for preview, deletion, links and tracked files |

The integration tests exercise the real ASP.NET Core pipeline with a test-only loopback
connector. One signed-out schedule warms the exact resource. Other fixtures capture all
four methods, prevent confirmation replay, check idempotency, block redirects, cap responses,
and return 200, 503, timeout and 204. The result is a 50.0% success rate and a recovery.
The MCP client tests use a bearer token to read the tool list, inspect the dashboard and
create a job that is then updated with the REST revision precondition.

The clock tests cover aligned slots, overlap, manual claims, the worker ceiling, edits during
execution, age and count eviction, completion ordering, cancellation, removed jobs, shutdown,
and the 66.7% / 400 ms / 900 ms example. They exercise small configured limits deterministically.
Production load and endurance testing remain outside this check.

Playwright covers the 1366 × 768 and 390 × 844 layouts, a long path, reduced motion, keyboard
drill-down and Back, a stale read, session expiry, refresh while editing, actual PostgreSQL
save/edit/restart and sign-out. The generated bearer credential reads a redacted list and an
editable definition, confirms local removal and verifies the empty catalogue after restart. Recovery and failure graphics use synthetic browser responses.
The production network policy remains active during browser tests. No real remote agent,
production database or external deployment was used.
