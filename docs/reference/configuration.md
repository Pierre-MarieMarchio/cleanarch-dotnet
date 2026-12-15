---
type: reference
title: Configuration
description: Every setting this project reads, section by section, with its default and the rule it is checked against.
---

# Configuration

<!--#if (api)-->
Every setting the API reads, one table per section; a section a team adds gets its own, which a
test compares with the options classes. Every section is validated at start-up: a missing or
out-of-range value stops the host and names the key. "Required" means start-up fails without it;
a default applies when the key is absent. `src/Presentation/AT.Api/appsettings.json`
holds no secret, and a key `A:B` is the environment variable `A__B`.
<!--#endif-->
<!--#if (!api)-->
Every setting the hosts read, one table per section; a section a team adds gets its own, which a
test compares with the options classes. Every section is validated at start-up: a missing or
out-of-range value stops the host and names the key. "Required" means start-up fails without it;
a default applies when the key is absent. No host's `appsettings.json` holds a secret, and a key
`A:B` is the environment variable `A__B`.
<!--#endif--> Loading and secrets are in
[Deployment](../guides/deployment.md).

A host's `appsettings.json` holds the blanks a deployment supplies and the values that differ from
the code, nothing else: every other key takes the default of its options class, the one the Default
column shows. `AppsettingsDefaultsTests` refuses a value the file repeats from its options class, so
the two never drift apart.

The Default column is what a deployment gets. `appsettings.Development.json` on the host, and
the defaults `docker-compose.yml` writes for a variable `.env` leaves unset, carry the same development
values over it, so a host run alone, under Compose or under the app host behaves alike.
<!--#if (localAuth)-->
Both, for one, lock an account out after 10 failures for 1 minute, where the default is 5 failures for
15 minutes.
<!--#endif-->

## Database

### `ConnectionStrings`

| Key | Type | Default | Notes |
|---|---|---|---|
| <!--#if (postgreSql)--> |
| `Default` | string | — | **Required.** The one connection string, Npgsql format (`Host=…;Database=…;Username=…;Password=…`), used by every context. A blank value fails the DI registration. |
| <!--#endif--> |
| <!--#if (sqlServer)--> |
| `Default` | string | — | **Required.** The one connection string, SqlClient format (`Server=…;Database=…;User Id=…;Password=…`), used by every context. A blank value fails the DI registration. |
| <!--#endif--> |
| <!--#if (sqlite)--> |
| `Default` | string | — | **Required.** The one connection string, SQLite format (`Data Source=<file>`, relative to the directory the API starts in), used by every context. A blank value fails the DI registration. |
<!--#endif-->

### `Database`

| Key | Type | Default | Notes |
|---|---|---|---|
| <!--#if (postgreSql)--> |
| `MaxPoolSize` | int | `20` | 1–500. Npgsql's `Maximum Pool Size`, per instance. The sum over every instance, plus PostgreSQL's reserved connections, must stay under `max_connections`. |
| <!--#endif--> |
| <!--#if (sqlServer)--> |
| `MaxPoolSize` | int | `20` | 1–500. SqlClient's `Max Pool Size`, per instance. The sum over every instance must stay under the server's connection limit. |
| <!--#endif--> |
| <!--#if (sqlite)--> |
| `MaxPoolSize` | int | `20` | 1–500. Has no effect on SQLite, which has no server-side connection limit. |
| <!--#endif--> |
| `CommandTimeoutSeconds` | int | `30` | 1–300. Per command. `RequestTimeouts:Default` must stay above this times the retries. |

<!--#if (localAuth)-->
## Identity and tokens

### `Jwt`

