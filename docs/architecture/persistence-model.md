---
type: concept
title: Persistence model
description: How this project stores its data, from the schema per feature and the rows apart from the aggregates to the save, deletion and concurrency.
---

# Persistence model

<!--#if (postgreSql)-->
This project stores everything in one PostgreSQL database through EF Core.
<!--#endif-->
<!--#if (sqlServer)-->
This project stores everything in one SQL Server database through EF Core.
<!--#endif-->
<!--#if (sqlite)-->
This project stores everything in one SQLite file through EF Core.
<!--#endif-->
EF maps row records,
never the domain types; a use case commits once through `IUnitOfWork`; and every write that names a
version is refused when the row has moved since. Adding, checking and applying migrations is
[the migrations guide](../guides/migrations.md).

## One database, a schema per feature

Every context reaches the database through the one connection string `ConnectionStrings:Default`.
A feature's tables live in its own schema, so a feature is removed with its migration rather than by
editing a shared model, and the tables no feature owns live in `platform`.

A database per module would be several things to configure, back up and keep in step, for one
process that deploys as a unit; one schema for every table would leave a feature's tables impossible
to tell apart. No foreign key crosses two schemas and no query joins across them, so a feature that
comes to need isolation a schema does not give, its own scaling, backup policy or compliance
boundary, moves to a database of its own by changing where its context connects. The price is that
a write spanning two contexts is two transactions. A feature declares its schema as the `Schema`
constant of its root configuration, and `AppDbContext` applies every configuration of its assembly
by a scan: adding a table edits no shared file. `PersistenceModelTests` checks that the scan sees
every configuration the business module declares, and `PendingModelChangesTests` that the model it
builds is the one the migrations hold.

| Schema | Tables | Context |
|---|---|---|
| <!--#if (todoLists)--> |
| `todo` | `TodoLists`, `TodoItems`, `TodoItemTags` | `AppDbContext` |
| <!--#endif--> |
| <!--#if (reminders)--> |
| `reminders` | `Reminders` | `AppDbContext` |
| <!--#endif--> |
| <!--#if (files)--> |
| `files` | `StoredFiles`, `StoredFileTags`, `ContentSweepCheckpoints` | `AppDbContext` |
| <!--#endif--> |
| <!--#if (notes)--> |
| `notes` | `Notes` | `AppDbContext` |
| <!--#endif--> |
| <!--#if (externalAuth)--> |
| `external_identity` | `ExternalIdentities`, `RoleAssignments` | `AppDbContext` |
| <!--#endif--> |
| `platform` | `IdempotencyKeys` | `AppDbContext` |
| <!--#if (postgreSql)--> |
| `public` | `__EFMigrationsHistory` of the business context | `AppDbContext` |
| <!--#endif--> |
| <!--#if (sqlServer)--> |
| `dbo` | `__EFMigrationsHistory` of the business context | `AppDbContext` |
| <!--#endif--> |
| <!--#if (localAuth)--> |
| `identity` | `User`, `Role`, `UserRoles`, `UserClaims`, `UserLogins`, `RoleClaims`, `UserTokens`, `RefreshTokens`, `RefreshTokenFamilies`, `UserPasskeys`, `SpentPasskeyCeremonies`, `SpentExternalTokens`, `SecurityEvents`, `DataProtectionKeys`, and its own `__EFMigrationsHistory` | `AuthDbContext` |
<!--#endif-->

Each context declares its schema names as constants, and every table names its schema in its own
configuration, so no default schema is set and a mapping cannot drift into the wrong one by omission.
<!--#if (sqlServer)-->
SQL Server has no `public` schema, so the business context's history table lives in `dbo`, and the
test servers read it back under the context's own name. SQL Server also refuses a foreign key that
gives a table a second cascade path from one principal: `RedundantCascadePathsConvention` drops the
direct cascade the same rows already follow through a longer path, so nothing outlives its principal.
<!--#endif-->
<!--#if (tablePrefixes)-->

