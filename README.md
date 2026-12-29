# KeepWarm

Self-hosted HTTP scheduler and backoffice for keeping services warm and triggering recurring work.
Schedule a specific URL with GET, POST, PUT or DELETE. Inspect the response code, duration, failures
and recovery from a browser or an MCP client. The UI shows the release version from the host assembly.

## Run locally

Install .NET SDK 10, Node.js 24 with npm, PowerShell 7 and PostgreSQL. Use a dedicated empty database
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

- Under `Access.Admins`, add one property per login with the Identity v3 password hash as its value.
- Under `Access.Tokens`, add one property per agent name with the **token hash** as its value.
  Keep the raw bearer token in the agent's secret store. Leave this object empty to disable agent access.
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

## State and limits

PostgreSQL stores job names, descriptions, exact request definitions, enabled state and revisions.
The host loads them at startup. Enabled schedules start one full interval after loading.
Only the editable job response contains query values and request bodies. Keep credentials out of
all job fields. Back up the database and protect access to its contents.

- Sessions expire after eight hours. Restart clears sessions, approvals, retry keys, counters,
  charts and history. No application log files are written.
- Defaults are 100 jobs, eight concurrent calls, a one-second tick, 8 MiB responses and up to
  50,000 finished attempts and skips for at most 24 hours. Adjust the four bounds in `Limits`.
- Intervals range from 10 seconds to 24 hours. Deadlines range from 1 to 120 seconds.
  POST and PUT accept up to 64 KiB of UTF-8 JSON or plain text. Browsing linked assets,
  JavaScript execution, outbound credentials, redirects and automatic retries are unsupported.
- Pause prevents future starts. An active request finishes with its original settings. Run now
  is also available on paused jobs. Pause and wait before removing a job. Removal never sends a request.
- A 2xx exchange counts as success. A 202 means the work was accepted. Use idempotent handlers
  for recurring writes. A timeout can leave the outcome unknown at the destination.

## REST and MCP

Send `Authorization: Bearer <raw-token>` over HTTPS. Agents need no admin login or cookie.
An agent can read exact jobs and perform the same job operations as an operator. Use a separate
high-entropy key per agent. Browser clients use the HTTP-only session cookie and `X-CSRF`
returned by `GET /api/session`. Sign in with `POST /api/session` using `loginName` and `password`,
then bootstrap again. Sign out with `DELETE /api/session`.

Point a Streamable HTTP MCP client supporting a static Authorization header at
`https://localhost:7443/mcp`. Use a reachable HTTPS URL when the agent runs elsewhere.
The tools are `jobs`, `history` and `command`. Use `jobs` without arguments for status or provide
`jobId` for editable settings. Use `history` with optional `jobId` or `runId` to read recent results.
The command actions are `create`, `edit`, `pause`, `resume`, `run` and `remove`. Supply `id` and
`revision` on existing jobs, a unique `key` on run, and a complete `draft` on create and edit.

| REST endpoint | Operation |
| --- | --- |
| GET /api/dashboard | Window of 1h, 6h or 24h via `window`. Optional `jobId` |
| GET /api/jobs | Filter by `search`, `method`, `enabled`, `outcome` |
| GET /api/jobs/{id} | Read editable job and ETag |
| POST /api/jobs, PUT /api/jobs/{id} | Create or replace a job |
| POST /api/jobs/{id}/pause, /resume, /run | Change state or request immediate execution |
| DELETE /api/jobs/{id} | Remove the local schedule |
| GET /api/runs | Filter by `jobId`, `from`, `to`, `outcome`, `trigger`, `code` and `cursor` |
| GET /api/runs/{id} | Inspect a redacted run or skip |

Example paused draft

```json
{
  "name": "Storefront",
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

## Verification and release

Run these commands from the repository root after installing the dependencies above.
The browser test starts a temporary, password-protected PostgreSQL cluster on a free loopback
port. Set `PGBIN` to the directory containing `initdb` and `pg_ctl` if needed. The Windows default
is PostgreSQL 15. Use a non-root account and a development HTTPS certificate.

```powershell
npm ci
dotnet restore src/KeepWarm.slnx
dotnet build src/KeepWarm.slnx -c Release --no-restore
dotnet format src/KeepWarm.slnx --verify-no-changes --no-restore
dotnet test src/KeepWarm.slnx -c Release --no-build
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

The cleanup preview reports sizes. Only `-Apply` deletes untracked project-local bin and obj
directories after path, link and tracked-file checks. Run it manually after each implementation
stage with the server and builds stopped. Restore packages before rebuilding.

For a published deployment place a separately provisioned `appsettings.json` beside
`KeepWarm.dll`. Configure an HTTPS certificate for the deployment hostname. Change to the
publish directory and run `dotnet KeepWarm.dll`. The app creates its schema on first startup.
No GitHub Actions are used.

See [architecture](docs/architecture.md) and [release verification](docs/verification.md).
