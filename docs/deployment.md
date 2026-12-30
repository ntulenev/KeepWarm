# Deployment

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

[Run locally](#run-locally) · [Operate one instance](#operating-one-instance) · [PowerShell](#powershell-deployment-and-recovery) · [Docker Compose](#docker-compose)

## Run locally

Install .NET SDK 10, Node.js 24 with npm, PowerShell 7 and PostgreSQL 15 or newer. Use a dedicated empty database
owned by the application role. The role needs permission to create and alter its own tables and indexes.
Run a single instance. No default administrator, token or jobs are provided.

```powershell
npm ci
dotnet restore src/KeepWarm.slnx
dotnet build src/KeepWarm.slnx -c Release --no-restore
dotnet dev-certs https --trust
if (-not (Test-Path src/KeepWarm/appsettings.json)) {
    Copy-Item src/KeepWarm/appsettings.example.json src/KeepWarm/appsettings.json
}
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
Use the [isolated tests](development.md#verification-and-release) to see a real loopback exchange. Only enable live jobs for
destinations and operations you are authorized to use. Host KeepWarm separately from services
that can sleep. Regular HTTP traffic cannot prevent a deployment, shutdown or forced recycle.

## Publish the host

From the repository root, build the release as shown in [Run locally](#run-locally), then publish it.

```powershell
dotnet publish src/KeepWarm/KeepWarm.csproj -c Release --no-build -o artifacts/publish
```

For a published deployment place a separately provisioned `appsettings.json` beside
`KeepWarm.dll`. Configure an HTTPS certificate for the deployment hostname. Change to the
publish directory and run `dotnet KeepWarm.dll`. The app creates its schema on first startup.

Before upgrading an existing deployment, follow [backup and recovery](recovery.md).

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
Restart restores retained health and resumes the saved schedule without replaying HTTP
requests. A check may be due immediately after startup.

### PowerShell deployment and recovery

Run the scripts from the repository root. Use a protected directory outside the checkout. Supply credentials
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
For rollback follow [recovery](recovery.md) with a compatible database and release.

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
