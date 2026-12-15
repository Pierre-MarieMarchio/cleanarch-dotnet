---
type: feature
title: Accounts
description: How an account lives in this project, from its creation to its deletion.
---

# Accounts

How an account lives in this project, from its creation to its deletion. How a caller signs in is
in [Authentication](authentication.md); every route named here is in the
[API reference](../reference/api.md).

<!--#if (localAuth)-->
## Registration and email confirmation

The email address is an account's only identifier: there is no user name, and Identity's
`UserName` is kept equal to the address. A unique index on the normalised address holds it.

An account exists only once its address proves a code mailed to it. `POST /api/v1/auth/register`
takes `email` and `password`, creates no account, and always answers `202`
`{"status":"pending","registrationId":"…"}`. The registration waits, holding the password's hash and
the request's language, until `POST /api/v1/auth/register/verify` brings back its `registrationId`
with the eight-digit code mailed to the address. The account is then created with its address
confirmed and the password of that registration, every other registration of the address ends, and
the answer is that of `login`. A code proves the address for the registration it was mailed for
only: the code of one registration verifies no other, even for the same address.
`POST /api/v1/auth/register/resend` takes the `registrationId`, mails a fresh code that replaces the
previous one, in the language the registration holds rather than the resend's, and always answers
`202`. The mail carries the code and no link, so the client that
registered keeps the `registrationId` and asks for the code on its own page. `confirm-email` and
`resend-confirmation-email` answer `410` `auth.emailConfirmation.retired` and do nothing.

The address learns by mail what happened: a code for a free address, a notice with sign-in and reset
hints for one an account holds. Every refusal of `register/verify` is the one `400`
`auth.registration.invalid`, whatever the reason: a wrong, expired or spent code, an unknown
registration, or a registration for an address already held, which no code verifies. Only the holder
of the mailbox reaches `409` `auth.registration.alreadyRegistered`, when an account took the address
after the code was mailed; the notice goes to the address. A proven code whose new account may not
sign in at once, locked out in between, answers `403` `auth.registration.signInRequired` rather
than the `400`: the account exists and the code is spent, so asking for it again would lead nowhere,
and `login` is the next step. A `400` from `register` only ever
concerns the submitted values (address format, password policy), never whether the address is taken.