This database has no schemas. `SchemaAsTablePrefixConvention` turns each table's schema into a prefix
of its name, `<schema>_<Table>` (`platform_IdempotencyKeys`), when the model is finalised, so the
mappings and the table above stay as written. The business context's history table is
`__EFMigrationsHistory`.
<!--#endif-->
<!--#if (tablePrefixes && localAuth)-->
The identity context's history table is `identity___EFMigrationsHistory`, because two contexts cannot
share one name once no schema tells them apart.
<!--#endif-->
<!--#if (localAuth)-->

The identity tables have a context of their own, `AuthDbContext`, with its own migrations history.
The authentication half migrates without the business half's permission and is removed by deleting a
project. Two contexts are two units of work, so no transaction spans an identity write and a business
write; no code path needs one.
<!--#endif-->

No foreign key crosses from a business table to an account. A record's `OwnerId` is a bare `Guid`
column, and an aggregate's owner is a `UserId` in a project that knows neither EF Core nor any
identity provider.

<!--#if (postgreSql)-->
All contexts built on the one connection string share one Npgsql pool, bounded by
`Database:MaxPoolSize`; [the configuration reference](../reference/configuration.md) says how to size
it against replicas. Only `ILeaderLease` holds connections outside it, one per job pass in progress,
as [background jobs](../features/background-jobs.md#leases) says.
<!--#endif-->
<!--#if (sqlServer)-->
All contexts built on the one connection string share one SqlClient pool, bounded by
`Database:MaxPoolSize`; [the configuration reference](../reference/configuration.md) says how to size
it against replicas. Only `ILeaderLease` holds connections outside it, one per job pass in progress,
as [background jobs](../features/background-jobs.md#leases) says.
<!--#endif-->
<!--#if (files && serverDatabase)-->
The owner's quota lock opens no connection of its own: it is a transaction lock, taken on the pooled
connection of the transaction that checks the quota and inserts the file. The execution strategy
retries that transaction whole: a first attempt commits whatever the request had staged, and a retry
starts from an empty change tracker and empty aggregate trackers (`OwnerQuotaLockTransactionTests`).
A registration is built once, before the first attempt, so a retry after a commit whose
acknowledgement was lost meets its own row: the caller is refused, by the quota or with `409`
`uniqueness.conflict`, and the row, `pending` and unknown to the caller, goes with the abandoned
registrations.
<!--#endif-->
<!--#if (sqlite)-->
SQLite keeps no server-side connection limit, so `Database:MaxPoolSize` has no effect;
[the configuration reference](../reference/configuration.md) lists the setting.
<!--#endif-->
<!--#if (aggregates)-->

## Rows are not aggregates

A rich feature's aggregate is mapped onto `…Record` rows by a mapper, and a tracker remembers which
aggregates a request loaded or added. The aggregate answers only to its own rules and the row only to
the schema; the price is paid in one place, the mapper.

The tracker holds one instance of each aggregate for the scope, and a repository asks it before
mapping a row. An aggregate already tracked is handed back as it is, with what the scope changed on
it and the events it raised, never replaced by a fresh copy of its row, whether a read by id or a
read of a list meets it. An aggregate the scope removed stays removed for the scope: a read by id
answers nothing and a read of a list leaves it out, although its row stays in the table until the
save deletes it.

The feature writes neither the identity map nor the flush by hand. Its repository derives from
`AggregateRepository`, whose `LoadOrTrack` asks the tracker first and maps a row only for an aggregate
the scope has not met. Its tracker derives from `AggregateTracker`, given the record's version column
and the mapper's `WriteTo`, and serves the repository and the save interceptors as one instance per
scope through `IAggregateTracker<TAggregate, TRecord>`. At the save, the tracker writes each live
aggregate onto its row, skips one the scope removed, and names the version the aggregate was read at,
so a concurrent write is a conflict. `AggregateTrackerFlushTests` holds the flush, and
`SharedInstanceRegistrationTests` the one instance.
<!--#if (todoLists)-->

The to-do list's tracker alone overrides the flush: a change to one of its items or tags also touches
the list's row, so the list's version moves with its children.
<!--#endif-->

The mapper is total in one direction, so everything stored becomes domain state. Onto a tracked row
it writes the domain's columns and leaves the version and the audit stamps alone, so EF's own diff
decides what to write. A mapper that forgets a property loses data without failing anything, so a
round-trip test that walks the aggregate's type is the barrier.
<!--#endif-->
<!--#if (tagging)-->

Child rows are entities with composite keys, not owned collections: a tag is keyed by its owner and
its value, so a duplicate is impossible in the database, and reconciliation is a set difference.
<!--#endif-->
<!--#if (notes)-->

## Stores

A simple feature has no mapper, no tracker and no aggregate. Its store loads the owner's row tracked,
checks the caller's version against it, and stages the edit on the row itself. The same unit of work
commits it, and the save interceptors find nothing of it to flush, stamp or publish.

It stamps when a row changed but not who changed it, because the author of an owner's row is the owner,
already in `OwnerId`; an architecture rule keeps `CreatedBy` and the other `*By` columns on `IAuditable`
records, where the audit stamping writes them.
<!--#endif-->

## The save pipeline

Three `SaveChanges` interceptors run, in the order the context attaches them:

| Interceptor | Does |
|---|---|
| Aggregate flushing | writes each tracked aggregate onto its rows, before EF computes its diff |
| Audit stamping | stamps `CreatedAt`, `CreatedBy`, `LastModifiedAt`, `LastModifiedBy` on what changed |
| Domain event dispatch | collects the staged aggregates' events, and publishes them after the commit, an explicit transaction's when there is one |

They are interceptors rather than steps of the unit of work, so a stray `SaveChangesAsync()` flushes
and publishes too, while the synchronous `SaveChanges()` is refused
([ADR 0002](../decisions/0002-events-after-commit-without-an-outbox.md)). The business context
attaches all three with `UseAggregateFlushing`, `UseAuditStamping` and `UseDomainEventDispatch`.
No code under `src` calls the synchronous `SaveChanges()` on any context, and an architecture test holds it.
<!--#if (localAuth)-->
The identity context attaches none: it has no aggregate and no audited row.
<!--#endif-->

<!--#if (versionCounter)-->
A fourth, `VersionStampingSaveChangesInterceptor`, runs after these three, from the provider's
registration: it gives each added row `Version` 1 and each modified one the version it loaded plus
one, which [Concurrency](#concurrency) explains.

<!--#endif-->
Stamps record the actor `IAuditActor` names: the caller in a request, nobody in a background job
([Shared mechanisms](shared-mechanisms.md#current-user-and-audit-actor) says who answers).
An unattributed write stores null, never `Guid.Empty`. A modified row that says it is `IAuthorless`
loses its creator and records nobody as its modifier, whoever calls: an anonymised row keeps no id of
its deleted author, even when that account deleted itself in the same request. A modified row whose
only changes set `CreatedBy` or `LastModifiedBy` to null keeps its modification stamp: erasing a
deleted account from a row is no edit of what the row says, and stamping it would replace one author
with the sweep's nobody. `AuditingSaveChangesInterceptorTests` holds both rules.
<!--#if (anyFeature || canAddFeature)-->

The orphaned user data sweep erases a deleted account from the authors of every audited row no account
owns through `SharedAuthorErasurePolicy`. A record counts as owned when the model gives it a property
named `OwnerId`, the name every owner feature and the generator use; the domain's `IOwnedAggregate`
marks the aggregate, not the record the model holds. A record that keeps its owner under another name
is swept as shared, so an owner column is named `OwnerId`. The policy skips owned and keyless types,
reads through every query filter, and loads the rows that name the account a bounded number at a
time, sets each column that holds it to null and saves each batch through the unit of work, rather
than with `ExecuteUpdate`, even a generic one: the save puts the loaded version in its `WHERE` clause,
so a caller who edited the row meanwhile turns the erasure into a conflict, which keeps the batches
already saved and leaves the rest to the next pass, and it raises the version, so a caller who loaded
the row before cannot overwrite the erasure unseen.
<!--#if (versionCounter)-->
A bulk update would skip the counter `VersionStampingSaveChangesInterceptor` raises, which is the
lost update [Concurrency](#concurrency) describes.
<!--#endif-->
<!--#if (anyFeature)-->
`SharedAuthorErasurePolicyTests` holds these rules, the version that rises among them, on a probe
context whose database raises the version itself, and a generated shared aggregate's
`<Feature>AuthorErasureTests` holds them against the database.
<!--#else-->
A generated shared aggregate's `<Feature>AuthorErasureTests` holds them against the database.
<!--#endif-->
<!--#endif-->

## Unit of work and the commit boundary

The use case owns the commit, and nothing else may make one. A repository or a store stages;
`IUnitOfWork.SaveChangesAsync` commits; EF wraps that one save in a transaction, so what the use case
staged lands whole or not at all.

The commit boundary is one save of one named context. A module that owns a context registers
`IContextUnitOfWork<TContext>` for it, and the business module registers the unnamed `IUnitOfWork`
over its own. An untyped boundary could commit one context's writes through another and report
success with zero rows.

Some writes are not the request's to own, and commit on a context of their own: an idempotency claim
must survive whatever the use case that follows does.
<!--#if (externalAuth)-->
So does the mapping of a provider's subject to its owner, written while the request is
authenticated: a failed operation must not roll back a mapping that is true regardless.
<!--#endif-->
<!--#if (localAuth)-->
ASP.NET Core Identity's stores commit as they return, and issuing, rotating or revoking a refresh
token commits the request's unit of work, because a grant must be durable before its value leaves
the process. A refresh-token rotation is one transaction of its own, replayed whole on a transient
failure.
<!--#endif-->

## Deleting removes rows

`DELETE` removes rows; there is no deleted flag. A flag makes every query carry a predicate that one
forgotten filter turns into a data leak, and retention is a question for an audit trail.
`NoPersistenceRecord_CarriesADeletedFlag` holds it.

What must outlive a deletion is written elsewhere, to an audit trail or a history table the
feature's reads never query; an undo or a restore is a feature with its own state. Temporal tables or
triggers would keep history without a flag, tied to one provider and invisible to the code that
reasons about it. A business state that hides a record, archived, cancelled or completed, is not a
deletion: it is a state of the aggregate, named for what it means, and lists filter it as they
filter any other state.

## Concurrency

<!--#if (postgreSql)-->
The version of a row is PostgreSQL's `xmin`: never written by this process, read by the same query
that reads the value, and published as the resource's `ETag`.
<!--#endif-->
<!--#if (versionCounter)-->
The version of a row is a `Version` column: a counter that `VersionStampingSaveChangesInterceptor`
stamps on every save, 1 on insert and the loaded value plus one on update, and published as the
resource's `ETag`. The domain's version is a `uint` and this database has no row version of that
size, so the save pipeline keeps the counter itself.
<!--#endif-->
Two callers that read the same row and then write it would overwrite each other, and a lock held
between a read and a write cannot span two HTTP requests. The version reaches the client instead, so
the client can say which state it decided against, and the database has the last word:
a write puts the version it loaded in its `WHERE` clause, so a writer that loses a race between its load and its commit matches no row.
`EfUnitOfWork` turns EF's conflict into `ConcurrencyConflictException`, and the API answers `409`
`concurrency.conflict`. Nothing retries it: re-applying a decision made against a state that no
longer exists is the lost update the version prevents.

A bulk update writes past the save pipeline: `ExecuteUpdate` puts no version in its `WHERE` clause,
so it overwrites whatever another caller committed since.
<!--#if (versionCounter)-->
Nor does it raise the counter, so a writer that loaded the row before it still matches its version
and overwrites the bulk update unseen: a lost update that no conflict reports.
<!--#endif-->
`VersionedBulkUpdateTests` refuses `ExecuteUpdate` and `ExecuteUpdateAsync` on a record whose
configuration calls `IsVersion()`, whatever the database, so a feature's code moves from one to
another unchanged; a table without a version keeps its bulk updates. It reads the record each call
names and the configurations that call `IsVersion()` themselves, so it misses a bulk update whose
target is a generic parameter left open, and a version set by an extension the configurations share.

A save that breaks a unique index is turned the same way into `UniquenessConflictException`, answered
`409` `uniqueness.conflict`. A store that has a message of its own for a given key (a name already
taken) catches the violation first and answers its own code; the central translation covers the rest.

A save replayed after a commit whose acknowledgement was lost meets its own rows: the execution
strategy retries a transient failure, and cannot tell a commit that never happened from one it did
not hear back from. An insert then answers `uniqueness.conflict`, and an update or a deletion
`concurrency.conflict`, although the write stands; a client that reads again after the `409` sees it.
This is a known limit, not a wanted behaviour: telling the two apart would take a row written by
every transaction and looked up on doubt, which a generic unit of work cannot afford for so rare a
case.
<!--#if (localAuth)-->
An operation that must know carries its own check, as the refresh-token rotation does with EF's
`verifySucceeded`. `LostCommitAcknowledgementTests` holds the limit, so a fix changes it and this
paragraph together.
<!--#else-->
An operation that must know carries its own check, through EF's `verifySucceeded`.
<!--#endif-->

When the caller sends `If-Match`, the use case compares it with the version it just loaded, and
answers `412` when they differ. [HTTP API](http-api.md#etag-and-if-match)
states the client's side. Lost updates are refused for every versioned feature whether or not the
client sends the header. A feature opts into the chain when it is generated, and the rich shape
always does, as [adding a feature](../guides/adding-a-feature.md#generate-it) says; a feature without
it writes last-wins. A conflict is refused rather than merged, which stays right until a client needs
changes merged, as when several people edit one document at once.
<!--#if (accounts)-->

Ownership is part of the read: a query names the owner in its predicate, so another user's row never
leaves the database and is answered exactly as a missing one. A command loads an owned aggregate by
its owner and its id together, through its repository's `GetAsync(ownerId, id, cancellationToken)`,
and answers the same `404` when nothing comes back; an aggregate the unit of work already holds is
handed back under the same predicate. `OwnedAggregateLoadTests` refuses a port that loads one owned
aggregate without the owner.
<!--#endif-->

## Text and time

A name search lowercases both sides and compares them with `LIKE`, so what it ignores beyond case is
the database's own collation.
<!--#if (nameSearch)-->
Before the comparison, `LikePattern.Contains` escapes the term's wildcards and the escape character
`\`, so they match literally; `DatabaseProvider.IsLikeWildcard` names this database's wildcards.
<!--#endif-->
<!--#if (nameSearch && sqlServer)-->
They are `%`, `_` and `[`, which SQL Server reads as the start of a character class.
<!--#endif-->
<!--#if (nameSearch && !sqlServer)-->
They are `%` and `_`; `[` stays as it is, since this database does not promise to read `\[` as a
literal `[`.
<!--#endif-->
<!--#if (postgreSql)-->
Compose initialises the cluster with `--locale=C`, so the database compares text byte for byte: a
unique index tells `a` from `A`, and an accent matters.
<!--#endif-->
<!--#if (sqlServer)-->
A column takes the database's default collation, usually case-insensitive and accent-sensitive
(`*_CI_AS`), so `LIKE` and a unique index on text treat `a` and `A` as one value.
<!--#endif-->
<!--#if (sqlite)-->
SQLite folds the case of ASCII letters only: a search for `é` does not find `É`.
`DateTimeOffset` columns are stored as binary integers, which keeps their order, at a resolution of
0.1 ms, coarser than a server database keeps.
The file has one writer at a time: the journal is in WAL mode, a second writer waits for the
connection's `Default Timeout`, and a save that still finds the file busy is retried.
<!--#endif-->
<!--#if (sqlite && files)-->
`ILeaderLease` and the owner's quota lock are semaphores of the process: they exclude every caller
of one process and nothing beyond it, which is all one file allows, so a second instance would run
the same job pass and could accept a file past the quota. The refusal to start outside
Development keeps a second instance out of reach.
<!--#endif-->
<!--#if (sqlite && !files)-->
`ILeaderLease` is a semaphore of the process: it excludes every caller of one process and nothing
beyond it, which is all one file allows, so a second instance would run the same job pass. The
refusal to start outside Development keeps a second instance out of reach.
<!--#endif-->

## Decisions

- [0001. The domain is not mapped by EF](../decisions/0001-the-domain-is-not-mapped-by-ef.md)
<!--#if (accounts)-->
- [0004. Ownership is in the query](../decisions/0004-ownership-is-in-the-query.md)
<!--#endif-->