Read only by the hosts that issue sessions, those that call `AddSessionTokens`
([the hosts that hold the signing key](../features/authentication.md#the-hosts-that-hold-the-signing-key)).
A host that checks a credential it did not issue, or only runs the jobs, holds no `Jwt` section in
its settings, and its deployment no key.

| Key | Type | Default | Notes |
|---|---|---|---|
| `Key` | string | `""` | **Required, secret.** HS256 key, 32 bytes at least. Outside Development, a key starting with `dev-only` is refused. |
| `PreviousKeys:<n>` | string[] | `[]` | **Secret.** Keys that signed tokens before `Key` replaced them: a token they signed is still accepted, and no token is signed with them. Each is held to the rules of `Key` and differs from it and from the others. Empty outside a rotation: [rotating the signing key](../guides/rotating-the-signing-key.md). |
| `Issuer` | string | `""` | **Required.** |
| `Audience` | string | `""` | **Required.** |
| `AccessTokenLifetimeInMinutes` | int | `15` | 1–1440. An access token cannot be revoked before it expires. |

### `RefreshToken`

| Key | Type | Default | Notes |
|---|---|---|---|
| `LifetimeInDays` | int | `7` | 1–90. Counted from each rotation, not from the sign-in: the lifetime slides, so a session refreshed within it never ends on its own unless `MaximumSessionLifetimeInDays` bounds it. |
| `MaximumSessionLifetimeInDays` | int | — | From `LifetimeInDays` to 365; unset, no bound. The longest a session lives from its sign-in: past it, a refresh is refused as an expired token is and the caller signs in again, and a rotation never issues a token that outlives it. |
| `RetentionInDays` | int | `7` | 1–90. How long an expired grant's row is kept, so a late replay is still recognised, before the maintenance job purges it. |

<!--#if (accessKeys)-->
### `AccessKeys`

| Key | Type | Default | Notes |
|---|---|---|---|
| `MaximumLifetimeInDays` | int | `90` | 1–365. The longest an access key lives: a request without an expiry gets it, one beyond it is refused, and a key stored without an expiry expires at its creation plus it. |

<!--#endif-->
### `Identity`

| Key | Type | Default | Notes |
|---|---|---|---|
| `PasswordRequiredLength` | int | `12` | 8–256; 8 is a floor configuration cannot lower. The only password policy. |
| `PasswordRequiredUniqueChars` | int | `4` | At least 1. |
| `PasswordRequireDigit` | bool | `true` | |
| `PasswordRequireLowercase` | bool | `true` | |
| `PasswordRequireUppercase` | bool | `true` | |
| `PasswordRequireNonAlphanumeric` | bool | `true` | |
| `LockoutEnabled` | bool | `true` | What bounds guessing a password or a second-factor code. |
| `LockoutMaxFailedAccessAttempts` | int | `5` | 1–20. |
| `LockoutDurationInMinutes` | int | `15` | At least 1. |
| `RequireConfirmedEmail` | bool | `true` | `false` is refused. |
| `RequireUniqueEmail` | bool | `true` | `false` is refused: the address is the identifier. |

### `Registration`

A registration waits, without an account, until the code mailed to its address comes back.

| Key | Type | Default | Notes |
|---|---|---|---|
| `CodeLifetime` | timespan | `00:15:00` | 1 minute–1 hour. How long a mailed code is accepted; a resent code never outlives its registration. |
| `AttemptLifetime` | timespan | `01:00:00` | 5 minutes–1 day, at least `CodeLifetime`. How long a registration lives from its start, resends included. |
| `MaxFailedAttempts` | int | `5` | 1–10. Tries per code; a registration whose code has used them all is over. |
| `MaxResends` | int | `3` | 0–10. New codes per registration. |
| `MaxCodesPerHour` | int | `5` | 1–20. Codes issued to one address in the last hour, across every registration; past it a registration is answered as usual and no code is issued. |
| `MaxCodesPerDay` | int | `20` | 1–100, at least `MaxCodesPerHour`. The same over the last day. |

### `TwoFactor`

| Key | Type | Default | Notes |
|---|---|---|---|
| `ChallengeLifetime` | timespan | `00:05:00` | 1–30 minutes. |
| `RecoveryCodeCount` | int | `10` | 1–20. |
| `Issuer` | string | `AppTemplate` | Not blank. The label an authenticator app shows. |

### `Passkey`

| Key | Type | Default | Notes |
|---|---|---|---|
| `ServerDomain` | string | the request's host | The WebAuthn relying-party id: a bare domain. Changing it invalidates every passkey. |
| `CeremonyLifetime` | timespan | `00:05:00` | 1–30 minutes. How long an options call's state can be redeemed. |

### `ExternalIdentity`

| Key | Type | Default | Notes |
|---|---|---|---|
| `KeySetLifetime` | timespan | `00:15:00` | 1 minute–24 hours. How long a provider's signing keys are cached. |
| `Providers:<n>:Name` | string | — | The name a client posts as `provider`. No provider listed refuses every external sign-in; no secret belongs here. |
| `Providers:<n>:Issuers:<m>` | string | — | At least one. |
| `Providers:<n>:Audiences:<m>` | string | — | At least one: this project's client id at the provider. |
| `Providers:<n>:JwksUri` | string | — | Absolute `https`. Exactly one of this and `MetadataAddress`. |
| `Providers:<n>:MetadataAddress` | string | — | Absolute `https`. OpenID Connect discovery; a `jwks_uri` it names that is not absolute `https` is refused, and no key is fetched. |
| `Providers:<n>:EmailVerifiedClaim` | string | `email_verified` | The claim that proves the address, `true` or `"true"`. `xms_edov` for Entra ID, which the app registration adds as an optional claim. |
| `Providers:<n>:RequireNonce` | bool | `true` | `false` lets a sign-in through this provider omit `nonce`, for an SDK that cannot set it; a token is still spent once, but one taken before its holder uses it signs in for whoever presents it. |

### `SecurityEventLog`

| Key | Type | Default | Notes |
|---|---|---|---|
| `RetentionInDays` | int | `90` | 1–3650. Then the maintenance job purges the event, the deleted accounts' included. |
| `PurgeBatchSize` | int | `1000` | 1–100000. Rows per delete statement. |

### `IdentitySeed`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | bool | `false` | Creates an administrator at start-up. Throws outside Development. |
| `AdminEmail` | string | `""` | Required when enabled. |
| `AdminPassword` | string | `""` | **Required when enabled, secret.** No default. |

### `DataProtection`

Read by every host that composes the identity module; they share one key ring in the database and
carry the same values. Unset, the keys are stored in clear, as
[Deployment](../guides/deployment.md#the-key-ring-at-rest) says. A file that is absent, does not
open with its password or holds no RSA private key stops the host at start and names the key.

| Key | Type | Default | Notes |
|---|---|---|---|
| `CertificatePath` | string | `""` | An absolute path to a PKCS#12 (`.pfx`) file holding a certificate and its RSA private key, which encrypts every new key of the ring. Past its expiry date it still encrypts, and the host logs a warning at start. |
| `CertificatePassword` | string | — | **Secret.** The file's password; blank for a file without one. Requires `CertificatePath`. |
| `PreviousCertificatePath` | string | `""` | The certificate `CertificatePath` replaced; it only decrypts the keys it protected. Requires `CertificatePath`. |
| `PreviousCertificatePassword` | string | — | **Secret.** That file's password. Requires `PreviousCertificatePath`. |

<!--#endif-->
<!--#if (externalAuth)-->
## External authentication

### `Authentication:External`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Authority` | string | `""` | **Required.** The provider's issuer URL; its discovery document supplies the keys. |
| `Audience` | string | `""` | **Required.** This API's identifier at the provider. |
| `RequireHttpsMetadata` | bool | `true` | `false` for a provider on a developer's machine only. |
| `TokenType` | string | — | The `typ` header an access token must carry; unset, any type passes. `at+jwt` for a provider that follows RFC 9068, so an `id_token` issued for this audience is refused; Entra ID and others stamp `JWT` on access tokens, which this value would refuse. |
| `SubjectClaim` | string | `sub` | Mapped to an internal owner id, never used as one. |
| `EmailClaim` | string | `email` | Kept for notifications, unless `email_verified` is present and not `true`. |
| `NameClaim` | string | `name` | Kept for notifications. |
| `Roles:Source` | `Claim` or `Local` | `Local` | Roles from the token, or from `external_identity.RoleAssignments`. |
| `Roles:ClaimPath` | string | — | **Required when `Source` is `Claim`.** A dot path: `roles`, `realm_access.roles`, or a namespaced claim matched whole. |
| `Roles:AdministratorRole` | string | `Admin` | The role the `Administrator` policy requires. |

<!--#if (presentationBlazorServer)-->
The portal reads this section too, as the provider it signs people in with.

### `Authentication:External:Interactive`

The portal's client at the provider, for the OpenID Connect code flow; the API never reads it.

| Key | Type | Default | Notes |
|---|---|---|---|
| `ClientId` | string | `""` | **Required.** The client the provider registered for the portal. |
| `ClientSecret` | string | — | Its secret, for a confidential client; a public client sends none and relies on PKCE. |

<!--#endif-->
<!--#if (presentationMcp)-->
The MCP server reads this section too, for the provider whose tokens it accepts; it validates them
for its own audience, `Mcp:Resource`, never `Audience`.

### `Mcp`

Read by the MCP server alone; the API never reads it.

| Key | Type | Default | Notes |
|---|---|---|---|
| `Resource` | string | `""` | **Required.** The absolute address MCP clients connect to, ending in `/mcp`: the audience of the tokens the provider issues for the server, and the resource its metadata names. |
| `ReadScope` | string | `read` | The scope a token needs for the tools that only read, found in its `scope` claim or in Entra ID's `scp`; one scope, other than `WriteScope`. For Entra ID, `api://<app>/<name>`, whose last segment `scp` carries. The server's metadata publishes it as set. |
| `WriteScope` | string | `write` | The scope a token needs for the tools that create or change, written as `ReadScope` is. The server's metadata publishes it as set. |

<!--#endif-->
<!--#endif-->
<!--#if (presentationBlazorServer && !localAuth)-->
## Portal

### `DataProtection`

Read by the portal alone, for the keys that protect its session cookie and its forms.

| Key | Type | Default | Notes |
|---|---|---|---|
| `KeysDirectory` | string | — | **Required outside Development.** An absolute folder every instance shares and that outlives a restart; Compose mounts a volume at `/data-protection-keys`. |

<!--#endif-->
<!--#if (presentationAvalonia || presentationWpf)-->
## Desktop app

### `Api`

Read by the desktop app alone, from the `appsettings.json` beside it, its environment variables
(`Api__BaseAddress`) or its command line (`--Api:BaseAddress=<address>`); the API never reads it.

| Key | Type | Default | Notes |
|---|---|---|---|
| `BaseAddress` | absolute URI | `http://localhost:8080/` | **Required.** The API's `http` or `https` address, the API Compose publishes by default; the app refuses to start without it. |

<!--#if (externalAuth)-->
### `SignIn`

Read by the desktop app alone, as the public client it signs its user in with at the provider, from
the same places as `Api` (`SignIn__ClientId`, `--SignIn:ClientId=<id>`); the API never reads it.

| Key | Type | Default | Notes |
|---|---|---|---|
| `Authority` | absolute URI | `""` | **Required.** The provider's issuer URL, the one `Authentication:External:Authority` names; `https` unless `RequireHttpsMetadata` is `false`. The app refuses to start without it. |
| `ClientId` | string | `""` | **Required.** The public client the provider registered for the app: no secret, the redirect URI `http://127.0.0.1/` on any port. |
| `Scope` | string | `openid profile email offline_access` | Must include `openid`. `offline_access` asks for the refresh token that keeps the session past the first access token; the API's own scope goes here when the provider issues its audience that way. |
| `RequireHttpsMetadata` | bool | `true` | `false` for a provider on a developer's machine only. |

<!--#endif-->
<!--#endif-->
<!--#if (reminders)-->
## Reminders

### `Reminders`

| Key | Type | Default | Notes |
|---|---|---|---|
| `RetentionInDays` | int | `30` | 1–3650. Days after its due date that a fired, cancelled or failed reminder is kept; the maintenance job then purges it. A pending reminder is never purged. |
| `PurgeBatchSize` | int | `1000` | 1–100000. Rows per delete statement. |

<!--#endif-->
<!--#if (files)-->
## Files

### `Files`

| Key | Type | Default | Notes |
|---|---|---|---|
| `ApiUploadMaxBytes` | long | `10485760` | 1 KiB–30 MiB. Largest file uploaded through `POST /api/v1/files/uploads`. |
| `UploadWindow` | timespan | `00:30:00` | 1 minute–1 day. How long a direct upload grant lasts. With the `S3` provider, at most `Files:Storage:S3:MaxGrantLifetime`, or the app refuses to start. |
| `DownloadWindow` | timespan | `00:05:00` | 1 minute–1 day. How long a signed download URL lasts. With the `S3` provider, at most `Files:Storage:S3:MaxGrantLifetime`, or the app refuses to start. |
| `Categories:<name>:AllowedMediaTypes` | string[] | — | At least one exact `type/subtype`. At least one category; `<name>` is a lower-case slug of 1–64 characters. |
| `Categories:<name>:MaxSizeInBytes` | long | — | **Required.** 1 byte–5 GiB. |
| `Categories:<name>:Scan` | bool | `false` | Refused while `Files:Scanning:Enabled` is false, and on a category whose `MaxSizeInBytes` exceeds `Files:Scanning:MaxScannableBytes`. |
| `Categories:<name>:VerifySignature` | bool | `true` | Leading bytes must match the declared type. While `true`, every allowed type other than `text/*` must have a signature in `StoredFileContentPolicy`, or the app refuses to start. Markup is refused either way. |
| `Categories:<name>:Visibility` | string | `Private` | `Private` or `Authenticated` (any signed-in caller reads an available file's content). |
| `Categories:<name>:UploadModes` | string[] | — | At least one of `Direct` and `Api`. `Direct` alone is refused with the `FileSystem` provider. |
| `Categories:<name>:Quota:Mode` | string | `Strict` | `Strict` (a lock on the owner and category) or `Indicative`. |
| `Categories:<name>:Quota:MaxFiles` | int | `1000` | Per owner. |
| `Categories:<name>:Quota:MaxBytes` | long | `10737418240` | Per owner, pending files at their declared size. |
| `Categories:<name>:Quota:MaxPendingUploads` | int | `20` | Per owner. |

### `Files:OrphanSweep`

| Key | Type | Default | Notes |
|---|---|---|---|
| `PageSize` | int | `500` | 1–1000. Keys listed from the store per page by the orphan sweep. |
| `MaxPagesPerPass` | int | `500` | 1–10000. Pages one `ReclaimOrphanedContent` pass walks before it saves its place and stops; the next pass resumes there. |

### `Files:Storage`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Provider` | string | `S3` | `S3` or `FileSystem`. Only the chosen provider's section is bound. |

### `Files:Storage:S3`

| Key | Type | Default | Notes |
|---|---|---|---|
| `BucketName` | string | `""` | **Required.** Exclusive to this feature: the orphan sweep deletes what no row names. |
| `Region` | string | `us-east-1` | |
| `Endpoint` | string | `""` | Empty for AWS S3; set for SeaweedFS or another store that meets [the S3-compatible condition](../features/files.md#storage). |
| `PublicEndpoint` | string | `Endpoint` | The name a client resolves, signed into every URL. |
| `ForcePathStyle` | bool | `false` | `true` for a store addressed by host and port. |
| `AccessKeyId` | string | `""` | Empty in production: the SDK resolves an instance role. |
| `SecretAccessKey` | string | `""` | Secret. Exactly one of the pair is refused. |
| `AllowInsecureTransport` | bool | `false` | For a plain-HTTP local endpoint only; `true` is refused outside Development. |
| `MaxGrantLifetime` | timespan | `00:30:00` | How long a signed URL is a bearer right: at least `Files:UploadWindow` and `Files:DownloadWindow`, at most 7 days. |

### `Files:Storage:FileSystem`

| Key | Type | Default | Notes |
|---|---|---|---|
| `RootPath` | string | `""` | **Required** for this provider, absolute, exclusive to this feature. |

### `Files:Scanning`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | bool | `false` | `false` registers a scanner that finds nothing. |
| `Host` | string | `""` | **Required when enabled.** The `clamd` daemon. |
| `Port` | int | `3310` | |
| `MaxScannableBytes` | long | `26214400` | At least 1 MiB, at most the daemon's `StreamMaxLength`; larger content is refused. At least the `MaxSizeInBytes` of every category that scans, or the app refuses to start. |

<!--#endif-->
<!--#if (anyWeb && externalAuth)-->
## A server-rendered web app

### Its environment

Read by the Node server of a web app rendered on the server (`--web-rendering ssr`, or
`cleanarch-webapp --rendering ssr`) alone, as the client it signs people in with at the provider,
from its environment, which its `compose.yml` sets from `.env`; the API never reads it. The server
refuses to start until each required one is set, and names those that are not; the framework's
build, which loads the server, needs none of them.

| Variable | Default | Notes |
|---|---|---|
| `EXTERNAL_AUTH_AUTHORITY` | — | **Required.** The provider's `https` issuer URL, the one `Authentication:External:Authority` names. Its discovery document is read at the first sign-in, not at start. |
| `EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID` | — | **Required.** The client the provider registered for the app, allowed the authorization code flow with PKCE. |
| `EXTERNAL_AUTH_INTERACTIVE_CLIENT_SECRET` | — | Its secret, for a confidential client; a public client sends none and relies on PKCE. |
| `EXTERNAL_AUTH_INTERACTIVE_SCOPE` | `openid profile email offline_access` | Must include `openid`. `offline_access` asks for the refresh token that keeps the session past the first access token; the API's own scope goes here when the provider issues its audience that way. |
| `PUBLIC_ORIGIN` | — | **Required.** The origin browsers reach the app at, such as `https://app.example.com`: `https`, or `http` on `localhost`, since the session cookie is `Secure`. The redirect URI is `<origin>/session/callback`. Compose sets it from `WEB_<NAME>_ORIGIN`, `http://localhost` on the app's port by default. |

<!--#endif-->
<!--#if (webBlazorWasm && externalAuth)-->
## The WebAssembly app

### `SignIn`

Read by the Blazor WebAssembly app of `src/Web/apps/FrameworkSite` alone, as the public client it
signs its user in with at the provider, from the `wwwroot/appsettings.json` every visitor's browser
downloads: public values only, never a secret. Its image fills `Authority` and `ClientId` there,
when the file leaves them empty, from `EXTERNAL_AUTH_AUTHORITY` and `EXTERNAL_AUTH_BROWSER_CLIENT_ID`
in `.env`. The API never reads it.

| Key | Type | Default | Notes |
|---|---|---|---|
| `Authority` | absolute URI | `""` | **Required.** The provider's issuer URL, the one `Authentication:External:Authority` names; `https` unless `RequireHttpsMetadata` is `false`. The app refuses to start without it. The image serves `EXTERNAL_AUTH_AUTHORITY` here when the file leaves it empty. |
| `ClientId` | string | `""` | **Required.** The public client the provider registered for the app: no secret, the redirect URI `authentication/login-callback` under each origin that serves the app. The image serves `EXTERNAL_AUTH_BROWSER_CLIENT_ID` here when the file leaves it empty. |
| `Scope` | string | `openid profile email` | Must include `openid`. No `offline_access`: the provider renews the access token in a hidden frame while its own session lasts. The API's own scope goes here when the provider issues its audience that way. |
| `RequireHttpsMetadata` | bool | `true` | `false` for a provider on a developer's machine only, as `wwwroot/appsettings.Development.json` sets it for `dotnet watch`. |

<!--#endif-->
## Mail

### `Email:Transport`

| Value | Adapter | Reads |
|---|---|---|
| `Smtp` (default) | MailKit over SMTP | `Email:Smtp` |
| `Postmark` | Postmark's HTTP API | `Email:Postmark` |
| `None` | none: start-up asks for no relay and no sender, and the first mail sent throws, naming `Email:Transport` | nothing |
| any other | none: start-up stops, naming the transports there are | |

### `Email`

What every transport reads.

| Key | Type | Default | Notes |
|---|---|---|---|
| `FromAddress` | string | `""` | **Required** unless `Email:Transport` is `None`. A mailbox address. |
| `FromName` | string | `""` | |

### `Email:Smtp`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Host` | string | `""` | **Required** when `Email:Transport` is `Smtp`. |
| `Port` | int | `587` | 1–65535. |
| `Security` | enum | `StartTls` | `None`, `Auto`, `SslOnConnect`, `StartTls`, `StartTlsWhenAvailable`. Against a host other than loopback, `None`, `Auto` and `StartTlsWhenAvailable` need `AllowInsecureTransport`. |
| <!--#if (sendsEmail)--> |
| `AllowInsecureTransport` | bool | `false` | Explicit opt-in to an unencrypted relay, such as Mailpit under Compose; `true` is refused outside Development. |
| <!--#endif--> |
| <!--#if (!sendsEmail)--> |
| `AllowInsecureTransport` | bool | `false` | Explicit opt-in to an unencrypted relay; `true` is refused outside Development. |
| <!--#endif--> |
| `UserName` | string | `null` | |
| `Password` | string | `null` | Secret. |

### `Email:Postmark`

| Key | Type | Default | Notes |
|---|---|---|---|
| `ServerToken` | string | `""` | **Secret.** Read when `Email:Transport` is `Postmark`. |
| `ApiBaseUrl` | string | `https://api.postmarkapp.com/` | Absolute; plain `http` only against loopback. |
| `MessageStream` | string | `outbound` | Not blank. |

### Renamed mail keys

A host that sets one of the old mail keys
[upgrading](../guides/upgrading.md#a-project-that-sets-the-old-mail-keys) lists, in a file or in
the environment, stops at start-up and names the key that replaces it, rather than reading nothing
and sending nowhere.

### `Localization`

| Key | Type | Default | Notes |
|---|---|---|---|
| `DefaultCulture` | string | `en` | A language tag: the language of a mail when no request names one, and of every mail a job sends. Read by every host. |

<!--#if (localAuth)-->
### `PasswordReset`

| Key | Type | Default | Notes |
|---|---|---|---|
| `ResetPasswordUrl` | URI | — | **Required.** The reset page: absolute, no fragment, reachable from a browser, `https` outside Development. |
| `TokenLifespan` | timespan | `01:00:00` | 5 minutes–1 day. |

### `EmailChange`

| Key | Type | Default | Notes |
|---|---|---|---|
| `ConfirmEmailChangeUrl` | URI | — | **Required.** The page confirming a new address, same rules. |
| `TokenLifespan` | timespan | `01:00:00` | 5 minutes–1 day. |

The two pages follow the contract in [Accounts](../features/accounts.md#the-pages-the-mailed-links-open).

<!--#endif-->
## The HTTP boundary

### `Cors`

| Key | Type | Default | Notes |
|---|---|---|---|
| `AllowedOrigins` | string[] | `[]` | Exact origins, or `*`. Empty allows no cross-origin call. An empty entry is dropped before validation, so the local stack, which leaves `CORS_ALLOWED_ORIGIN_0` unset, allows none. Credentials are never allowed. |

### `ReverseProxy`

Read by every host that serves HTTP, which applies it before any other middleware; each host behind
a proxy sets it ([Behind a proxy](../guides/deployment.md#behind-a-proxy)).

| Key | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | bool | `false` | Off trusts no forwarding header. On with both lists empty is refused. |
| `KnownProxies` | string[] | `[]` | Literal addresses of the hops in front. |
| `KnownNetworks` | string[] | `[]` | CIDR blocks, given by their network address. |
| `ForwardLimit` | int | `1` | Exactly the number of proxies in front. |

### `SecurityHeaders`

<!--#if (presentationMcp)-->
The MCP server reads this section too, and sends the policy on every response.

<!--#endif-->
| Key | Type | Default | Notes |
|---|---|---|---|
| <!--#if (!presentationBlazorServer)--> |
| `ContentSecurityPolicy` | string | `default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` | Sent on every API response. |
| <!--#endif--> |
| <!--#if (presentationBlazorServer)--> |
| `ContentSecurityPolicy` | string | `default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` | Sent on every API response, and on every portal response, which starts from a default of its own ([portal security headers](../features/presentation.md#portal-security-headers)). A blank value, or one without `frame-ancestors`, stops the host. |
<!--#endif-->

### `RequestLimits`

| Key | Type | Default | Notes |
|---|---|---|---|
| <!--#if (files)--> |
| `MaxRequestBodyBytes` | long | `65536` | 1024–31457280. Above it, `413`. `POST /api/v1/files/uploads` takes `Files:ApiUploadMaxBytes` plus 16 KiB instead. |
| <!--#endif--> |
| <!--#if (!files)--> |
| `MaxRequestBodyBytes` | long | `65536` | 1024–31457280. Above it, `413`. |
<!--#endif-->

### `RequestTimeouts`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Default` | timespan | `00:05:00` | 1 second–1 hour. Longer than a database call's worst case with its retries. |

### `RateLimiting`

<!--#if (presentationMcp)-->
The MCP server reads this section too, for its global limit, applied before it authenticates a request.

<!--#endif-->
| Key | Type | Default | Notes |
|---|---|---|---|
| `Window` | timespan | `00:01:00` | 1 second–1 day. |
| <!--#if (api && localAuth)--> |
| `AuthenticationPermitLimit` | int | `10` | Per window and client address, on the sign-in routes. Per instance. |
| <!--#endif--> |
| `GlobalPermitLimit` | int | `300` | Per window and client address, on every request but `/health` and `/health/ready`. Per instance. |
| `ReadinessPermitLimit` | int | `60` | Per window and client address, on `/health/ready`, in a bucket of its own that `GlobalPermitLimit` never counts. Per instance. |

### `ProblemTypes`

<!--#if (presentationMcp)-->
The MCP server reads this section too, for the problems it answers over HTTP.

<!--#endif-->
| Key | Type | Default | Notes |
|---|---|---|---|
| `BaseUri` | string | `https://apptemplate.example/problems` | Absolute. Prefixes the `type` of every problem document; set it to a domain you own. |

## Correctness mechanisms

### `Concurrency`

| Key | Type | Default | Notes |
|---|---|---|---|
| `IfMatch` | `Optional` or `Required` | `Optional` | `Required` refuses a write without `If-Match` with `428`. |

### `Idempotency`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | bool | `true` | `false` makes `Idempotency-Key` inert. |
| `Retention` | timespan | `1.00:00:00` | Over 0, at most 30 days. How long a completed response is replayable; the purge enforces it. |
| `ClaimLease` | timespan | `00:15:00` | Over 0, at most `Retention`. How long an unfinished claim blocks a retry. Keep it above `RequestTimeouts:Default`. |
| `MaxKeyLength` | int | `128` | 1–512. |
| `MaxStoredResponseBytes` | int | `8192` | At least 1. A larger response is stored without its body and cannot be replayed. |

### `IdempotencyPurge`

| Key | Type | Default | Notes |
|---|---|---|---|
| `BatchSize` | int | `1000` | 1–100000. Rows per round trip of the expired-key purge. |

## Lifecycle and observability

### `Shutdown`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Timeout` | timespan | `00:00:30` | Over 0, at most 10 minutes. How long in-flight requests drain. |

### `OpenTelemetry`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | bool | `false` | The only switch. Off registers no instrumentation and no exporter, whatever the `OTEL_*` variables say. On exports the logs, traces and metrics over OTLP, configured by [the standard variables](#standard-opentelemetry-variables); the logs also stay on the JSON console. An exported log carries its formatted message, its scopes and its structured values, as the console does. |

Start-up refuses `OtlpEndpoint`, `OtlpProtocol`, `ServiceName` and `TracesSamplingRatio` in this
section, each with the variable that replaces it, on or off, so an export never falls silent.

## Background jobs

<!--#if (jobsWorker)-->
The worker reads these sections, from `src/Presentation/<Initials>.Worker/appsettings.json` and its
environment; the API reads none of them. The worker also reads the sections of the modules it
composes, with the same keys as the API.

<!--#endif-->
### `Jobs`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Enabled` | bool | `true` | Whether this instance runs jobs. `false` binds no job section. |

### `Jobs:Maintenance`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Interval` | timespan | `01:00:00` | 1 second–1 day. One timer for every maintenance task. |
| `PurgeExpiredIdempotencyKeysEnabled` | bool | `true` | |

<!--#if (localAuth)-->
### `Jobs:Maintenance:PurgeExpiredRefreshTokensEnabled`

| Key | Type | Default | Notes |
|---|---|---|---|
| `PurgeExpiredRefreshTokensEnabled` | bool | `true` | A key of `Jobs:Maintenance`, read by authentication's own options. |

### `Jobs:Maintenance:PurgeExpiredSecurityEventsEnabled`

| Key | Type | Default | Notes |
|---|---|---|---|
| `PurgeExpiredSecurityEventsEnabled` | bool | `true` | A key of `Jobs:Maintenance`, read by authentication's own options. |

### `Jobs:Maintenance:PurgeExpiredPendingRegistrationsEnabled`

| Key | Type | Default | Notes |
|---|---|---|---|
| `PurgeExpiredPendingRegistrationsEnabled` | bool | `true` | A key of `Jobs:Maintenance`, read by authentication's own options. |

### `Jobs:Maintenance:PurgeUnconfirmedAccountsEnabled`

| Key | Type | Default | Notes |
|---|---|---|---|
| `PurgeUnconfirmedAccountsEnabled` | bool | `true` | A key of `Jobs:Maintenance`, read by authentication's own options. Deletes accounts no one can confirm any more. |

<!--#endif-->
<!--#if (anyFeature)-->
### `Jobs:Maintenance:SweepOrphanedUserDataEnabled`

| Key | Type | Default | Notes |
|---|---|---|---|
| `SweepOrphanedUserDataEnabled` | bool | `true` | A key of `Jobs:Maintenance`. The guarantee behind account deletion: keep it on. |

<!--#endif-->
<!--#if (reminders)-->
### `Jobs:Maintenance:PurgeSettledRemindersEnabled`

| Key | Type | Default | Notes |
|---|---|---|---|
| `PurgeSettledRemindersEnabled` | bool | `true` | A key of `Jobs:Maintenance`, read by the reminders' own options. Off, settled reminders accumulate. |

### `Jobs:Reminders`

| Key | Type | Default | Notes |
|---|---|---|---|
| `Interval` | timespan | `00:01:00` | 1 second–1 hour. |
| `Enabled` | bool | `true` | |

<!--#endif-->
<!--#if (files)-->
### `Jobs:Files`

| Key | Type | Default | Notes |
|---|---|---|---|
| `InspectDepositedFilesInterval` | timespan | `00:01:00` | 10 seconds–1 hour. A latency users feel. |
| `InspectDepositedFilesEnabled` | bool | `true` | Off, no upload ever becomes readable. |
| `InspectDepositedFilesBatchSize` | int | `20` | 1–500. Files one inspection pass decides; with the interval, the uploads that become readable per minute. |
| `PurgeAbandonedRegistrationsInterval` | timespan | `01:00:00` | |
| `PurgeAbandonedRegistrationsEnabled` | bool | `true` | |
| `ReclaimOrphanedContentInterval` | timespan | `12:00:00` | |
| `ReclaimOrphanedContentEnabled` | bool | `true` | Keep it on: without it, deleted files' bytes stay. |

<!--#endif-->
## Beyond the sections

### Not configurable

Constants in code; to vary one per environment, promote it to an options class with a validator.

| Behaviour | Value | Where |
|---|---|---|
| Outbound HTTP | 10 s per attempt, 30 s in all, 3 retries of safe verbs | `AddOutboundHttp`, [Shared mechanisms](../architecture/shared-mechanisms.md#outbound-http) |
| `Cache-Control` on reads | `private, no-cache` | `CacheHeaderExtensions` |
| Readiness checks | the database, the shutdown state | `HealthEndpoints` |
| Largest `search` | 100 characters | `SearchTerm.MaxLength` |
| Largest cursor | 512 characters | `Cursor.MaxEncodedLength` |
| Page size, sort fields | per feature | each feature's `ICollectionPolicy` |
| <!--#if (localAuth)--> |
| Refresh token | 32 random bytes, SHA-256 hash | `RefreshTokenIssuer` |
| <!--#endif--> |
| <!--#if (todoLists)--> |
| Items per list, tags per item | 500, 20 | `TodoList.MaxItems`, `TodoItem.MaxTags` |
| <!--#endif--> |
| <!--#if (files)--> |
| Largest file | 5 GiB | `FileSize.MaxBytes` |
| <!--#endif--> |
| <!--#if (tagging)--> |
| Used-tag list cache | 1 minute | `UsedTagsCache.Lifetime` |
<!--#endif-->

### Standard ASP.NET Core keys

| Key | Notes |
|---|---|
| `Logging:LogLevel:*` | Levels per category; the output is JSON on the console. |
| `AllowedHosts` | Host filtering; `*` by default. |
| <!--#if (localAuth)--> |
| `ASPNETCORE_ENVIRONMENT` | `Development` loads `appsettings.Development.json`, serves OpenAPI and Scalar, migrates at start-up and allows the identity seed. |
| <!--#endif--> |
| <!--#if (!localAuth)--> |
| `ASPNETCORE_ENVIRONMENT` | `Development` loads `appsettings.Development.json`, serves OpenAPI and Scalar and migrates at start-up. |
| <!--#endif--> |
| `ASPNETCORE_HTTP_PORTS` | `8080` in the container. Do not also set `ASPNETCORE_URLS`, which wins. |

### Standard OpenTelemetry variables

Read by the SDK once `OpenTelemetry:Enabled` is on; [observability](../features/observability.md#export)
says what each sets and what never to set.

| Variable | Notes |
|---|---|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | The collector for the logs, traces and metrics; `http://localhost:4317` when unset. |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `grpc`, the default, or `http/protobuf`. |
| `OTEL_EXPORTER_OTLP_HEADERS` | Headers each export sends, such as a collector's key. |
| `OTEL_SERVICE_NAME` | The service name; the host's assembly name when unset. |
| `OTEL_RESOURCE_ATTRIBUTES` | More resource attributes; a `service.instance.id` here replaces the machine name. |
| `OTEL_TRACES_SAMPLER`, `OTEL_TRACES_SAMPLER_ARG` | The sampler; every trace, a child following its parent, when unset. |
