---
type: concept
title: Shared mechanisms
description: The mechanisms a feature composes without writing them, such as the cache, the outbound HTTP budget, the clock and the current caller.
---

# Shared mechanisms

A feature composes these mechanisms without writing them: a cache, an outbound HTTP budget, a clock,
and the answer to who is calling. Each is installed once, by the host or a module, and none can be
switched off.

## Cache

`ICacheStore` caches a value a use case asks for, under a key the caller chooses and for a lifetime
the caller states:

```csharp
var summary = await cache.GetOrCreateAsync(
    $"widget-summary:{ownerId}",
    token => queries.SummariseForOwnerAsync(ownerId, token),
    TimeSpan.FromMinutes(1),
    cancellationToken);
```

`AddCacheStore()` backs it with `HybridCache`, in process. A deployment that wants a shared second
level registers an `IDistributedCache` beside that call, and no caller changes. There is no
configuration section: a lifetime is a decision about one answer, not about a deployment.

Only an answer whose staleness is harmless is cached. Nothing that decides an authorisation, enforces
a bound, becomes an `ETag` or tells something else what to delete goes through the cache: a cached
bound is multiplied by the number of processes holding a copy. An entry may vanish before its
lifetime ends, so a caller is correct when it does; the port promises to be faster, never to
remember. A key names the owner of what it holds.
<!--#if (tagging)-->

The tags an owner has already used are cached this way, under the key and for the one-minute
lifetime `UsedTagsCache` decides: a suggestion a minute out of date costs a tag typed in full. A use
case that adds, removes or replaces an owner's tags drops the entry; one that deletes what carries
tags leaves it to expire.
<!--#endif-->

