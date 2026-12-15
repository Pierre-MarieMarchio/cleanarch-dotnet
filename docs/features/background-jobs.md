---
type: feature
title: Background jobs
description: What this project runs on a timer, in which process, and how two instances avoid doing the same work twice.
---

# Background jobs

What this project runs on a timer, in which process, and how two instances avoid doing the same
work twice.

## The jobs

| Job | Pass | Default interval |
|---|---|---|
| Maintenance | purges expired idempotency keys | 1 hour |
| <!--#if (localAuth)--> |
| Maintenance | purges expired refresh tokens, and security events past their retention | 1 hour |
| Maintenance | purges dead pending registrations, and deletes the accounts never confirmed | 1 hour |
| <!--#endif--> |
| <!--#if (anyFeature)--> |
| Maintenance | sweeps the data deleted accounts still own ([Accounts](accounts.md#deleting-an-account)) | 1 hour |
| <!--#endif--> |
| <!--#if (reminders)--> |
| Maintenance | purges settled reminders past their retention ([Reminders](reminders.md#the-purge-of-settled-reminders)) | 1 hour |
| Reminders | sends the reminders that fell due | 1 minute |
| <!--#endif--> |
| <!--#if (files)--> |
| Files | inspects deposited files, purges abandoned registrations, reclaims orphaned objects ([Files](files.md#background-passes)) | 1 minute, 1 hour, 12 hours |
<!--#endif-->

Every pass sends an application use case's message through `ISender`, exactly as a controller does;
a job adds a trigger, not logic.
<!--#if (!jobsWorker)-->
The jobs run in the API alone: any other host composes the same use cases and runs none of them on
a timer.
<!--#endif-->
<!--#if (jobsWorker && api)-->
The jobs run in the worker alone: the API and every other host compose the same use cases and run
none of them on a timer.
<!--#endif-->
<!--#if (jobsWorker && !api)-->
The jobs run in the worker alone: every other host composes the same use cases and runs none of
them on a timer.
<!--#endif-->
A pass that throws is logged and retried at the next tick, never stops the host, and never stops its
sibling tasks in the same tick.
<!--#if (accounts)-->
The maintenance purges are also routes under `/api/v1/maintenance`, for an outside scheduler,
behind the `Administrator` policy.
<!--#endif-->

<!--#if (!jobsWorker)-->
## One process: HTTP and jobs

`AppTemplate.Api` serves HTTP and runs the jobs, composed by the one call `AddBackgroundJobs` in
`src/Presentation/AT.Api/Features/BackgroundJobs/Jobs/BackgroundJobsModule.cs`. Each loop
runs on `PeriodicJob.RunAsync`
(`src/Presentation/AT.Presentation.Core/Common/Jobs/PeriodicJob.cs`): one pass at once,
then one per interval, ticks that elapse during a slow pass coalesced, and an immediate return on
shutdown.

The jobs share the API's process because a process of their own is a second image, a second
deployment and a second composition to keep in step with the API's; one image runs both, and
[Several instances](#several-instances) says how to keep the passes off the HTTP instances. A
scheduler such as Quartz.NET or Hangfire is not used: it brings calendars, retries and a dashboard
that interval passes do not need, with tables of its own to migrate. The worker below becomes the
better shape once the jobs compete with HTTP for the same resources under load.
<!--#endif-->
<!--#if (jobsWorker)-->
## The worker

`src/Presentation/<Initials>.Worker` is a generic host that runs the jobs and serves no HTTP. Its
`WorkerComposition.cs` composes the application layer and the modules the passes call, as the API's does, gives every
scope no caller, and calls `AddBackgroundJobs` from
`Features/BackgroundJobs/Jobs/BackgroundJobsModule.cs`; each feature's jobs are under its own
`Features/<Feature>/Jobs/`.
<!--#if (api)-->
The API composes no job and binds no `Jobs` section, and keeps the maintenance routes.
<!--#endif-->
Each loop runs on `PeriodicJob.RunAsync`
(`src/Presentation/AT.Presentation.Core/Common/Jobs/PeriodicJob.cs`): one pass at once,
then one per interval, ticks that elapse during a slow pass coalesced, and an immediate return on
shutdown.

<!--#if (api)-->
The worker migrates nothing: under Compose the `migrate` service applies the migrations and exits
before any host starts, the worker and the API alike, as
[first run](../getting-started/first-run.md#run-with-compose) shows, and at release the migration
bundles run before the hosts. The API, in Development, applies pending migrations at start, and
finds none left.
<!--#endif-->
<!--#if (!api)-->
The worker migrates nothing, and neither does any other host of this project: under Compose the
`migrate` service applies the migrations and exits before the worker starts, as
[first run](../getting-started/first-run.md#run-with-compose) shows, and at release the migration
bundles run before the hosts.
<!--#endif-->
Its tests are in `tests/Presentation/<Initials>.Worker.UnitTests`: `WorkerCompositionTests` builds the
worker from its own `Program.cs` with every registration validated and resolves each use case's
handler it composes in a background scope.
`TheJobs_RunInOneHost`, in `BackgroundWorkTests`, holds that exactly one host calls
`AddBackgroundJobs`.

The jobs have a process of their own because inside the API a pass shares its threads, its
connections, its memory and its image, which then carries every dependency a pass needs. Running the
API's image twice, jobs switched off on the HTTP instances, still starts an HTTP pipeline that serves
no request; a worker that references the API project would start with the HTTP composition's
registrations, and a jobs library both hosts reference would be a project whose only purpose is to
move between hosts. A scheduler such as Quartz.NET or Hangfire brings calendars, retries and a
dashboard that interval passes do not need, with tables of its own to migrate. The price is a second
image and a second deployment, released from the same commit; the shape is worth revisiting once the
worker and the API compose so nearly the same thing that keeping the two in step costs more than the
separation buys.

A setting a pass reads is set on the worker; a setting a use case reads is set on every host that
composes it.
<!--#endif-->

Every pass sends its command and records what came of it through one `JobPass`, in the jobs host's
`Common/Jobs/`: a span from its feature's activity source, one `iterations` count tagged with its
`task` and its `outcome`, the count its handler returns, and a log line. A failure or an exception
is logged and counted, never thrown; a stop that lands mid-pass is not a failure. A pass on an
interval of its own runs in `IntervalPassBackgroundService<TCommand>` beside it; the maintenance
tasks run one after another in `MaintenanceBackgroundService`, on one timer and in one scope, and
when every one of them is disabled it ends once it has said so at start.

A pass opens its own scope with `CreateBackgroundScope()`. In that scope `ICurrentUser.UserId`
throws, since no one is calling, and the audit actor records nobody, since no one made the write.
A use case that needs a caller fails loudly there instead of acting for no one.

A pass whose items must not share a context runs each one through `IIsolatedRegistrationRunner`,
which resolves the registration of a service at a given position in a scope of its own, with no
caller as the pass has none, so an item that fails leaves nothing staged for the next.
`IsolatedRegistrationRunnerTests` holds it.
<!--#if (anyFeature)-->
The orphaned user data sweep walks each `IUserDataErasurePolicy` a page at a time:
`ListDataOwnerIdsAsync(after, limit)` lists up to 500 owner ids past the last id of the page before,
and `IUserAccountDirectory.FindMissingAsync` answers in one query which of them no longer have an
account, so a pass costs two queries per page rather than one per owner. The database orders and
compares the ids, since SQL Server orders a `uniqueidentifier` otherwise than `System.Guid` and SQLite
compares text: a page sorted or merged in memory would skip owners. `Pages.ToOwnerIdPageAsync`, in
Persistence's `Common/Queries`, writes that query once for every feature. Only the owners found
missing go through the policy, each one this way: a policy that fails for one owner touches neither
the next owner nor the next policy. A policy whose listing fails, or whose page the directory cannot
answer, is logged and retried at the next pass, with no owner taken for gone, and the next policy is
swept all the same. `SweepOrphanedUserDataTests` holds both. `SharedAuthorErasurePolicy` lists, as its owners, the ids held in `CreatedBy` and
`LastModifiedBy` of every audited record without an `OwnerId`, in one query over all of them, and
erases a deleted account from those columns, so a row no account owns keeps no author who is gone.
A pass converges: a deleting policy leaves no row of the owner, an anonymising one hands the rows to
`UserId.DeletedAccount`, which no feature lists among its owners, and the author policy leaves null
where the id was, so the next pass sweeps nothing.
<!--#endif-->
<!--#if (localAuth)-->
The pending registration purge deletes a registration once it is past its lifetime and its last code
was mailed more than a day ago, not at its expiry: the codes mailed to one address are counted over
the last day from the rows that remain, so a row deleted sooner would hand its address back the
codes it spent. The unconfirmed account purge deletes every account whose address was never
confirmed, whatever its age, since nothing can confirm it any more. One with an external sign-in
goes too: no path creates such an account now, and one left from before signs in by no method, the
provider's included, nor is linked to an identity. Deleting it frees that identity: its next sign-in
creates a confirmed account, as an external sign-in at the address of an unconfirmed account does.
Each goes as an administrator's deletion does: an `AccountDeleted` security event, then
`UserAccountDeleted` published once the account is gone, for the other features to erase their data.
It re-reads each account before deleting it, so a pass run twice, or on two instances at once,
deletes and announces each account once.
<!--#endif-->

## Leases

<!--#if (postgreSql)-->
A pass that must not run twice at once takes `ILeaderLease` inside its use case: a PostgreSQL
advisory lock held on a dedicated, unpooled connection for the duration of the pass.
<!--#endif-->
<!--#if (sqlServer)-->
A pass that must not run twice at once takes `ILeaderLease` inside its use case: a SQL Server
application lock (`sp_getapplock`, owned by the session) held on a dedicated, unpooled connection for
the duration of the pass.
<!--#endif-->
<!--#if (sqlite)-->
A pass that must not run twice at once takes `ILeaderLease` inside its use case: an in-process lock
held for the duration of the pass, since SQLite is a file for one instance.
<!--#endif-->
A crashed process releases the lease with its connection, so nothing waits for a timeout. A second
instance's pass stands by and reports zero; the lease, not the pass, logs that refusal once, naming
itself, so the use case keeps only its visible call to `TryRunExclusivelyAsync`. A pipeline behaviour
taking the lease would hide that call, which is why the lease stays out of the three behaviours of
[ADR 0003](../decisions/0003-use-cases-are-mediator-messages-and-ports-are-explicit.md).

The lease sits in the use case, never in the loop, so that every caller of the operation is
excluded: a timer, an HTTP request or another host alike. A background service only triggers
its pass. `BackgroundWorkTests` holds that no background service takes the lease and that a use case
does;
<!--#if (postgreSql)-->
`LeaderLeaseTests` proves the exclusion on a real PostgreSQL.
<!--#endif-->
<!--#if (sqlServer)-->
`LeaderLeaseTests` proves the exclusion on a real SQL Server.
<!--#endif-->
<!--#if (sqlite)-->
`LeaderLeaseTests` proves the exclusion inside one process.
<!--#endif-->
A lease's name is part of the deployment: two releases running side by side during a rolling
deployment must spell it the same, or both run the pass.
<!--#if (!anyFeature)-->
No pass of this project takes one yet: the maintenance purges are idempotent.
<!--#endif-->
<!--#if (anyFeature)-->

| Lease | Taken by |
|---|---|
| <!--#if (anyFeature)--> |
| `apptemplate.user-data.sweep-orphaned` | the orphaned user data sweep |
| <!--#endif--> |
| <!--#if (reminders)--> |
| `apptemplate.reminders.fire-due` | the reminder pass |
| <!--#endif--> |
| <!--#if (files)--> |
| `apptemplate.files.inspect-deposited`, `apptemplate.files.purge-abandoned`, `apptemplate.files.reclaim-orphans` | the three file passes |
<!--#endif-->
<!--#endif-->

A lease is not a fencing token: leadership can lapse mid-pass without the pass knowing. Each
leased pass therefore states what a repeat costs, and the other passes are idempotent. A pass that
commits one row at a time saves through `TrySaveAsync`, in
`src/Application/AT.Application.Core/Common/Ports/UnitOfWorkExtensions.cs`: a row changed meanwhile
ends the pass with a warning, and the next pass reads it afresh.
<!--#if (reminders)-->
The reminder pass sends, then commits, one reminder at a time, so a crash between the two sends
that one reminder twice: delivery is at least once. A failed send is retried after a minute,
doubling up to an hour, behind the reminders that waited longer: `RetryBackoff`, in
`src/Domain/AT.Domain.Core/Common/Retries/RetryBackoff.cs`, holds that wait.
<!--#endif-->

<!--#if (postgreSql)-->
Each leased pass holds one connection beyond `Database:MaxPoolSize`. A pooler in transaction mode
(pgBouncer) breaks the advisory lock silently; give the lease a session-mode or direct route.
<!--#endif-->
<!--#if (sqlServer)-->
Each leased pass holds one connection beyond `Database:MaxPoolSize`. The application lock belongs to
that session, so a proxy that multiplexes sessions breaks it silently; give the lease a direct route.
<!--#endif-->
<!--#if (sqlite)-->
A lease excludes only the callers of its own process, so a second instance is not stood by; this
project runs as one instance, which [deployment](../guides/deployment.md#when) explains.
<!--#endif-->

## Several instances

<!--#if (!jobsWorker)-->
`Jobs:Enabled` is an instance's role, not a job setting. Leave it `true` on exactly one instance
and set `Jobs__Enabled=false` on the others: they serve every route, start no loop and bind no job
section. The leases and idempotent passes cover what still overlaps, a rolling deployment or a
mistaken double enable, but they are not a substitute for that choice.

`/health/ready` says nothing about the jobs. The `iterations` counter of each loop, tagged with its
`outcome`, does ([Observability](observability.md#metrics)): a flat series is a loop that stopped.

A process of its own for the jobs is the worker, a host beside the API that composes the same
features and modules, gives every scope no caller and calls `AddBackgroundJobs`. On a committed tree,
`dotnet new cleanarch-presentation -n Worker --framework worker --project-name AppTemplate` writes it,
then `dotnet cleanarch add presentation --name Worker` moves the API's `Common/Jobs`
and `Features/*/Jobs` folders and their tests into it, their namespaces with them, with the `Jobs`
settings, and the API stops calling `AddBackgroundJobs`.
A project generated with `--presentation worker` starts that way, and the `README.md` the item
template writes in the worker's folder lists every other line the join changes.
<!--#endif-->
<!--#if (jobsWorker && api)-->
Scale the API freely: it runs no pass. Moving the jobs from the API to the worker is safe in a
rolling deployment: a pass that must not run twice takes its lease in its use case, so the API that
still runs the jobs and the worker that starts running them never run it together, and the other
passes are idempotent.
<!--#endif-->
<!--#if (jobsWorker)-->
Run one worker. A second worker is stood by under each lease
and repeats the idempotent passes, which the leases and the passes survive, but which is not a
reason to run two. `Jobs__Enabled=false` leaves a worker idle, binding no job section.

The worker answers no health probe. The `iterations` counter of each loop, tagged with its
`outcome`, says it runs ([Observability](observability.md#metrics)): a flat series is a loop that
stopped.
<!--#endif-->

## Add a job

**A purge or a sweep joins the maintenance timer**: a command, taking no input, whose handler returns
the count it removed, registered with `AddMaintenanceTask`, which sends it on each pass, by the
`IFeatureJobs` class of the feature's own `Features/<Feature>/Jobs/` folder in the host that runs the
jobs, with its own switch:

```csharp
services.AddMaintenanceTask<PurgeExpiredExportsCommand>(
    "expired exports",
    "Expired exports will accumulate: nothing else removes them.",
    provider => provider.GetRequiredService<IOptions<JobsExportsOptions>>().Value.PurgeEnabled);
```

<!--#if (!jobsWorker)-->
`src/Presentation/AT.Api/Features/Maintenance/Jobs/MaintenanceJobs.cs` registers
the idempotency purge this way.
<!--#endif-->
<!--#if (jobsWorker)-->
`src/Presentation/<Initials>.Worker/Features/Maintenance/Jobs/MaintenanceJobs.cs` registers
the idempotency purge this way.
<!--#endif-->

**A pass with its own interval joins `AddIntervalPass`**: a command of the same shape, and an
`IntervalPass` read from options under `Jobs:<Feature>`, bound and validated only when
`Jobs:Enabled` is true, that gives its interval, its switch and its `JobPass`: a label, what a
switched-off pass leaves undone, and the feature's activity source and counters. The feature's
`IFeatureJobs` class registers it, and `AddBackgroundJobs` finds that class by its type, in the host
that runs the jobs; no feature writes a `BackgroundService` of its own.

```csharp
services.AddIntervalPass<SendDueDigestsCommand>(provider =>
{
    var settings = provider.GetRequiredService<IOptions<JobsDigestsOptions>>().Value;

    return new IntervalPass(_dueDigests, settings.Interval, settings.Enabled);
});
```

<!--#if (reminders)-->
`Features/Reminders/Jobs/ReminderJobs.cs`, in the host that runs the jobs, registers the
reminder pass this way.
<!--#endif-->
<!--#if (files && !reminders)-->
`Features/Files/Jobs/FileJobs.cs`, in the host that runs the jobs, registers the three file
passes this way.
<!--#endif-->
<!--#if (!reminders && !files)-->
No pass of this project runs on an interval of its own yet: `AddIntervalPass` waits in the jobs
host's `Common/Jobs/` for the first one.
<!--#endif-->

Either way, a pass that must run on one instance takes `ILeaderLease` in its use case, not in the
loop.

## Configure

| Section | What it sets |
|---|---|
| [`Jobs`](../reference/configuration.md#jobs) | `Enabled`: whether this instance runs jobs at all |
| [`Jobs:Maintenance`](../reference/configuration.md#jobsmaintenance) | the maintenance interval and each task's switch |
| <!--#if (reminders)--> |
| [`Jobs:Reminders`](../reference/configuration.md#jobsreminders) | the reminder interval and switch |
| <!--#endif--> |
| <!--#if (files)--> |
| [`Jobs:Files`](../reference/configuration.md#jobsfiles) | each file pass's interval and switch |
| <!--#endif--> |
| [`IdempotencyPurge`](../reference/configuration.md#idempotencypurge) | rows deleted per round trip by the idempotency purge |

An invalid interval fails start-up on an instance that runs jobs; it is never read as "disabled".
A pass switched off says so once, at start, in a warning naming what it leaves undone, and then never
runs: it counts no iteration, since a counter ticking for a pass that does nothing tells an operator
no more than that line and the configuration. The hosted service stays registered all the same, so
that the line is there to read.

## Decisions

- [0002 Events after commit, without an outbox](../decisions/0002-events-after-commit-without-an-outbox.md): why a sweep backs every event.
