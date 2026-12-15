---
type: feature
title: Authentication
description: Who may call this project, and how a caller proves who it is.
---

# Authentication

Who may call the API, and how a caller proves who it is.
<!--#if (accounts)-->
How an account lives, from registration to deletion, is in [Accounts](accounts.md).
<!--#endif-->

## The mode this project uses

<!--#if (localAuth)-->
This project keeps its own accounts, on ASP.NET Core Identity: a caller signs in with an email
address and a password, a passkey or a token from Google, Microsoft or Apple, and receives an
access token and a refresh token minted by this API.
<!--#endif-->
<!--#if (externalAuth)-->
This project keeps no passwords and mints no tokens: callers present access tokens issued by an
external OpenID Connect provider (Keycloak, Entra ID, Auth0…), and the API validates them.
<!--#endif-->
<!--#if (publicApi)-->
This project authenticates nobody: every endpoint answers any caller, and there is no account.
<!--#endif-->

The mode was chosen when the project was generated, and it decides which modules exist. Local
accounts hold the identity schema and the account routes; an external provider holds a mapping
from the provider's subjects to owner ids; a public API holds neither. Changing mode is a product
decision recorded against the baseline:
[the stack](../architecture/README.md#the-stack).

<!--#if (localAuth)-->
## Local accounts

### Signing in

`POST /api/v1/auth/login` takes an email and a password and answers in one of two shapes, told
apart by its `status` field:

```json
{ "status": "authenticated", "tokens": { "accessToken": "…", "accessTokenExpiresAt": "…", "refreshToken": "…", "refreshTokenExpiresAt": "…" } }
{ "status": "twoFactorRequired", "challengeToken": "…" }
```

A client reads `status` rather than guessing from which fields are present. Every refusal is the
same `401` `auth.login.invalidCredentials`: an unknown address, a wrong password, an unconfirmed
address and a locked account cost the same time and read the same, so the route reveals nothing
about who has an account ([registration](accounts.md#registration-and-email-confirmation)).

### Access and refresh tokens

The access token is a JWT signed with HS256, valid 15 minutes by default, its issuer, audience
and algorithm always checked with 30 seconds of clock skew. Each request also checks the account's
security stamp and the token's session, so a password change, a lockout or a sign-out takes effect
before the token expires.

The token carries `stamp_fingerprint`, a SHA-256 hash of the stamp in base64url, never the stamp
itself: whoever reads a token, a script injected in the page for instance, learns nothing that
Identity derives codes from. The stamp is 160 random bits, so its hash cannot be reversed, and a key
would only hide it from someone who already holds the stamp, at the price of a secret to rotate.
`SecurityStampVerifier` compares the hash of the current stamp in constant time; a token issued
before a rotation, or for an account since deleted, is refused. The module registers only the token
providers it uses: the authenticator, and its own `PasswordResetTokenProvider` and
`EmailChangeTokenProvider`. Identity's Email and Phone providers,
whose codes derive from the stamp, are not registered: a feature that mails a code registers the one
it needs. The module composes the Identity core rather than `AddIdentity` and registers no scheme of
its own, so none of Identity's cookie schemes is registered: a bearer API reads no cookie.

The refresh token is an opaque 32-byte random value, of which only a SHA-256 hash is stored.
`POST /api/v1/auth/refresh` consumes it and returns a new pair. Presenting a token that was already
consumed is treated as theft: every session of the account is revoked.

A refresh token lives `RefreshToken:LifetimeInDays`, 7 days by default, from the instant it is
issued, and each rotation issues the next one with a full lifetime: the lifetime slides. A session
refreshed at least once within that lifetime therefore never ends on its own; it ends at a sign-out,
a credential change, a replay or an administrator's lock.

`RefreshToken:MaximumSessionLifetimeInDays` bounds a session from its sign-in, the `CreatedAt` of its
family; unset, the default, nothing does. A rotation past the bound is refused with the answer an
expired token gets, `auth.refreshToken.invalid`, and the caller signs in again. The refusal revokes
nothing: a session that ran its course is no sign of theft, unlike a replay, so the account's other
sessions go on, and the refused grant expires on its own. A rotation within the bound issues a token
that expires at the bound at the latest, so the browser cookie, which copies that expiry, ends with
the session. `RefreshTokenRotationTests` and `MaximumSessionLifetimeTests` hold both sides of the
bound and the default without one.

A token carries no key id, and no JWKS document publishes the keys: validation tries `Jwt:Key`,
then each of `Jwt:PreviousKeys`, all read from configuration, since every host that validates a
token already holds the secret and trying one or two HS256 keys costs nothing. An asymmetric key
and a published key set are the shape to take once a party that holds no secret must validate the
tokens; [rotating the signing key](../guides/rotating-the-signing-key.md) gives the steps.

### The hosts that hold the signing key

The identity module composes in two halves. `AddAccountsCore` brings Identity and its stores, the
account services and their tables, the rotation, revocation and purge of refresh tokens, and the
authentication services with no scheme, which Identity's sign-in manager reads in any host.
`AddSessionTokens` brings the `Jwt` section, the access-token issuer and what validates a token it
issued: `SessionTokenVerifier`, which builds the validation parameters from the `Jwt` section, and
`SessionPrincipalVerifier`, which refuses a principal with no claims, no stamp fingerprint, no
session, no account, a session since ended or of another account, or a stamp since rotated. Neither
half registers an authentication scheme: the API adds the bearer scheme, whose events call both, and
the portal its cookie. The API calls both, as does any host that signs a caller in; a host that only
checks a credential it did not issue, or only runs the jobs, calls the first alone. Such a host
needs no `Jwt:Key`, so whoever compromises it cannot forge a token for the API. The use cases that
sign a caller in are registered there all the same, since Mediator registers every handler of the
module, but each of them starts its session through `ISessionTokensService.StartSessionAsync`, which
refuses on such a host with a message naming `AddSessionTokens`. It signs the access token first and
writes the session after, so a refused sign-in leaves no session for `GET /api/v1/auth/sessions` to
list, as `SessionStartTests` and `SessionTokensServiceTests` show.

### Sessions

One sign-in is one session: the family of refresh tokens that sign-in started. The access token
carries a `sid` claim naming it. `GET /api/v1/auth/sessions` lists the caller's live sessions,
`DELETE /api/v1/auth/sessions/{sessionId}` ends one, `logout` ends the current one and
`logout-all` ends them all.

Every access token of a session carries the instant of its sign-in as `auth_time`, a refresh
included, so holding a refresh token never passes for having just signed in. A token without `sid`
is refused, as `SessionlessTokenTests` shows, and no token is issued for a session that no longer
exists. A refresh asks once whether the account may still sign in; the rotation itself never reads
the account, since deleting one deletes its grants, as `RefreshTokenRotationTests` shows. A token
issued before `auth_time` existed carries none and counts as an old sign-in.
`RecentSignInTests` refreshes a session past five minutes and is asked to sign in again.

A credential change (password, second factor, passkey removal) ends every other session; a
password reset or a confirmed address change ends them all.

Which sessions end depends on where the change came from. Made from a session, a password change,
arming or dropping the second factor, or removing a passkey spares that session, which has just
proved the new posture; a reset comes from no session and spares none, nor does a confirmed
address change, an administrator's lock or role change, nor a token that names no session.
The security stamp fails every access token at its next validation, but refresh tokens are this
project's own and outlive a stamp rotation, so every credential change goes through
`CredentialInvalidationPolicy`, which revokes the grants, rotates the stamp through
`ISecurityStampService` and records the rotation, in that order, as
`CredentialInvalidationPolicyTests` shows. Revoking first means a rotation that fails still leaves
no grant behind: it retries once when another request wrote the account in between, then throws,
and nothing is recorded; an account already gone has no stamp to turn and is
not recorded either, as `SecurityStampServiceTests` shows. A use case that revokes another
credential as well does so before calling the policy, for the same reason. Identity rotates the
stamp on its own for some of these changes, so the stamp turns twice there; no use case issues a
token between the two. A new operation that takes access away calls the policy rather than rotating
the stamp itself.
`logout-all` revokes every grant and rotates nothing: the access token that asked ends with its
session all the same.

A session records its client's `User-Agent` at last use, so a holder can tell devices apart, and no
address. Ending a session is two conditional statements, the family then its live grants, never a
loop over grants, since the replay path is one an attacker can trigger at will. The rotation only
reports a consumed token as a replay; `RefreshAccessToken` decides what it costs, ending every session
of the account and recording `RefreshTokenReplayDetected`, as it does for an account that may no longer
sign in.
`SecurityStampRotationTests` and `RefreshTokenTests` replay the token in circulation after each
change; `RefreshTokenRotationTests` proves on a real database that one of two simultaneous
rotations wins.

An access token ends with its session, not at its expiry. Each request reads the family its `sid`
names, by primary key, beside the account the stamp check reads, and refuses the token once that
family is revoked or gone, whatever ended it: `logout`, `logout-all`, the session list, a credential
change, a replay or an administrator's lock. The client's refresh fails as well, so it signs in
again. Another session of the account keeps working, as `EndedSessionTokenTests` shows.

### Two-factor

An authenticator app (TOTP), on ASP.NET Core Identity's own primitives. `two-factor/setup`
provisions a key, `two-factor/confirm` arms it and returns ten single-use recovery codes, shown
once. Arming requires the current password, so an account that signs in only through an external
provider never arms one; disarming re-authenticates like every sensitive operation below. With the
factor armed, `login` answers `twoFactorRequired`, and `login/two-factor` exchanges the challenge
and a code for the tokens. A challenge lives five minutes. A wrong code counts against Identity's
lockout, the counter a wrong password feeds, so `Identity:LockoutMaxFailedAccessAttempts` failures
of either kind lock the account for `Identity:LockoutDurationInMinutes`, and a right code clears
the count. A locked account is refused before its code is read, so an automatic lockout never
replaces an administrator's lock; `login/two-factor` refuses it like any other challenge. As with
the password, the count follows each answer, so a few codes checked in one race can pass the
threshold before the lock is written. A count that loses the race to Identity's concurrency stamp
is read again and retried, three times at most; a code whose count loses every time is refused
without being counted, which `SecondFactorVerifierTests` holds. A code is accepted once, as RFC 6238
§5.2 asks: the account keeps a hash of each authenticator code it accepted, arming the factor
included, until Identity's window of two 30-second steps either side has closed on it, and refuses
it while it is kept. A code never presented stays acceptable while the window holds it, even one
older than a code already accepted.

### Re-authentication

A signed-in caller proves again who they are before an operation that would let a stolen session
keep or take the account. `ReAuthenticationPolicy` decides, the same way for each of them, from
`Common/Policies/` of the authentication application, since the features it guards all call it: the
current password, plus a two-factor or recovery code when the second factor is armed; for an account
without a password, a sign-in under five minutes old, read from `auth_time`, which a refresh does
not renew. A missing or wrong proof answers `400` naming `currentPassword` or `twoFactorCode`; a
sign-in too old answers `401` `auth.account.reAuthenticationRequired` with
`WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age=300`, as RFC 9470 has
it, and the client signs in again rather than refresh, which would keep the old `auth_time`. The
error carries the policy's window, and the API's error mapping writes the header from it, so every
operation the policy guards answers alike and declares that `401` in the OpenAPI document. The
password goes through `SignInManager.CheckPasswordSignInAsync`, as at sign-in: a wrong password or
code counts against the lockout, a password stored under older hashing parameters is
hashed again with the current ones, and an address no longer confirmed is refused. A locked account
answers `403` `auth.account.lockedOut`. A stolen session can therefore lock its holder out on
purpose: the refresh checks the lockout, so the thief loses the session, and the holder waits out
`Identity:LockoutDurationInMinutes`. Only the attempt that locks the account is recorded as
`AccountLockedOut`: trying a locked account again, an administrator's lock included, records no new
lockout.

<!--#if (accessKeys)-->
The policy guards deleting the account, changing its email address, disarming the second factor,
registering or removing a passkey, and creating an access key.
<!--#else-->
The policy guards deleting the account, changing its email address, disarming the second factor, and
registering or removing a passkey.
<!--#endif-->
A new operation of that kind calls the policy rather than checking a proof of its own, and the
adapter behind it checks none either. Arming the second factor
and changing the password ask the policy for the current password alone, whatever the sign-in time,
so a wrong one counts there too, and Identity reads it once more as it writes the new password. An
account without a password never arms the factor, which the rule for such an account relies on.
`ReAuthenticationPolicyTests` holds the rule; `ReAuthenticationServiceTests` for the password, and
`TwoFactorServiceReAuthenticationTests` for the code, which the policy checks through the two-factor
port, tell an account locked before the attempt from one the attempt locks; `RecentSignInTests` refreshes an old session
of an account without a password and is refused a passkey, its removal and the deletion, and
`EmailChangeFlowTests` changes the address of such an account just signed in. `TwoFactorReplayTests`
replays a spent code at sign-in and in re-authentication, `TwoFactorLockoutTests` locks an account
by its codes, one at a time and in parallel, and `PasswordReAuthenticationTests` locks it by its
passwords, in a re-authentication and at a password change, hashes an outdated password again and
refuses an address no longer confirmed.

### Passkeys

WebAuthn on ASP.NET Core Identity. Registering takes two calls (`passkeys/register/options`, then
`passkeys/register`) and [re-authenticates](#re-authentication) the caller. Signing in takes two
anonymous calls (`passkeys/sign-in/options`, then `passkeys/sign-in`). A user-verified passkey is a
whole sign-in, so it never asks for the second factor. The ceremony state travels to the client
sealed, lives five minutes and is spent once.

Identity keeps the state between the two calls in a cookie, and this API sets no cookie for sign-in
and keeps no session between calls, so the client carries it: a time-limited data protector seals
it under a purpose per ceremony kind and, for a registration, per account, for
`Passkey:CeremonyLifetime`. It is spent on its first presentation, before anything is verified, by
one insert keyed on its hash, so the database decides which of two presentations wins on any
instance, and one captured state cannot sign in twice even with a synced passkey that keeps no
signature counter. A rewritten, expired, wrong-kind or spent state is refused like a ceremony that
does not verify.

The ceremonies require user verification, which no setting relaxes, so possession and the user
check happen together: the two factors a password and a code provide. Registering a passkey ends no
session, and re-authenticating first keeps a stolen session, even one refreshed for hours, from
registering its thief's passkey. Removing one re-authenticates too, and counts as a password change,
rotating the stamp and ending every other session.
`PasskeyCeremonyStateTests` refuses tampered, foreign, wrong-kind and spent states with a verifier
that accepts everything, so only the state can be what refuses; `CompletePasskeySignInTests` holds
the sign-in rule.

<!--#if (accessKeys)-->
### Access keys

An access key stands for its owner where a token cannot be refreshed: at this project's MCP server,
whose clients keep one credential for weeks. `POST /api/v1/auth/access-keys`
creates one from a name, its scopes (`read`, `write` or both) and an expiry, and
[re-authenticates](#re-authentication) the caller. The response carries the key, `ak_` and
43 characters, once: only its SHA-256 hash is stored. `GET /api/v1/auth/access-keys` lists the
live keys with their first characters, their expiry and when each was last used, to the minute;
`DELETE /api/v1/auth/access-keys/{accessKeyId}` revokes one. An account holds at most 25 live keys.

Every key expires. `AccessKeys:MaximumLifetimeInDays`, 90 days by default, bounds the expiry: a
request without one gets the maximum, and one beyond it answers `400` `request.validationFailed` on
`expiresAt`. A key stored without an expiry expires at its creation plus the maximum: the
authentication and the list read it so, and the row needs no migration.

A password reset and an administrator's lock revoke every key of the account, as they end its
sessions: both take the account back from whoever held it, and a key minted by a thief would
otherwise outlive the recovery. A password change, a role change, an administrator's two-factor
reset and a confirmed address change keep the keys, since the holder stays the same. A lockout
refuses them while it lasts, and deleting the account deletes them. A key belongs to no session, so
ending sessions, `logout-all` included, keeps it. `AccessKeyManagementTests` holds the bound, the
revocations, the role change and the sign-out that keep a key.

This API never accepts an access key: its bearer scheme reads JWTs only. The MCP server validates
the key by sending `AuthenticateAccessKeyCommand` and acts as its owner. A malformed, unknown,
revoked or expired key, and one whose account may not sign in, all answer `auth.accessKey.invalid`.

A key is a credential the owner can see and end without touching the password, whose theft costs
less than the password's. Longer-lived access tokens would serve these clients, but each would carry
the whole account until its session ended, and lengthening every token for a few clients weakens all
of them. Keys accepted by this API as well would give every endpoint a second credential that skips
the security stamp and the sessions, and a key leaked from a tool would reach the account routes. An
OAuth authorisation server with the device flow is the standard answer once third parties act for
users, but a whole server and its consent screens for what is still the owner's own credential.

<!--#endif-->
### Signing in with Google, Microsoft or Apple

The client runs the provider's authorisation flow with PKCE and posts the `id_token` to
`POST /api/v1/auth/login/external`. The API verifies it against the provider's published keys and
mints its own tokens, with the same `status` shapes as `login` plus `accountCreated`. One adapter
serves every OpenID Connect provider: adding one is an entry under `ExternalIdentity:Providers`,
with no secret. An identity is linked on (provider, subject); an existing account is linked
automatically only when both the provider and the account have proved the address. An identity
whose proved address an unconfirmed account holds creates an account in its place, the replaced one
recorded and announced as a deleted account, and ends the address's pending registrations
([registration](accounts.md#registration-and-email-confirmation)). An armed second factor still
applies.

The provider proves the address with the claim its entry names in `EmailVerifiedClaim`,
`email_verified` by default, read as the JSON boolean `true` or the string `"true"`. Any other value,
or no claim, leaves the address unproved, and an identity whose address is unproved neither creates
an account nor links to one. Google sends `email_verified` as a boolean and Apple as a boolean or the
string `"true"`, so both work with the default. Entra ID never sends `email_verified`: its app
registration adds `email` and `xms_edov` to the ID token as optional claims, and the provider's entry
sets `EmailVerifiedClaim` to `xms_edov`. `ExternalIdentityVerifierTests` holds both readings and the
configured claim.

Each sign-in carries a nonce. The client draws a random value, gives the provider its SHA-256 in
lowercase hex as the `nonce` parameter, and posts the value itself as `nonce` beside the `id_token`.
The API refuses a token whose `nonce` claim is not that hash, so a token issued for another sign-in
is refused, and the provider never sees the value, as in the native OpenID Connect flows of Apple
and Firebase. A provider whose SDK does not let the client set the nonce, such as MSAL on mobile,
sets `RequireNonce` to `false` in its entry: a sign-in through it may then omit `nonce`, and one that
sends it is still checked. That entry gives up the binding: whoever obtains one of its unspent
tokens, from a log or another app of the same client id, signs in as its user once before its
holder does, so the setting stays `true` wherever the provider accepts a nonce.

A token that verifies is then spent by one insert keyed on the hash of its signed part, the header
and the payload, as a passkey state is, so the same `id_token` signs in once on any instance. The
signature is left out of the key because an ECDSA signature can be rewritten into another valid one
for the same token. Its row lives until two clock skews past the token's expiry, the latest an
instance whose clock runs one skew behind could still accept it, and the next external sign-in
deletes it, so no job runs. The lifetime check and the purge read the same clock.
`ExternalIdentityVerifierTests` holds the nonce and its setting, the single use under a rewritten
signature, the lifetime's bounds and the purge;
`SpentExternalTokenTableTests` holds the insert that decides, on the project's database.

### Browsers: the refresh-token cookie

A client sending `X-Refresh-Token-Mode: cookie` on `login`, `login/two-factor`, `login/external`,
`passkeys/sign-in`, `register/verify`, `refresh` and `logout` receives the refresh token as the `refresh_token`
cookie (`HttpOnly`, `Secure`, `SameSite=Strict`) instead of in the body. Its path is the auth routes
of the version the request came in on, `/api/v1/auth` for version 1, so a client of a later version
refreshes under that version's routes. The cookie is read only beside that header, which is the defence against cross-site requests;
`refresh` and `logout` then take no body. Every local-accounts project answers the header, web app
or not, and a client that never sends it works as above.

A browser cannot keep a refresh token where script reads it: a cross-site scripting flaw reads
`localStorage` too, and the token outlives the page by days, so a flaw in the page can use the
access token while the page lives but never keep the session. The cookie is host-only and carries
no `__Host-` prefix, which would force `Path=/` and send it with every request. `SameSite=Strict`
stops other sites, but another port of the same host is the same site; what such a page cannot do
is send a custom header with credentials, since the request is preflighted and the CORS policy
never allows credentials. The use cases see a string: `BrowserSession`, in the API layer, alone
knows the cookie. Any header value other than `cookie` is a `400`. A backend-for-frontend that keeps
every token on a server would spare the browser the cookie, at the price of a server beside every
single-page app, which nginx serves alone. The deployment's ingress sends HSTS, which keeps a plain-HTTP page from planting a cookie of
that name. `BrowserSessionTests` and `RefreshTokenCookieTests` hold the cookie, the header and the
refusals. A browser app served from another site than the API is refused by `SameSite=Strict`, and
calls for revisiting this mode.

<!--#if (anyWeb)-->
The single-page web apps of this project use this mode through the `api-client` package: the access
token stays in a variable, the cookie carries the refresh token, and one refresh runs at a time. A
server-rendered app uses neither: its server signs in in body mode, keeps both tokens, and gives the
browser a session cookie of its own.
How an app signs in is in [Web front end](web-frontend.md#signing-in).

<!--#endif-->
<!--#endif-->
<!--#if (externalAuth)-->
## An external identity provider

The API validates the provider's access tokens with the framework's JWT bearer handler: signature
against the authority's keys, issuer, audience, expiry, 30 seconds of skew. Nothing can be switched
off.

`Authentication:External:TokenType` adds the token's type. An `id_token` the provider issues to a
client whose id is this API's audience passes every other check, so a client could present it as an
access token. RFC 9068 stamps access tokens `typ: at+jwt`, and with `at+jwt` set the bearer refuses
any other type. It stays unset by default because Entra ID and other providers stamp `typ: JWT` on
their access tokens, which a fixed `at+jwt` would refuse; the audience is then the defence, and it
holds as long as no client of the provider shares this API's identifier. Unset, the API therefore
also accepts such an `id_token` as a bearer: set `at+jwt` as soon as the provider issues it.
`ExternalAuthenticationHostTests` refuses a token of another type once the type is set.

The provider's subject never becomes an owner id. The first request of each (issuer, subject)
creates a mapping to an internal `UserId`, exactly once even under concurrency, and every business
row carries that id.
Storing the subject on every row would spread the provider's identifier format through the schema,
and changing provider would rewrite every table; with the mapping, it is the one place that knows a
caller's subject. A mapping is written while the request is being authenticated, in a transaction
of its own, as [ports and adapters](../architecture/ports-and-adapters.md#repository-queries-store-table)
allows a write outside any use case, and two first requests racing on the unique index over issuer
and subject both end with the winner's owner id. Removing a mapping is final: a caller who signs in again is provisioned
afresh, under a new owner id with none of the old one's data.
`ExternalIdentityProvisioningTests`, `ExternalPrincipalMapperTests` and `TokenRoleMappingTests`
hold provisioning and both role sources. Several providers resolving to one person would need
account linking, which this mapping does not do.
The mapping keeps the email and name the provider last sent, and the language of the latest
request, for notifications; an address the provider marks unverified is not kept. A token that
does not validate, or names no issuer or subject, is `401` `auth.required`.

The client signs in with the provider, through a maintained OpenID Connect library running the
Authorization Code flow with PKCE, and sends its access token as `Authorization: Bearer`.
<!--#if (anyWeb)-->
A server-rendered web app runs that flow on its server, keeps the tokens there, and gives the
browser a session cookie of its own.
How an app signs in is in [Web front end](web-frontend.md#signing-in).
<!--#endif-->

<!--#endif-->
<!--#if (publicApi)-->
## A public API

The fallback authorisation policy admits every caller, and the pipeline runs no authentication.
An action marked `[Authorize]` stops the host at start-up, since nothing could satisfy it; an
operation that needs a caller fails, because `ICurrentUser` answers no one. Adding accounts later
means bringing an authentication module and its fallback policy back.

<!--#endif-->
<!--#if (accounts)-->
<!--#if (presentationBlazorServer && !publicApi)-->
## The portal

The portal signs people in to itself, with a cookie, over the same accounts: the
[presentation projects](presentation.md#portal-sign-in) page describes its sign-in and its session.

<!--#endif-->
<!--#if (presentationMcp)-->
## The MCP server

The MCP server authenticates its callers itself and acts for the owner its
credential names: [presentation projects](presentation.md#calling-it) describes the credential a
client sends and which tools it reaches
([ADR 0005](../decisions/0005-an-mcp-server-acts-for-the-caller-its-credential-names.md)).
<!--#if (externalAuth)-->

Any token your provider issues for the server's audience authenticates, but only its scopes reach a
tool, `Mcp:ReadScope` for the tools that read and `Mcp:WriteScope` for those that write. Most
providers write the granted scopes in the `scope` claim and Entra ID in `scp`, each as a list
separated by spaces: the server reads both, so a token holding the two scopes reaches every tool.
Entra ID publishes a scope under its application ID URI, `api://<app>/<name>`, but writes only
`<name>` in `scp`: set the scope as Entra ID publishes it, and the server matches `scp` against its
last segment.
Your provider defines the two scopes on the resource it registers for the server, and grants them
to the clients that may use them.
<!--#endif-->

<!--#endif-->
## Roles and policies

Authorisation is default-deny: every endpoint requires an authenticated caller unless it carries
`[AllowAnonymous]` ([Request pipeline](../architecture/request-pipeline.md#authorisation)). Ownership
is checked in each query, never by a policy
([ADR 0004](../decisions/0004-ownership-is-in-the-query.md)).

One policy, `Administrator`, guards the administration and maintenance routes.
<!--#if (localAuth)-->
It requires the `Admin` role, held in the identity schema and granted with
`PUT /api/v1/auth/accounts/{userId}/roles/Admin` by another administrator, or by the development
seed ([Accounts](accounts.md#development-seed)).
<!--#endif-->
<!--#if (externalAuth)-->
It requires the role named by `Authentication:External:Roles:AdministratorRole` (`Admin` by
default), read from a claim of the token (`Roles:Source` = `Claim`) or from the
`external_identity.RoleAssignments` table (`Local`, the default, written by SQL or a seed).
<!--#endif-->

A new policy is a constant beside `Administrator` in
`src/Presentation/AT.Presentation.Core/Common/Security/AuthorizationPolicies.cs` and one
`AddPolicy` call where the module composes its authentication. A policy guards a route or a page of
the host, never a use case, so a host that exposes an administration use case puts the policy on it
again ([Request pipeline](../architecture/request-pipeline.md#authorisation)).

<!--#endif-->
## Configure

<!--#if (localAuth)-->
| Section | What it sets |
|---|---|
| [`Jwt`](../reference/configuration.md#jwt) | the signing key (a secret, 32 bytes at least), issuer, audience, access-token lifetime |
| [`RefreshToken`](../reference/configuration.md#refreshtoken) | refresh-token lifetime, the bound on a session and how long expired rows are kept |
| [`Identity`](../reference/configuration.md#identity) | password policy and lockout |
| [`TwoFactor`](../reference/configuration.md#twofactor) | challenge lifetime, wrong codes allowed, recovery codes, the label an authenticator app shows |
| [`Passkey`](../reference/configuration.md#passkey) | the relying-party domain and the ceremony lifetime |
| [`ExternalIdentity`](../reference/configuration.md#externalidentity) | the providers whose `id_token` the API accepts |
| [`RateLimiting`](../reference/configuration.md#ratelimiting) | `AuthenticationPermitLimit`, the per-address budget of the sign-in routes |

The `Identity` section is the only password policy: Identity applies it at registration, change
and reset, and its refusals come back on the password field. The request validators check only
presence and a 256-character ceiling. The length has a floor of 8 that configuration cannot lower.

`Passkey:ServerDomain` is set once, before the first registration: changing it invalidates every
passkey.
<!--#endif-->
<!--#if (externalAuth)-->
| Section | What it sets |
|---|---|
| [`Authentication:External`](../reference/configuration.md#authenticationexternal) | the authority, the audience, the claims read and where roles come from |

Changing provider without losing owners means inserting, before the switch, one mapping row per
owner naming the new issuer and subject and the existing `UserId`.
<!--#endif-->
<!--#if (publicApi)-->
Nothing to configure.
<!--#endif-->

## Tests
<!--#if (localAuth && api)-->

The flows run against the project's real database in `tests/Integration/AT.Api.IntegrationTests/Auth/`
(registration, two-factor, passkeys, password and email changes). The guarantees each have a test in
`tests/Integration/AT.Api.IntegrationTests/Security/`: `LoginUniformityTests` (one answer,
one timing), `RefreshTokenTests` and `RefreshTokenCookieTests` (rotation, replay, the cookie),
`SecurityStampRotationTests`, `AccountLockoutTests`, `PasswordPolicyTests`,
`DefaultDenyAuthorizationTests` and `AdministratorPolicyTests`.
<!--#endif-->
<!--#if (localAuth && !api)-->

The sessions, the security log and the passkey ceremonies run against the project's real database in
`tests/Integration/AT.Infrastructure.Auth.IntegrationTests/`.
<!--#endif-->
<!--#if (externalAuth && api)-->

`tests/Presentation/AT.Api.UnitTests/Features/ExternalIdentity/` covers validation, the
first-request mapping, role mapping and the settings; the integration suite signs its requests
with a test provider's keys.
<!--#endif-->
<!--#if (publicApi)-->

`ControllerContractTests` and the integration suite run without any authentication scheme.
`Program.cs` refuses `[Authorize]` at start-up; no test exercises that refusal.
<!--#endif-->
<!--#if (accounts)-->

## Decisions

- [0004 Ownership is in the query](../decisions/0004-ownership-is-in-the-query.md)
<!--#endif-->
