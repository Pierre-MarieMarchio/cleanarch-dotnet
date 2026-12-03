---
type: feature
title: Reminders
description: How this project reminds a caller of a to-do item by mail at a chosen moment, and what it does when the mail cannot be sent.
---

# Reminders

How this project reminds a caller of a to-do item at a chosen moment, by mail, and what it does when
the mail cannot be sent. Reminders is the example of a flat aggregate that a timer drives.

## What you get

A signed-in caller schedules a reminder for one of their to-do items, lists an item's reminders,
reads one, reschedules a pending one and cancels one. When the reminder falls due, this project mails the owner
once. A reminder belongs to its creator: another caller's reminder answers `404` `reminder.notFound`
exactly as a missing one does ([ADR 0004](../decisions/0004-ownership-is-in-the-query.md)). Once an
account is deleted, its reminders are deleted too, as [deleting an account](accounts.md#deleting-an-account) says.

A reminder's `status` is one of four values, and a client must handle all four:

| `status` | Meaning |
|---|---|
| `pending` | waiting for its due date or its next attempt; the only status that can be rescheduled |
| `fired` | the mail was sent; terminal, and it can no longer be cancelled |
| `cancelled` | the owner cancelled it, the item was completed or removed, its list was deleted, or the owner's account is gone |
| `failed` | every allowed attempt to send the mail failed; terminal, and it can no longer be cancelled |

## How it works

`Reminder` is an aggregate of its own, apart from [to-do lists](todo-lists.md): it names an item by
the ids of its list and of the item, and asks `ITodoItemQueries`, a port TodoLists implements, whether
that item exists, belongs to the caller and is completed. `AddReminders()` therefore needs
`AddTodoLists()` in the same host ([modules and boundaries](../architecture/modules-and-boundaries.md)).
The rows live in the `reminders` schema, in the `Reminders` table.

Scheduling an item that is missing or another caller's answers `404` `reminder.targetNotFound`, an
item already completed answers `409` `reminder.targetCompleted`, and a due date that is not in the
future answers `409` `domain.invariantViolated`. The use case reads whether the item exists for the
caller and whether it is completed in one query through `ITodoItemQueries`. The due date is stored in UTC.
An item holds at most ten pending reminders, `Reminder.MaxPendingPerItem`: past it, scheduling answers
`409` `reminder.limitReached` until one fires, fails or is cancelled. The use case counts them through
`IReminderQueries` before it schedules, and reads that count without a lock: schedules racing on the
same item each pass it, so as many as run in parallel, less one, can land over the limit.
Rescheduling clears the failed attempts the reminder had counted.

Four consumers keep the state true without a call from the caller. When a to-do item is completed,
`CancelRemindersOnTodoItemCompletedConsumer` reads the item again and, only if it is still
completed, cancels the pending reminders the event's owner holds on it: an item reopened before the
consumer runs keeps them. When an item is removed,
`CancelRemindersOnTodoItemRemovedConsumer` cancels the owner's pending reminders on it, and when a
list is deleted, `CancelRemindersOnTodoListDeletedConsumer` does the same for every item the list
held, read by the item ids the event carries. When an account is deleted,
`DeleteRemindersOnAccountDeletedConsumer` removes the owner's reminders. A consumer that does not run
leaves a reminder pending until it falls due: the pass then finds its item completed or gone and
cancels it. Two short races remain, as no lock spans the two features: an item reopened just after
the completion consumer read it still loses its pending reminders, and a reminder scheduled while
its item is being completed stays pending until the pass finds the item completed and cancels it.

An MCP server, when this project holds one, offers two tools in its `Features/Reminders/Tools` folder:
`list_reminders`, which needs the `read` scope of the caller's credential, and `schedule_reminder`, which
needs `write`. Rescheduling and cancelling are not offered as tools.

### The pass that sends them

`FireDueReminders` is the pass. The host that runs the jobs runs it on a timer: `ReminderJobsExtensions`,
in that host's `Features/Reminders/Jobs` folder, registers it, as [background jobs](background-jobs.md)
describes for every job and says which host that is.
It holds the lease `apptemplate.reminders.fire-due`, so only one instance runs a pass at a time, and
each pass takes at most 200 pending reminders whose due date and whose next attempt have come, the
oldest first. For each one:

1. If the item no longer exists or is completed, the reminder is cancelled.
2. If its owner has no account, or an account that holds no address, the reminder is cancelled and
   a warning says which.
3. Otherwise `IReminderNotifier` sends the mail. On success the reminder becomes `fired` and raises
   `ReminderFiredDomainEvent`.
4. If sending fails, the reminder counts the failure and is not tried again before a delay that
   starts at one minute, doubles on each failure and stops growing at one hour
   (`src/Domain/AT.Domain.Core/Common/Retries/RetryBackoff.cs`). It stays `pending` until its tenth
   failed attempt, `Reminder.MaxAttempts`, some four hours after the first: it then becomes `failed`,
   leaves the passes for good, and a warning naming it is logged.

Once `IReminderNotifier` has answered, the outcome of the attempt is committed even when the host is
stopping: a stop between the send and its record does not send the mail again. A send the stop
interrupts in flight is not recorded, since the relay may or may not have taken the mail, and the next
pass sends it again.

A reminder changed by someone else while a pass fires it ends the pass, and the next one reads it
afresh. `ReminderFiredDomainEvent` has no consumer, and `DomainEventTests` records it as deliberately
unconsumed.

The address comes from `IUserAccountDirectory.FindContactAsync`, which the module that holds the
accounts answers, whichever host runs the pass:
<!--#if (localAuth)-->
the recipient is the owner's local account, and its address is the account's email.
<!--#endif-->
<!--#if (externalAuth)-->
the recipient is the owner's mapped identity, and its address is the email the identity provider
gave; an owner whose provider gave none has nobody to notify.
<!--#endif-->
The mail itself is `EmailReminderNotifier`, in `src/Infrastructure/AT.Infrastructure.Email/Features/Reminders`,
over the transport [email](email.md) describes. It names the item in its subject and its body, with
the time it was due, and greets its reader without a name: an address is no name, and a local
account has none. The pass reads the item's title with its completion, in the one query
`ITodoItemQueries.GetSummariesAsync` makes for the whole batch, each item asked for with the owner of
its reminder: an item no longer in that owner's lists is missing, and its title never reaches another
account's mail (`TodoListOwnerQueryTests`). A job serves no request, so the mail
is written in the language the owner's account keeps, that of its latest request, and in
`Localization:DefaultCulture` for an account that keeps none. `EmailReminderNotifierTests` holds
what the mail says and its language.

### The purge of settled reminders

A reminder that has fired, been cancelled or failed is settled: no pass reads it again, and the
caller still reads it by id and in its item's list. `PurgeSettledReminders`, a task of the
maintenance job, deletes a settled reminder once its due date is `Reminders:RetentionInDays` behind
(30 days by default), in batches of `Reminders:PurgeBatchSize` rows. The retention counts from the
due date, not from the day the reminder settled: a reminder that failed its last attempt days after
it fell due is kept that much less after it settled.
`Jobs:Maintenance:PurgeSettledRemindersEnabled` switches it off, and the
[configuration reference](../reference/configuration.md#reminders) holds the bounds. A pending
reminder is never purged, however long ago it fell due. Once purged, a reminder answers `404`
`reminder.notFound` and leaves its item's list. Each batch deletes one settled status after
the other, the oldest due date first, so every statement reads a range of the `(State, DueAt)` index
the pass already uses, rather than sorting every settled reminder. `ISettledReminderStore`, in
`Features/Reminders/Ports/SettledReminderStore`, is the port, and `SettledReminderStore`, in the
persistence module's `Features/Reminders/Access/Stores`, deletes with `ExecuteDeleteAsync`.
`PurgeSettledRemindersTests`, among the integration tests, holds the retention, the batch bound and
the pending reminder kept.

An owner's reminders are read through the `(OwnerId, DueAt)` index: the deletion of an account and
the sweep of the data deleted accounts leave behind find them without scanning the table.

## Use it

<!--#if (api)-->
The API serves Reminders for a signed-in caller, under the item for listing and scheduling, and under
`/api/v1/reminders` for a change. The [API reference](../reference/api.md#reminders) lists the routes.

| Request | Answers |
|---|---|
| `GET /api/v1/todo-lists/{todoListId}/items/{todoItemId}/reminders` | `200`, the caller's reminders for the item, cancelled ones included; an unknown or foreign item answers an empty list, not `404`, since a reminder outlives its item |
| `POST /api/v1/todo-lists/{todoListId}/items/{todoItemId}/reminders` | `201`, its `Location` naming the reminder; `404` `reminder.targetNotFound`; `409` `reminder.targetCompleted` for a completed item; `409` for a due date in the past; `409` `reminder.limitReached` past ten pending reminders on the item; `Idempotency-Key` accepted |
| `GET /api/v1/reminders/{reminderId}` | `200` with the reminder and its `ETag`; `304` to a matching `If-None-Match`; `404` `reminder.notFound` |
| `PUT /api/v1/reminders/{reminderId}` | `200`; `404`; `409` when the reminder is no longer pending; `412`; `428` |
| `DELETE /api/v1/reminders/{reminderId}` | `204`: it cancels, and the reminder stays, `cancelled`, readable by id and in the item's list until the purge of settled reminders; `404`; `409` when the reminder has fired or failed; `412`; `428` |

```bash
API=http://localhost:8080    # http://localhost:5187 on the host

curl -X POST "$API"/api/v1/todo-lists/$LIST_ID/items/$ITEM_ID/reminders \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -H "Idempotency-Key: $(uuidgen)" -d '{"dueAt": "2030-01-01T09:00:00Z"}'
```

A client shows a `409` as the reminder's own state, not as a failure to retry. `If-Match` follows
[the HTTP API](../architecture/http-api.md#etag-and-if-match).

<!--#endif-->
<!--#if (!api)-->
No HTTP route serves Reminders in this project: a host that holds the application layer sends its use cases for the caller it names.

<!--#endif-->
## Configure

| Setting | Effect |
|---|---|
| [`Jobs:Reminders`](../reference/configuration.md#jobsreminders) | the pass's interval, one minute by default, and its switch |
| [`Email`](../reference/configuration.md#mail) | the transport of the mail and its settings |
| [`Localization:DefaultCulture`](../reference/configuration.md#localization) | the language of the mail to an account that keeps none |

With `Jobs:Reminders:Enabled` off, or `Jobs:Enabled` off, no reminder is ever sent: they stay `pending`.

## Tests

The aggregate is tested in `tests/Domain/AT.Domain.UnitTests/Features/Reminders`, each use case, the
consumers and the pass, with its failure, retry and conflict cases, in
`tests/Application/AT.Application.UnitTests/Features/Reminders`, and the mapping between aggregate and
rows in `tests/Infrastructure/AT.Infrastructure.Persistence.UnitTests/Features/Reminders`.
The registration of the pass and its settings are tested in the test project of the host that runs the
jobs, under `Features/Reminders/Jobs`, and the contact each account directory answers in the test
project of the module that holds the accounts.
<!--#if (api)-->
`tests/Integration/AT.Api.IntegrationTests/Reminders` runs the routes and a whole pass against a
database: the lifecycle, another caller's reminder and the pass that fires what is due.
<!--#endif-->
An MCP server's own tests for these tools are in its test project, under `Features/Reminders/Tools`.

## Decisions

- [ADR 0002: events after commit, without an outbox](../decisions/0002-events-after-commit-without-an-outbox.md)
- [ADR 0004: ownership is in the query](../decisions/0004-ownership-is-in-the-query.md)
