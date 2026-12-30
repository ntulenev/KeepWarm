# KeepWarm

<a href="#meet-pip"><img align="right" src="src/KeepWarm/wwwroot/pip.png" width="80" alt="Meet Pip, KeepWarm’s onboarding guide"></a>

*A little heat for your sleeping apps.*

KeepWarm calls HTTP endpoints on a schedule and shows operators which calls failed, why,
and when they recovered. Run the .NET 10 host alongside PostgreSQL on an always-on server.
The backoffice, REST clients and MCP agents share the same schedules and retained results.

[Run locally](#run-locally) · [Meet Pip](#meet-pip) · [How it works](#how-it-works) · [Documentation](#documentation)

![KeepWarm dashboard showing six jobs, an eight-minute monitoring gap and recent results](docs/screenshots/dashboard.png)

| Investigate a failed check | Share selected services |
| --- | --- |
| [![Run history filtered to failed calls](docs/screenshots/history.png)](docs/monitoring.md#investigate-a-failure) | [![Public view of scheduled uptime](docs/screenshots/public.png)](docs/monitoring.md#publish-a-read-only-dashboard) |

## Run locally

Install .NET SDK 10, Node.js 24 with npm, PowerShell 7 and PostgreSQL 15 or newer.
Create an empty database owned by the application role. From the repository root,
run these first-time setup commands in a private terminal. The last command prints
a new password once and the hash to store.

```powershell
npm ci
dotnet restore src/KeepWarm.slnx
dotnet build src/KeepWarm.slnx -c Release --no-restore
dotnet dev-certs https --trust
if (-not (Test-Path src/KeepWarm/appsettings.json)) {
    Copy-Item src/KeepWarm/appsettings.example.json src/KeepWarm/appsettings.json
}
dotnet src/KeepWarm/bin/Release/net10.0/KeepWarm.dll password
```

In the ignored `src/KeepWarm/appsettings.json`, set `Database.ConnectionString` and add a login
under `Access.Admins` with the **password hash** as its value. Leave `Access.Tokens` empty unless
you need an agent. Set `Network.SelfHosts` to the hostnames that point to this installation.
Keep the settings file private. See [host configuration](docs/deployment.md#run-locally) for details.

```powershell
dotnet run --project src/KeepWarm -c Release --no-build
```

Open [the console](https://localhost:7443) and sign in. KeepWarm creates its tables on first startup.

## Meet Pip

Pip guides you through your first check. Choose **Try GitHub Status**, review the draft and
select **Save paused**. **Run now** sends one request to GitHub. **Resume** starts scheduled checks.
[Walk through the example with Pip](docs/monitoring.md#try-a-public-health-check).

## Where to find failures and notifications

- **Dashboard → Needs attention → View runs** shows recent scheduled problems.
  For every failed check, including manual runs, open **Run history → Any outcome → failure**.
  Select a row for the HTTP status and diagnostic. This works even with notifications off.
- Select **Incidents** above the jobs list, next to **Portal report**. Check
  **Active incidents** for open problems and **Notification history** for delivery
  results. **Accepted** means the provider acknowledged the message, **rejected**
  means it refused it, and **unknown** means KeepWarm could not confirm delivery.
  [See an example with Pip](docs/screenshots/pip-deliveries.png).
- With **Notify on opening and recovery** enabled and the threshold set to **3**, the
  third consecutive failure opens an incident and sends a message by webhook, Telegram
  or email. The next success sends a recovery. **Queued** and **unconfirmed** count
  messages. If the switches are disabled,
  [configure a delivery channel](docs/alerts.md#notification-channels) and restart the host.

For [certificate expiry reminders](docs/alerts.md#certificate-expiry-reminders), enable
**Notify when TLS certificates approach expiry** in **Settings → Failure and recovery alerts**.
The default windows are 30 days and 7 days. Delivery results appear in **Incidents**.

Choose **Find notifications** in [Pip’s guide](docs/monitoring.md#follow-a-failed-check-with-pip)
to highlight the **Incidents** button.

## Planned workload

KeepWarm targets a **single always-on instance monitoring 10–20 websites**, typically one
HTTP request per site every ten minutes with a shared seven-day history window.

| Sites | Scheduled checks per day | Events per week |
| ---: | ---: | ---: |
| 10 | 1,440 | 10,080 |
| 20 | 2,880 | 20,160 |

Each endpoint adds a job. These estimates exclude manual runs. A skipped slot creates a
history entry. Retries share one entry with the original request. See [scheduling limits](docs/administration.md#state-and-limits)
and [measured reporting performance](docs/verification.md#reporting-for-10-to-20-sites).

## How it works

```mermaid
flowchart LR
    Console[Backoffice] --> Host[KeepWarm]
    Agent[REST or MCP agent] --> Host
    Host --> Scheduler
    Scheduler -->|Due check| Worker
    Worker -->|HTTP| Endpoint[Your app]
    Worker -->|Recorded result| DB[(PostgreSQL)]
    DB -->|History and uptime| Host
    DB -->|Incident changes| Alerts[Notifications]
    Host -->|If published| Public[Read-only dashboard]
```

KeepWarm waits at least one full interval before a job’s first scheduled request. A manual run
on a paused job leaves it paused. [Follow one check from dispatch to recovery](docs/architecture.md#life-of-a-check).

## Documentation

| Task | Guide |
| --- | --- |
| Understand uptime, orange stripes and missed checks | [Monitoring and run history](docs/monitoring.md) |
| Check TLS expiry and unusual latency | [Upcoming risks](docs/monitoring.md#upcoming-risks) |
| Choose what visitors can see | [Public dashboard](docs/monitoring.md#publish-a-read-only-dashboard) |
| Manage jobs, permissions and maintenance windows | [Administration](docs/administration.md) |
| Set history retention or send incident notifications | [History and alerts](docs/alerts.md) |
| Connect an agent or script | [REST and MCP](docs/api.md) |
| Deploy with PowerShell or Docker Compose | [Deployment](docs/deployment.md) |
| Upgrade or restore a database | [Backup and recovery](docs/recovery.md) |
| Understand the scheduler and storage | [Architecture](docs/architecture.md) |

## Verification and release

Run the [local verification steps](docs/development.md#verification-and-release) from the repository root.
They cover the build, tests, coverage, browser checks and PowerShell cleanup.
See [release verification](docs/verification.md) for recorded results.
