# Operating and upgrading KeepWarm

[KeepWarm](../README.md) / [Documentation](../README.md#documentation)

Run a single host. Keep a copy of the exact application release, an access-controlled database
backup and the separately protected host settings and certificate. Record which release wrote
each backup. Use PostgreSQL client tools compatible with the database server. Use a protected
password file or the interactive password prompt.

## Before changing versions

1. Stop the old host and verify no calls remain active. Inspect any ambiguous write at its destination.
2. Take a custom-format dump and verify that the archive can be listed. The names below are examples.

```powershell
pg_dump --format=custom --file=keepwarm.dump --dbname=keepwarm
pg_restore --list keepwarm.dump
```

3. Restore to a new database owned by the application role. Use an isolated environment with
   outbound access blocked while rehearsing. A restored enabled job will run after its interval.
   A backup may contain unsent alerts. Leave the webhook endpoint unset for the rehearsal.

```powershell
createdb --owner=keepwarm_app keepwarm_rehearsal
pg_restore --exit-on-error --no-owner --role=keepwarm_app --dbname=keepwarm_rehearsal keepwarm.dump
```

4. In a separate publish directory, configure the restored database in the ignored host settings.
   Use a different HTTPS binding. Review token grants before startup. A legacy token starts
   with read access. Add explicit permissions only for agents that need them.
5. Start the new version once. Startup applies embedded schema migrations transactionally.
   Existing jobs keep their IDs, revisions and enabled flags. The default group is Ungrouped,
   retention starts at seven days, and alerts start disabled. Volatile MVP history cannot be imported.
6. Verify `/health` and `/ready` over HTTPS. Compare IDs, revisions, enabled states and portal
   assignments. Verify one known history range and exercise pause and resume with a test job.
7. For cutover, stop the rehearsal and old hosts. Point one production host at the intended
   database. Recheck readiness, scheduled activity, last cleanup, pending records and version.

## Failure and rollback

- `/health` reports the running version. `/ready` returns 200 when PostgreSQL responds, the
  scheduler heartbeat is less than five seconds old, cleanup has succeeded in the last
  75 minutes and the writer has no failure or dropped records. Otherwise it returns 503.
  During the first cleanup, readiness can remain false. Use liveness for restart decisions.
- On a database outage, restore connectivity and check that the queue drains. Review missing
  history before interpreting success rates. Dropped records cannot be recreated from the
  scheduler. Preserve any evidence before restarting. Avoid replaying an uncertain request.
- Cleanup failure retries after one minute. Check database access, storage space, locks and the
  host clock. Expiration still limits reads. Monitor space separately because deletion permits
  PostgreSQL to reuse pages without necessarily shrinking its files.
- If the upgrade fails, stop the new host. Restore the pre-upgrade dump to a fresh database,
  reinstate the matching old settings and executable, and bring up only that host. Reconcile
  changes made after the backup before re-enabling schedules or notifications.
