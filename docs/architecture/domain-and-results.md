---
type: concept
title: Domain and results
description: How an aggregate enforces its rules, how a use case reports an expected failure as a value, and how a fact becomes a domain event.
---

# Domain and results

An aggregate enforces its own rules, a use case reports an expected failure as a value, and a fact
reaches the rest of the system as a domain event once it is true. This page is the mechanics every
rich feature uses.

## Aggregates

`AggregateRoot<TId>`, from `AppTemplate.Domain.Core`, is the consistency and transaction boundary.
An aggregate whose row carries audit columns and a version derives from `AuditableAggregateRoot<TId>`,
which holds those values and implements `IAuditable` and `IVersioned` explicitly: the store writes
them, and application code holding the aggregate cannot.

Only a root gets a repository, and the entities inside it are reached through the root. A repository
loads the complete aggregate, because an invariant can only be checked against everything the root
owns. That makes the size of an aggregate a bound on the cost of every command, so a collection
inside one carries a cap. The version lives on the root only: a concurrent edit to anything inside
is a conflict on the root.

Time is a parameter, not an ambient dependency: a factory or a behaviour takes `now` with its data,
so the aggregate is reproducible in a test without freezing a clock. `DomainModelTests` holds the
rest of the shape: roots are sealed, entities expose no settable state, value objects and events are
immutable.

A behaviour is an instance method of the aggregate it changes. A transition that a retry or a
reaction can ask for again says whether it changed the state: on a state already reached it answers
`false`, and its caller raises nothing and saves nothing. Acting on several aggregates is
orchestration, done by the use case or the consumer that read them, through
`ApplyThenSaveIfChangedAsync` in `src/Application/AT.Application.Core/Common/Ports/UnitOfWorkExtensions.cs`:
it applies the transition to each aggregate and saves once when any changed. Neither a static method
over a collection nor an extension method holds a rule, so a public static method of an entity only
builds that entity; `DomainModelTests` holds that.
<!--#if (reminders)-->

`Reminder` has both kinds of transition. `Cancel` answers a caller's request and refuses a reminder
that already fired or failed. `CancelIfPending` answers a reaction: it cancels a pending reminder and
answers `true`, and leaves any other as it is and answers `false`, so the consumers that cancel the
reminders of a completed or removed item commit only when one changed.
<!--#endif-->
<!--#if (todoLists || tagging)-->

<!--#if (todoLists)-->
`TodoList` is the worked case. Item titles are unique within a list and a list holds at most
`TodoList.MaxItems` items, so the repository loads every item and tag with the list, and no route
reaches an item without naming its list. `TodoItem.Complete` and `TodoItem.Reopen` answer whether
they changed the item, and the list raises its completion or reopening event only when they did.
<!--#endif-->
<!--#if (tagging)-->
A tag set belongs to its aggregate: the aggregate chooses the cap and owns the set, while the rules
every tagged aggregate shares, held once, sit in `TagSet` in `Common/Tagging/`.
<!--#endif-->
<!--#endif-->

## Domain events after the commit

A root raises an event with `RaiseDomainEvent`, and the event waits on the aggregate. The dispatch
interceptor collects the events of the aggregates staged on the context being saved as the save
begins, publishes them once that save has committed, and hands them back if the save fails. Inside
an explicit transaction, it holds them until that transaction commits, drops them if it rolls back,
even when the rollback itself fails, and hands them back if its commit fails; a savepoint that fails
leaves them held for the commit or the rollback that follows. An event is therefore never observed
for a transaction that rolled back: a rollback abandons the work, and what comes next in the scope
does not carry its events. A transaction that is only disposed, as `await using` does when a
statement after a save throws, rolls back without an event an interceptor sees, and the events that
save held are never published either.

What is handed back goes to the aggregate tracker, which gives it to the next save of the scope.
After a failed save, the changes are still staged: that next save writes them and publishes the
events once, and a save that replays the operation on the aggregate still tracked raises the event a
second time beside the one handed back, so both are published. After a failed commit, the save
inside the transaction has already accepted its changes: the next save of the scope writes nothing
and still publishes the events handed back. That is right when the commit happened and only its
acknowledgement was lost, and wrong when it truly failed; the interceptor cannot tell the two apart,
a known limit. A retry of a failed commit therefore never saves again in the same scope: a retry
starts over from a fresh scope and replays all the work, so the events handed back go with the old
scope and the replay raises its own. Emptying the change tracker alone is not enough: the aggregate
trackers keep serving the aggregates they hold, whose rows the context no longer tracks, and the
replay writes nothing. Emptying it together with every aggregate tracker (`IAggregateFlusher.Clear`)
is a fresh start too, and drops the events handed back.

Publishing is awaited, so the business context refuses the synchronous `SaveChanges()`, and a
transaction holding events refuses the synchronous `Commit()`.

A fact no aggregate carries, such as an operation's own outcome, is published through
`IDomainEventPublisher` by the use case that made it true, after its own commit.