Responses are not cached. Every read is a caller's own behind default-deny authorisation, so a cache
keyed on the request could serve one caller's data to another; the HTTP layer offers revalidation
instead ([caching headers](http-api.md#caching-headers)).

## Outbound HTTP

`AddOutboundHttp()` installs one resilience policy on `IHttpClientFactory`'s defaults, so every client
any module registers inherits it in every host:

| | Value |
|---|---|
| Timeout per attempt | 10 s |
| Timeout for the whole call, retries included | 30 s |
| Retries | up to 3, exponential with jitter, on `GET`, `HEAD`, `OPTIONS` and `TRACE` only |
| Circuit breaker, concurrency limit | the standard resilience handler's defaults |

The values are not configuration. The 30 s total is bound to the five minutes of
`RequestTimeouts:Default`: an outbound call runs inside an inbound request, so the enclosing budget
must be the longer one. If either number moves, re-read both.

Retries are an allow-list of the safe verbs. `PUT` and `DELETE` are idempotent by specification, but
that promise belongs to the server at the other end, and a default applies to servers nobody here
controls. Relax it for one client whose server you know; never widen the default.

Polly is pinned in `Directory.Packages.props` above the version the resilience package asks for:
from 8.5.1 it validates strategy options one at a time. Earlier versions let two clients whose
pipelines are built at the same moment race on `RangeAttribute`'s first conversion
([Polly#2412](https://github.com/App-vNext/Polly/issues/2412),
[dotnet/runtime#1143](https://github.com/dotnet/runtime/issues/1143)), and the factory keeps the
exception, leaving one client broken until the process restarts.
`PipelinesBuiltAtOnce_ValidateTheirOptionsOneAtATime` holds the pin.

Two rules close the escapes: `NoType_ConstructsItsOwnHttpClient`, since a client built with `new`
never meets the factory, and `EveryHost_InstallsTheOutboundPolicy`. The Postmark transport of the
email module is a client of this budget.
<!--#if (localAuth)-->
So is the directory that fetches an external provider's signing keys.
<!--#endif-->
<!--#if (externalAuth)-->
So is the backchannel that reads the identity provider's metadata and keys.
<!--#endif-->
<!--#if (files)-->
The object store's SDK and the malware scanner's socket are out of the factory's reach and state
their own budgets. The object store keeps the numbers above for every call but a write, whose body
may reach 30 MiB: a write goes through a client with no attempt timeout of its own and is bounded by
10 s plus one second per MiB it declares, so a retry resends the body only while that budget lasts
(`BucketBudgetTests`).
<!--#endif-->

## The clock

`TimeProvider.GetUtcNow()` is the one clock, and no code under `src/` reads `DateTime.UtcNow` or
`DateTimeOffset.UtcNow`: `ClockUsageTests` holds it. The BCL's `TimeProvider` is the clock rather than a
port of this project because it is the standard abstraction, `FakeTimeProvider` is its official test
double, and the timers (`PeriodicTimer`) take it too, so a test moves a job's interval without waiting.
It is registered once, reads UTC, and every stored instant is UTC: a column mixing local and UTC
values makes every comparison silently wrong. A use case reads the clock and passes `now` to the
aggregate, which never reads time itself.

An instant a client sends is the same instant with another offset, and it reaches storage in UTC:
PostgreSQL's `timestamptz` refuses a `DateTimeOffset` whose offset is not zero, and the other
providers would store a column mixing offsets. An aggregate that takes such an instant keeps it
through `ToUniversalTime()` (`Reminder.DueAt`), a service over a store does it where it receives the
instant (an access key's expiry), and a query does it where it parses a filter or decodes a cursor
key. The instant is never altered, only its offset, and a response always carries it in UTC.

In tests, the in-memory module replaces it with a `FakeTimeProvider`, which moves only when told to.

## Current user and audit actor

Two ports answer two different questions. The host answers who is calling; the persistence
mechanisms in `AppTemplate.Infrastructure.Core` answer whom the stamps name, from it.

| Port | Question | In a request | In a background job |
|---|---|---|---|
| `ICurrentUser` | who is calling? | the authenticated principal, or no one | `NoCallerCurrentUser`, which throws when asked |
| `IAuditActor` | whom do the audit columns name? | the caller | nobody: the stamps are null |

A use case that needs an owner calls `RequireUserId()`, which answers `auth.required` when the request
is anonymous. A background pass has no request at all, so pretending its caller were merely
anonymous would let a use case that needs an owner proceed as though one existed; the background
`ICurrentUser` throws instead. The audit actor can answer, nobody, so a write from a job is stamped
with no author rather than failing.

`AddSavingInterceptors` registers `CurrentUserAuditActor`, which names whoever `ICurrentUser` names;
`BackgroundAuditActor` names nobody, since a background `ICurrentUser` throws rather than answer.
A job opens each pass with `CreateBackgroundScope()`, which marks the scope so both ports answer the
background way: the API picks the actor by that mark. `EveryBackgroundService_OpensItsScopeAsABackgroundScope`
holds it. A process with no requests at all composes `AddNoCallerIdentity()` from
`AppTemplate.Presentation.Core` and `AddBackgroundAuditActor()` from `AppTemplate.Infrastructure.Core`.

A domain event consumer runs in a scope of its own, opened through `IChildScopeFactory`, which runs
as the caller of the scope that raised the event: a request's consumer reads that request, which
flows with the call, and a job's consumer runs with no caller, as the job does. A host whose caller
does not flow with the call composes a factory that carries it over to the consumer's scope.
<!--#if (api)-->
The API, whose scopes are of either kind, composes a factory that carries the background mark over;
`ApiChildScopeFactoryTests` holds both cases.
<!--#endif-->
<!--#if (canAddFeature)-->

## Pagination

A list query pages through `ToPageAsync`, in
`src/Infrastructure/AT.Infrastructure.Persistence/Common/Queries/Pages.cs`. Offset paging counts the
matches and skips to the page. Keyset paging resumes after the cursor, reads one row more than the
page to learn whether another follows, and mints the next cursor from the last row served.

The feature writes only its sort table, a `SortTable` in `Access/Queries/<Feature>SortMap.cs`. For
each sortable field it gives the column to order by and, for a keyset field, the comparison that
resumes after a cursor in each direction, written in LINQ in a method of its own: the table's
initializer then holds no condition, which S3776 would count against the property whatever the
number of fields. Building that comparison from the column
would take rewriting expression trees, which costs more to read than the few lines it saves. The
table closes every order with `Id` in the last term's direction and refuses a field it does not hold.
`PagesTests` holds the paging, `SortTableTests` the table, and each feature's `…SortMapTests` the SQL
its own table produces.
<!--#endif-->
