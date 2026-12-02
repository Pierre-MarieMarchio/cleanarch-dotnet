---
type: decision
title: 0002. Events after commit, without an outbox
description: Why domain events are published in process after the commit, at most once, with no outbox and no retry.
status: Accepted
---

# 0002. Events after commit, without an outbox

Status: Accepted

## Context

A domain event announces a fact so other parts of the system can react. Delivery can be made
reliable with an outbox: a table written in the same transaction, a relay that reads it, a consumer
that de-duplicates. That is a second persistence path to run and watch, for a process that publishes
and consumes in memory. Without one, a crash between the commit and the consumer loses the event.

## Decision

Events are collected before the save and published in process after the commit, at most once, with
no outbox and no retry. Each consumer runs in a dependency injection scope of its own, disposed after
it, so a consumer that throws, even halfway through a save, leaves nothing staged for the next one:
it is logged and skipped, and its siblings still run on contexts of their own. A fact no aggregate
carries is published by the use case or service that made it true, after its write commits, never
before.

The host decides what kind of scope a consumer gets, through `IChildScopeFactory`, and the consumer
runs as the caller of the scope that raised the event: one raised in a request reads that request,
and one raised in a job runs with no caller, as the job does. A host whose caller does not flow with
the call carries it over to the consumer's scope.

Under an explicit transaction, the commit that counts is that transaction's: the events of a save
inside it are held until it commits. A rollback drops them, even one that fails, since it abandons
the work and the scope goes on without it, and a failed savepoint leaves them held. A failed commit
hands them to the aggregate tracker, for the next save of the scope: that save writes nothing, the
save inside the transaction having accepted its changes, and publishes them, which is right when
only the commit's acknowledgement was lost and wrong when the commit truly failed, a known limit. A
retry of the whole transaction therefore starts over from a fresh scope, or from a change tracker
and aggregate trackers all emptied, and replays all the work, which raises its own events while
those handed back are dropped; emptying the change tracker alone leaves the aggregate trackers
serving the aggregates they hold. Publishing awaits every
consumer, so the business context refuses the synchronous `SaveChanges`, and a transaction holding
events refuses the synchronous `Commit`, rather than block a thread on them.

What makes this safe is the shape every consumer must have:

- **It re-derives its precondition** when it runs, so running twice is the same as running once, and
  never running leaves the system consistent but stale.
- **A sweep is the guarantee** for a fact whose loss would matter: a periodic pass under a lease
  ([background jobs](../features/background-jobs.md#leases)) that re-derives the same effect, so the
  event only makes it prompt.
- **Every event is consumed or listed** as unconsumed with its reason.
- **It reads whom it acts for from the event**, never from `ICurrentUser`: from a job no one is
  calling, and from a request the caller is whoever raised the event.

## Consequences

- A lost event costs an interval, never correctness, and there is no relay, outbox table or
  de-duplication store to operate.
- A consumer added without that shape turns the missing outbox from a cost into a bug. Reviewing a
  new consumer means finding its precondition and its sweep.
- `DomainEventTests` relates the events raised to the consumers registered, in both directions,
  and refuses a consumer whose constructor takes the caller, `ICurrentUser` or the current session
  where there is one, or what reaches it: `IServiceProvider` or `IServiceScopeFactory`, which would
  resolve it, or the mediator's `ISender` or `IMediator`, whose use case would read it.
- `DomainEventDispatcherTests` holds the isolation: a consumer whose save fails leaves the next one
  nothing to commit.
- A consumer does not see what another consumer of the same event staged: each one loads and saves
  what it needs.
<!--#if (anyFeature)-->
- Account deletion follows this shape: a consumer per feature and a leased sweep
  ([deleting an account](../features/accounts.md#deleting-an-account)).
<!--#endif-->
<!--#if (files)-->
- Files reclaims unreferenced bytes by a sweep; the deletion event only shortens the wait.
<!--#endif-->

[Domain events after the commit](../architecture/domain-and-results.md#domain-events-after-the-commit)
describes publication and the consumer contract.

## Revisit when

A consumer's effect cannot be re-derived by a sweep, such as a message to another system that must
leave exactly once, or the events are needed outside this process.