Consumers run in process, after the commit and outside its transaction, each in a scope of its own
with its own context, so a consumer that saves commits a transaction of its own and one that fails
leaves nothing staged for the next. A consumer implements `IDomainEventConsumer<TEvent>` in its
feature's `Services/Consumers` folder, which registers it beside the event's other consumers
([registration by convention](layers-and-projects.md#registration-by-convention)); one that throws is
logged and skipped, so delivery is at most once. Every consumer therefore re-derives its precondition when it runs and is idempotent by
shape, and a sweep, not a retry, is the guarantee behind a fact that must not be lost. It reads whom
it acts for from the event, never from `ICurrentUser`, since a job has no caller and a request's
caller is whoever raised the event. `DomainEventTests` fails when an event is neither consumed nor
listed with the reason it is not, and when a consumer's constructor takes the caller, `ICurrentUser` or
the current session where there is one, or what reaches it: `IServiceProvider`,
`IServiceScopeFactory`, or the mediator's `ISender` or `IMediator`, whose use case reads it.
[Reaching another feature](../guides/reaching-another-feature.md#a-domain-event) shows how to raise
one, consume it and test both.

## Result for expected failures, exceptions for bugs

An expected outcome is a value; only a bug is an exception.

| Situation | Mechanism | Answer |
|---|---|---|
| Not found, conflict, validation failure, not authenticated | `Result` or `Result<T>` carrying an `Error` | the status of its `ErrorType`, with its `code` |
| An invariant the use case expects the aggregate may refuse | the call wrapped in `DomainGuard.Try` | `409` `domain.invariantViolated` |
| An invariant violated where nothing expected it | `DomainException`, uncaught | `409` `domain.invariantViolated` with a fixed message |
| A lost update at commit | `ConcurrencyConflictException` | `409` `concurrency.conflict` |
| A save that breaks a unique index nobody translated | `UniquenessConflictException` | `409` `uniqueness.conflict` |
| A programming error, an infrastructure failure | any other exception | `500` with a `traceId` and no detail |

"Not found" is one of two normal answers to a lookup. As a `Result` it is visible in the use case's
signature; thrown, it would surface as an unhandled fault and leak a message to the client.

An `Error` carries a stable dotted `Code`, a message and an `ErrorType`. Each feature declares its
codes in one `…Errors` class, so a situation never acquires two codes, and a code no feature owns
lives in `CommonErrors`. `ErrorStatuses` is the one place a type becomes an HTTP status, so a situation
answers the same status on every endpoint; the codes themselves are tabled in
[the API reference](../reference/api.md#error-codes).

A use case catches only what its caller could not have avoided. The validator is the first line, so
a `DomainException` for something the validator already refused means the two disagree: a bug to
surface, not an outcome to map.

## Use cases are messages

A use case is a message and its handler: a sealed `<UseCase>Command` or `<UseCase>Query` record and
the sealed class that handles it, in one file, with the message's validator beside it. A host sends
the message through `ISender`; each host's generated mediator dispatches it, and the build stops when
a message has no handler or two. `MessageRoutingTests` holds that each message has one handler and is
sent by a host or a job, `ValidatorTargetTests` that each validator is run by the pipeline or by the
service that takes it, and `BannedPackageTests` refuses MediatR in every project.

Every message crosses the same pipeline, which `AddUseCasePipeline` registers once, in this order:

| Behaviour | Does |
|---|---|
| `TracingBehaviour` | opens an activity named after the message on `UseCaseInstruments` and records `apptemplate.use_cases.duration`, tagged by use case and outcome |
| `LoggingBehaviour` | logs a failed use case with its error code, never its message |
| `ValidationBehaviour` | runs the message's validators and answers `request.validationFailed` without reaching the handler |

The validation behaviour answers a failure of the handler's own `Result` type through
`IFailable<TSelf>`, so a handler starts from a message its validators accepted. Logging inside the
handler is `ILogger`, and the transaction boundary is `IUnitOfWork`.
[Adding a pipeline behaviour](../guides/adding-a-pipeline-behaviour.md) says how to add one.

A command handler reads the caller, loads or creates, changes the aggregate, commits and maps:

```csharp
public sealed record CreateWidgetCommand(string Name) : ICommand<Result<Versioned<WidgetDto>>>;

public sealed class CreateWidgetCommandHandler(
    IWidgetRepository repository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock) : ICommandHandler<CreateWidgetCommand, Result<Versioned<WidgetDto>>>
{
    public async ValueTask<Result<Versioned<WidgetDto>>> Handle(
        CreateWidgetCommand command,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        if (userId.IsFailure)
        {
            return userId.To<Versioned<WidgetDto>>();
        }

        var widget = Widget.Create(userId.Value, command.Name, clock.GetUtcNow());
        repository.Add(widget);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return WidgetDtoMapping.Detail(widget);
    }
}
```

Reads and writes go through different ports: a repository loads aggregates to change them, and a
queries port projects rows straight onto DTOs, since a list view needs no invariant enforced.

## Decisions

- [0002. Events after commit without an outbox](../decisions/0002-events-after-commit-without-an-outbox.md)
- [0003. Use cases are Mediator messages, and ports are explicit](../decisions/0003-use-cases-are-mediator-messages-and-ports-are-explicit.md)