The `Registration` section of the [configuration](../reference/configuration.md) bounds each
registration: by default a code is accepted for fifteen minutes and five tries, a registration lives
an hour from its start, resends included, and is resent three times at most. A try is spent before
the code is compared, in one conditional update, so guesses sent together spend no more tries than a
code allows. One address is mailed at most five codes an hour and twenty a day, across every
registration and every client. Past that budget a registration answers as usual and nothing is
mailed, so whoever spends an address's budget delays its holder's registration for a day at most.
Each registration or resend held back that way records a `RegistrationCodeWithheld` security event,
the answer unchanged; like every event it names no address, only the account that holds the address
if there is one ([the security log](#the-security-log)).
The stored registration keeps a hash of its identifier's secret and of its code, never either one.
`PendingRegistrationsServiceTests` holds each limit, and `RegistrationFlowTests` the flow over HTTP.

Every anonymous route follows one rule: its answer never tells whether an address has an account
here, since that answer is the first step of credential stuffing and of targeted phishing.
Registration and an address change answer alike for every well-formed request, and the mail tells
the address's holder, the only person entitled to know. A registration for an address already held
takes the same shape and does the same work, a password-key derivation included, and stores no
password; the identifier is random, so every answer has the same shape and length. A refused sign-in
answers one error whatever the reason, down to the message, and spends one password-key derivation
whatever the reason too: an unknown address, a locked or unconfirmed account and one without a
password, created by an external provider, each derive a decoy key where Identity would derive none
(`AccountsServiceTests`). Reset answers identically whether the address exists, and as fast:
registration, its resend and reset write their mail in the request but send it after the answer, so
the relay's round trip never reaches the response
([Email](email.md#account-mails-leave-after-the-answer)). A process that stops abruptly loses the
mails still queued; `register/resend` and `forgot-password` are how a caller gets one again. The
`400`s about the submitted values are judged before the address is looked up, so their order reveals
nothing either, and the anonymous routes are rate-limited per client address, so the uniform answers
are slow to probe. A client therefore cannot say "that address is taken" inline. `RegisterTests`,
`VerifyRegistrationTests` and `RegistrationFlowTests` hold registration; `LoginUniformityTests` and
`LoginTests` assert every refusal against a literal and against each other, so a change that moves
them all and one that splits them both fail. The rule protects nothing once the product makes
addresses public anyway.

An account whose address is not confirmed cannot be confirmed: no route does it. Such an account
signs in no more than an unknown address, a password reset ignores it, and a verified registration
or an [external sign-in](authentication.md#signing-in-with-google-microsoft-or-apple) at its address
replaces it, the replaced account recorded and announced as a deleted one. The maintenance purge
deletes those accounts whatever their age, the same rule for one holding an external sign-in, which
signs in by no method either, and the dead registrations a day after their last code
([Background jobs](background-jobs.md)).

An account keeps a language: that of the request that registered it, then of each sign-in, as
`ICurrentLanguage` reads it ([Email](email.md#templates-and-languages)). A mail written outside a
request has no request to read it from, and `IUserAccountDirectory` hands this language with the
address. `ConfirmedAccountEnrolmentTests` and `SessionTokensServiceCommitTests` hold both writes.

## Password reset and email change

| Action | Route | What it takes | What it ends |
|---|---|---|---|
| Ask for a reset | `POST /api/v1/auth/forgot-password` | the address; `204` whether or not it exists | nothing |
| Reset | `POST /api/v1/auth/reset-password` | address, token, new password | every session |
| Change the password | `POST /api/v1/auth/change-password` | current and new password | every other session |
| Ask to change the address | `POST /api/v1/auth/change-email` | new address; [re-authenticates](authentication.md#re-authentication) | nothing |
| Confirm the new address | `POST /api/v1/auth/confirm-email-change` | new address, token; authenticated; mails the previous address a notice | every session |

Each mailed token has its own provider and lifespan: one hour for a reset
(`PasswordReset:TokenLifespan`) and for an address change (`EmailChange:TokenLifespan`), so one
purpose's token never opens another. An address change naming an address another account holds
answers `204` as well, and mails that address a notice instead of a link.

Confirming the change mails the previous address a notice: the account's address changed, when, in
UTC, and that a holder who did not make the change contacts the service's support, since a password
reset now goes to the new address. A notice that fails to send is logged, and the change stands.
`ConfirmEmailChangeTests` holds it.

## The pages the mailed links open

Two mails carry a link to a page, which reads it and posts it back to the API; the registration mail
carries a code instead, which the page that registered asks for. Whatever serves those pages
implements this contract:

- the link is the configured URL followed by `#email=<address>&token=<token>`, both values
  percent-encoded;
- the page reads the fragment with `URLSearchParams` over `location.hash` and drops it from the
  address bar; a fragment never reaches a server, so the token stays out of access logs and
  `Referer` headers;
- the page posts JSON, never a GET with a query string.

| Setting | Default route | The page then posts |
|---|---|---|
| `PasswordReset:ResetPasswordUrl` | `/reset-password` | `{ "email", "token", "newPassword" }` to `/api/v1/auth/reset-password`, anonymously, after asking for the new password; `204`, or `400` `auth.resetPassword.invalid` or a password-policy refusal |
| `EmailChange:ConfirmEmailChangeUrl` | `/confirm-email-change` | `{ "newEmail", "token" }` to `/api/v1/auth/confirm-email-change`, the fragment's `email` being the new address; authenticated, so the page signs its holder in first; `204`, or `400` `auth.changeEmail.invalid` |

The two settings are required, absolute and without a fragment, and must be reachable from a
browser. Their defaults name the API's own origin (`http://localhost:5187` in
`appsettings.Development.json`, `http://localhost:8080` under Compose through `RESET_PASSWORD_URL`
and `CONFIRM_EMAIL_CHANGE_URL`), where no page answers: the links stay there until a front end has
the two pages. Then point the two settings at that front end's origin. Route names are free: the
settings take any absolute page URL.

The page that registers needs no setting. It posts `{ "email", "password" }` to
`/api/v1/auth/register`, keeps the `registrationId` of the `202`, then asks for the mailed code and
posts `{ "registrationId", "code" }` to `/api/v1/auth/register/verify`, anonymously; `200` signs the
account in as `login` does, `400` `auth.registration.invalid` asks for the code again or for a new
one through `/api/v1/auth/register/resend`.

<!--#if (anyWeb)-->
For a web app of this project, the steps are in
[Web front end](web-frontend.md#the-pages-the-mailed-links-open).

<!--#endif-->
<!--#endif-->
## Administration

<!--#if (localAuth)-->
An administrator (the `Administrator` policy, held by the `Admin` role) works on other accounts
under `/api/v1/auth/accounts`: list and filter them by address, lock one out or lift the lockout,
grant or revoke a role, disarm a second factor whose holder lost both the app and the recovery
codes, read an account's security log, delete it. Locking out, a role change and disarming rotate
the account's security stamp, so its tokens stop working at once.

No write may target the caller's own account: each refuses with `403` and a
`*.cannotTargetSelf` code, so a stolen administrator session cannot lock out, demote or strip the
account it runs as. The two reads include the caller.

An administrator's lock lasts until it is lifted. Identity's own lockout, after
`Identity:LockoutMaxFailedAccessAttempts` wrong passwords or second-factor codes, at sign-in or in a
re-authentication alike, lasts `Identity:LockoutDurationInMinutes`. A locked account is refused
before any proof is read, so an automatic lockout never shortens an administrator's lock. `login`
and `login/two-factor` answer a locked account like any other refusal; a
[re-authentication](authentication.md#re-authentication), whose caller is signed in, answers `403`
`auth.account.lockedOut`.
<!--#endif-->
<!--#if (externalAuth)-->
The provider holds the accounts, their credentials and their administration. This project holds
the mapping from the provider's subjects to owner ids and, when roles are local, the
`external_identity.RoleAssignments` table, written by SQL or a seed: there is no route for roles.

An administrator deletes an account's local presence with
`DELETE /api/v1/external-identities/{userId}`, which removes every mapping naming the owner and
its role assignments. No security log is kept in this mode: the provider's own logs are the trail.
<!--#endif-->

## Deleting an account

<!--#if (localAuth)-->
A holder deletes their own account with `POST /api/v1/auth/delete-account`, which
[re-authenticates](authentication.md#re-authentication) the caller on the way out: the current
password, a two-factor code when the factor is armed, and for an account without a password a
sign-in under five minutes old, which a refresh does not renew (`401`
`auth.account.reAuthenticationRequired` when the sign-in is older). An administrator deletes any
other account with `DELETE /api/v1/auth/accounts/{userId}`. Either way the account and its sessions
go at once.
<!--#endif-->
<!--#if (externalAuth)-->
Deleting the mapping is deleting the account here: a caller who signs in again is provisioned
under a new owner id, with none of the deleted one's data. Wiring the provider's own deletion
signal to the same service is left to the project.
<!--#endif-->

Once the deletion has committed, `UserAccountDeleted` is published.
<!--#if (anyFeature)-->
Each feature that owns user data decides the fate of its rows, delete or anonymise, and applies it
twice: a consumer of the fact is the fast path, and a leased sweep in the maintenance job
(`Jobs:Maintenance:SweepOrphanedUserDataEnabled`) is the guarantee, since in-process
publication is at most once. Both check that the account is really gone before writing, and both
are idempotent. Every
feature this project ships deletes. A row no account owns still names who wrote it in `CreatedBy` and
`LastModifiedBy`, and the sweep alone erases a deleted account from those columns, in every audited
record without an `OwnerId` (`SharedAuthorErasurePolicy`): the row stays for the callers who share
it, and so does its last modification time.

The account module deletes nothing but the account: the rest lives in features it does not know,
in transactions it does not share. `UserAccountDeleted` is declared in the application core, so a
feature consumes it without naming the module that deleted the account. The consumer asks
`IUserAccountDirectory` whether the account is really gone, which the module answers itself with
`AccountUserAccountDirectory`, and commits in a transaction of its own; the sweep asks each feature
which owner ids still hold data, a page at a time, asks the directory once per page which of them
are gone, and applies the same policy to each gone owner in a scope of its own, so a fact that
never reached a consumer costs an interval, not the data's fate, and an owner whose policy fails
holds up no other. A feature added later joins
with one consumer and one sweep query. `SweepOrphanedUserDataTests` holds the sweep, and each
feature's consumer has its own test. A generated feature states its choice with
`add feature --deletion delete|anonymise` ([Adding a feature](../guides/adding-a-feature.md)).
<!--#endif-->
<!--#if (!anyFeature)-->
No feature reacts to it yet: the first feature that holds an account's id brings the policy and the
leased sweep, an owner feature written by `add feature --deletion delete|anonymise` with its
consumer, and a shared aggregate with the policy that erases a deleted account from the authors of
its rows ([Adding a feature](../guides/adding-a-feature.md)).
<!--#endif-->

<!--#if (localAuth)-->
## The security log

Every sign-in attempt, lockout, logout, refresh-token revocation or replay, stamp rotation,
second-factor and passkey change, role change and deletion, and every registration code held back
for its address's budget, is recorded with its time, the client address and the user agent. The
holder reads theirs with `GET /api/v1/auth/me/security-events`, an administrator any account's with
`GET /api/v1/auth/accounts/{userId}/security-events`. Recording
an event takes no cancellation token, so it is stored even when the caller gives up, and it is
awaited on its own context, so a failed operation does not take it back and a database that is down
only costs the row, never the sign-in.

The log survives the account it describes, so an investigation after a deletion still has it, and
it is purged after `SecurityEventLog:RetentionInDays` (90 days by default) by the maintenance job,
or by `DELETE /api/v1/maintenance/security-events/expired`. An event never names an email address:
it speaks in user ids, with none for an attempt against an address that names no account, so a log
line cannot leak what the anonymous routes hide, and support investigates by user id, not by the
address a person types.

## Development seed

`IdentitySeed` creates an administrator with a confirmed address at start-up, in Development only:

```json
"IdentitySeed": { "Enabled": true, "AdminEmail": "administrator@localhost" }
```

Set `IdentitySeed:AdminPassword` with `dotnet user-secrets`; a blank password fails start-up, and
`Enabled` outside Development throws rather than seeding. A confirmed account at `AdminEmail` is
kept as it is. An unconfirmed one carries a password someone else chose, so the seed does not take it
over: it deletes it as an administrator's deletion does, an `AccountDeleted` security event and
`UserAccountDeleted` for the other features, then creates the administrator with `AdminPassword`
(`IdentitySeederTests`).

<!--#endif-->
## Decisions

- [0004 Ownership is in the query](../decisions/0004-ownership-is-in-the-query.md)
