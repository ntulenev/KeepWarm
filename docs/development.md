# Development

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

## Verification and release

Install the [local prerequisites](deployment.md#run-locally). Run the following commands from the repository root.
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

The shared [Roslyn analyzers](../src/Analyzers) run during normal builds. They check service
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

The browser suite checks the phone layout in Chromium. It measures the selected text
inside native filters because a page can fit the screen while the labels are clipped.
To repeat the touch and rotation checks in WebKit after publishing locally, run
`npx playwright install webkit` and
`npx playwright test tests/e2e/mobile.spec.js --browser=webkit`.

The cleanup preview reports sizes. Only `-Apply` deletes untracked project-local bin and obj
directories after path, link and tracked-file checks. Run it manually after each implementation
stage with the server and builds stopped. Restore packages before rebuilding.

Run the checks locally. This project does not use GitHub Actions.

## Screenshots and reporting benchmarks

Run `node tests/e2e/screenshots.js` after publishing to refresh the illustrated examples.
Append image names such as `dashboard job` to refresh only selected files.
Run `node tests/e2e/reporting.js` for the ten-minute cadence and seven-day window. This uses
`pg_stat_statements` in a temporary cluster. The production database needs no extension.
The separate `node tests/e2e/benchmark.js` stress test provisions a disposable six-million-row
database. Reserve several GiB of free space and allow time for index creation.

See [architecture](architecture.md), [deployment](deployment.md) and [release verification](verification.md).
