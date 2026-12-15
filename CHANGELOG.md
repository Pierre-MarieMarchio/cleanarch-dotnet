# Changelog

All notable changes to this template are recorded here. Versions are
[Semantic Versioning](https://semver.org/spec/v2.0.0.html) numbers whose major is the newest .NET the
version generates: from 10.0.0 on, a major changes the .NET lines a project can be generated on, and
1.0.0, on .NET 10, comes before it.

From 1.0.0 on, release-please writes each version's entry from the conventional commits merged into
`develop`: a `feat` is a feature, a `fix` a fix, and a `!` or a `BREAKING CHANGE` footer lands under
the version's breaking changes. The section after the first entry describes 1.0.0 as a whole.

**What counts as notable in a template**, since it is cloned rather than referenced: anything that
changes the *generated* project — a layer's shape, a convention the architecture tests enforce, a
configuration key, a default that affects security or deployment. A change invisible to someone
starting a new project is a `refactor`, `test`, `build` or `ci` commit, and stays out of this file.

**What "breaking" means here**: `Src/` is a starting point, not an API, so it cannot break a caller.
A breaking change is one whose adoption in an existing project derived from this template requires
manual work — a renamed configuration section, a moved namespace, a new mandatory setting — and it
can come in a minor version, under its breaking changes. The project's tool is the exception: its
project file, code templates and commands break only at a major.

## [10.2.0](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/compare/v10.1.0...v10.2.0) (2026-12-15)


### Bug fixes

* **launcher:** give the web schema check an absolute reference ([#251](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/251)) ([39f3a6b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/39f3a6beaf0b552bb494bd6610b1339baa13d4e1)), closes [#250](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/250)

## [10.1.0](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/compare/v10.0.0...v10.1.0) (2026-12-15)


### ⚠ BREAKING CHANGES

* **auth:** POST /auth/confirm-email and POST /auth/resend-confirmation-email answer 410 with code auth.emailConfirmation.retired and do nothing. RegisterResponse carries registrationId. The error code auth.confirmEmail.invalid is gone; auth.registration.invalid (400), auth.registration.signInRequired (403) and auth.registration.alreadyRegistered (409) are new. ConfirmEmail and ResendConfirmationEmail use cases are removed, along with IEmailTokensService.IssueEmailConfirmationAsync and ConfirmEmailAsync, AccountsService.RegisterAsync, AccountRegistrationOutcome and AccountsErrors.InvalidEmailConfirmation. IAccountsService gains CreateConfirmedAsync; IExternalLoginsService.ProvisionAsync returns an AccountCreationOutcome; IAccountEmailFactory.CreateConfirmation becomes CreateRegistrationCode, and it and CreateAlreadyRegistered take an optional language; RegisterEmailTemplate becomes RegistrationCodeEmailTemplate. ExternalAccountLinkDecision.Refuse is gone. A client registers, then verifies the mailed code. ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **auth:** the settings EmailConfirmation:ConfirmEmailUrl and IdentityTokens:Lifespan, the variable CONFIRM_EMAIL_URL of docker-compose.yml and .env.example, and the types EmailConfirmationOptions and IdentityTokenOptions are removed; a value still set is ignored. UserManager no longer has a Default token provider, so GenerateEmailConfirmationTokenAsync throws. ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))


### Features

* **auth:** purge dead registrations and unconfirmed accounts ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **auth:** store pending registrations behind a mailed code ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **auth:** bound a session from its sign-in when configured ([#246](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/246)) ([b16f931](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/b16f931fd812faf1423c96e60a2a254324e8da65)), closes [#242](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/242)


### Bug fixes

* **auth:** announce every account deleted on someone else's behalf alike ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **auth:** create an account only once its address proves a mailed code ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **auth:** drop the settings only the confirmation link read ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **auth:** replace an unconfirmed account at the seeded admin address ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **docs:** keep the registration upgrade's API steps under the API ([#249](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/249)) ([dfbe37e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/dfbe37ebbb84d8d4f56ead63c8cb54c680b32cf1))


### Documentation

* **auth:** describe registration by mailed code ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))
* **auth:** list the address-changed mail among the account mails ([d713a0a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d713a0a96755d7b2190fef52576233284db0bb08))


## [10.0.0](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/compare/v1.0.0...v10.0.0) (2026-12-08)


### ⚠ BREAKING CHANGES

* **presentation:** renamed options classes (ProblemTypesOptions, SecurityHeadersOptions, OpenTelemetryOptions), AddSecurityHeadersOptions, SecurityHeadersRegistration and SecurityHeadersValues; section names are unchanged.
* **auth:** the refresh-token row is RefreshTokenRecord, configured by RefreshTokenRecordConfiguration, and CachedSigningKeys is nested in SigningKeyDirectory; the RefreshTokens table and the configuration section names are unchanged.
* **launcher:** the aggregate add feature writes takes its fields as one <Aggregate>Content record in its constructor, Create, Rehydrate and Update. An aggregate generated before keeps a parameter per field; add field refuses its changed members until it is rewritten as docs/guides/upgrading.md says, and over seven fields S107 fails its build.
* **api:** in the OpenAPI document of `POST /api/v1/files/uploads` the form field is `file`, an array of binary parts, where it was `File`, one binary part, so a client generated from the document sends the new name and type. The statuses and errors are unchanged for no part, two parts and a part under another name; a form holding the `file` part and a part under another name is accepted, where the count of the raw form refused it.
* **auth:** confirming an email address now ends every session of the account, its refresh tokens included, and records SecurityStampRotated. IEmailTokensService.ConfirmEmailAsync returns the confirmed account's id, or null, instead of a bool, and no longer rotates the stamp: an adapter written against the port must return the id and leave the rotation to the use case.
* **auth:** an access token stops working when its session ends, by logout, logout-all, the session list, a credential change, a replay or an administrator's lock, instead of at its expiry. A client that kept using its access token after logout-all now receives 401 and must sign in again. Each authenticated request reads one more row, the session family, by primary key.
* **auth:** CredentialInvalidationPolicy is no longer static; inject it and call InvalidateAsync(userId) or InvalidateOtherSessionsAsync( userId, currentSessionId). An ISecurityStampService implementation is required. ISessionTokensService.RotateRefreshTokenAsync answers RefreshTokenRotation.Replayed instead of revoking on a replay, and SessionTokensService takes neither ISecurityEventLog nor ILogger.
* **auth:** public types move namespace. AppUser and AppRole move from AppTemplate.Infrastructure.Auth.Features.Accounts.Rows.Models to AppTemplate.Infrastructure.Auth.Common.Identity. ReAuthenticationPolicy, CredentialInvalidationPolicy, PasswordInputPolicy and SelfAdministrationPolicy move from AppTemplate.Application.Auth.Features.Accounts.Model.Policies to AppTemplate.Application.Auth.Common.Policies. LoginOutcome moves from AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.Login to AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens. AccountsErrors.ReAuthenticationRequired, MissingCurrentPassword, IncorrectCurrentPassword, MissingTwoFactorCode, InvalidTwoFactorConfirmationCode and AccountLockedOut move to AppTemplate.Application.Auth.Common.Errors.ReAuthenticationErrors. IReAuthenticationService.VerifyTwoFactorCodeAsync becomes ITwoFactorService.VerifyCodeAsync, and IAccountAdministrationService.DisableTwoFactorAsync is removed in favour of ITwoFactorService.DisableAsync.
* **composition:** a project that takes the newer ApplicationModule.cs, an infrastructure module or a host composition deletes what the convention now registers: each Add<Feature>() method, the AddFeature helper and each AddDomainEventConsumer line of ApplicationModule.cs; each services.Add<Feature>() line, AddPurgeExpiredIdempotencyKeys, AddOrphanedUserDataSweep and AddExternalIdentity of a host, which calls AddApplicationModule(configuration) once; each TryAddScoped or AddScoped of an adapter folder class, each AddScopedTracker line and AddExternalIdentityPersistence of an infrastructure module, which ends with AddAdapters; each Add<Feature>Jobs call of BackgroundJobsModule, whose method becomes an IFeatureJobs class. A consumer or an erasure policy left registered by hand runs twice. See docs/guides/upgrading.md#a-project-that-registers-each-feature-by-name.
* **composition:** the add event and add setting reports take no configured flag, and a copied report.txt that names it is refused. The add feature template OrphanedUserDataSweepJobsExtensions.cs.txt is now OrphanedUserDataSweepJobs.cs.txt, and a copy under the old name is refused. add feature and add event refuse a project whose modules still register each feature by name.
* **composition:** the Add<Feature>() methods, AddExternalIdentity, AddExternalIdentityPersistence, AddPurgeExpiredIdempotencyKeys, AddOrphanedUserDataSweep and AddDomainEventConsumer are gone: a host calls AddApplicationModule(configuration). AddFileJobs, AddReminderJobs, AddAuthMaintenanceJobs, AddMaintenanceJobs and AddOrphanedUserDataSweepJobs become IFeatureJobs classes that AddBackgroundJobs finds. A line a project wrote by hand for an adapter or a consumer stays harmless for an adapter, which the convention then skips, and registers a consumer twice: delete it.
* **composition:** AppDbContext has no DbSet and no schema constant of a feature. A feature generated before this version keeps working while the project keeps its AppDbContext.cs. On taking the new one, its configuration declares `internal const string Schema = "<schema>";` and passes it to ToTable, its queries, repository and store read context.Set<<Feature>Record>() for context.<Features>, and TestDatabase writes its schema as a literal. add feature from this version refuses a context that does not call ApplyConfigurationsFromAssembly. docs/guides/upgrading.md says the same.
* **persistence:** AggregateTracker's constructor takes the version as an expression and a writer. A feature generated before this version keeps its own tracker and compiles while it keeps its copy of AggregateTracker.cs; on taking the new one, its tracker passes mapper.WriteTo as a second argument, `(record => record.Version, mapper.WriteTo)`, and its FlushTo override can go.
* **composition:** a project derived from the template moves the registrations of each host's Program.cs into <Host>Composition.cs and drops the host copies in the architecture tests' HostComposition.
* **api:** the request entry moves from the category AppTemplate.Api.Common.Observability.RequestLoggingMiddleware to Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware, and its message from "{Method} {Path} responded {StatusCode} in {ElapsedMilliseconds}ms (traceIdentifier ..., trace ...)" to HTTP logging's "Request and Response:" block (Method, PathBase, Path, StatusCode, Duration); the trace identifier and the trace id move to the scope as RequestId and TraceId. Dashboards and alerts that match the old category or message must follow; the fields keep their meaning.
* **configuration:** appsettings.json loses every default its options class already gives; a project that kept them keeps working, and upgrade-report does not list them as retired.
* **app-host:** under the app host the API, the database, Mailpit and the object store no longer answer on Compose's ports, but on the ones the dashboard shows, and the database keeps its data between runs.
* **app-host:** the hosts' Development values follow compose (see "Development now"), and under the app host every setting the app host no longer gives comes from appsettings.Development.json.
* **observability:** the OpenTelemetry section keeps only Enabled; start-up refuses the other keys, whether set in a file or as OpenTelemetry__*.
* **user-data:** a project whose shared aggregate was generated before this change, or whose reaction came from an owner feature then, has no SharedAuthorErasurePolicy: copy it into Persistence/Features/OrphanedUserData/Adapters/Policies/ and register it as SharedAuthorErasurePolicy<AppDbContext> in PersistenceModule with AddOrphanedUserDataFeature, as a newly generated tree does (upgrade-report lists both). The first sweep after that erases the deleted authors existing rows still hold. A project with its own IAuditable records without an OwnerId sees them swept too. The auditing interceptor no longer stamps a save whose only changes clear CreatedBy or LastModifiedBy.
* **reminders:** the Reminders table gains the index IX_Reminders_OwnerId_DueAt; an existing project runs dotnet cleanarch migrations add <Name> after taking this change. A fired, cancelled or failed reminder older than the retention is now deleted and answers 404 reminder.notFound; raise
* **user-data:** IDeletedAccountDataPolicy is now IUserDataErasurePolicy, and its ListDataOwnerIdsAsync takes the id to start after and a page size. A feature written by hand renames the interface and pages its owner query, with ToOwnerIdPageAsync over the owner ids; a generated feature's queries take the same change by hand. IUserAccountDirectory gains FindMissingAsync, so an implementation outside the template adds it. ApplyAsync no longer checks that the account is gone: a caller other than the sweep checks it first.
* **user-data:** the switch Jobs:Maintenance:SweepDeletedAccountsDataEnabled is now Jobs:Maintenance:SweepOrphanedUserDataEnabled; rename the key in appsettings files and the environment, or the sweep runs with its default. AddDeletedAccountSweep and AddDeletedAccountSweepJobs become AddOrphanedUserDataSweep and AddOrphanedUserDataSweepJobs, and the namespace Features.DeletedAccounts becomes Features.OrphanedUserData. The lease changes name, so an instance on the old version and one on the new can sweep at the same time during a rolling deployment; an owner one of them fails on is logged and retried at the next pass.
* **reminders:** ReminderNotification is (OwnerId, RecipientEmail, RecipientLanguage, TodoItemId, TodoItemTitle, DueAt); SentReminderNotification carries RecipientLanguage and TodoItemTitle; ITodoItemQueries gains GetSummariesAsync, which takes and keys its summaries by OwnedTodoItem (OwnerId, TodoItemId). The reminder mail's subject and wording change, and every mail template's markup moves from a <div> to a <table>: carry a customised template over.
* **reminders:** IReminderRecipientDirectory and ReminderRecipient are removed; delete Features/Reminders/Composition from each host and its registration, and carry a changed copy into the module's IUserAccountDirectory adapter. ReminderNotification carries RecipientEmail and RecipientName. AppUser and ExternalIdentityRecord gain a Language column: add a migration to each context (dotnet cleanarch migrations add AddAccountLanguage --context auth, then AddExternalIdentityLanguage).
* **hosts:** the account directories and audit actors leave the hosts' Composition/ and Common/Security/ folders. A project that changed its copy carries the change into the module, deletes the host files (upgrade-report lists them), and a worker calls AddBackgroundAuditActor() instead of registering its own actor.
* **load:** "Load smoke (non-blocking)" leaves ci.yml and becomes "Load smoke" in load.yml; on GitLab, load runs only once a pipeline schedule is created under Build > Pipeline schedules.
* **gate:** the Hygiene, Vulnerable packages and Compose manifest jobs are gone from ci.yml, and hygiene, vulnerable-packages and compose from the GitLab pipeline; a project's branch rules drop them.
* **gate:** the Docker image job is gone from both pipelines; a project whose branch rules require "Docker image" (GitHub) or the docker job (GitLab) drops that requirement.
* **compose:** the .NET services of docker-compose.yml have no healthcheck, so a service of your own that waits on one with
* **docker:** the hosts' image has no shell, no package manager and no wget; a script that ran a command inside the container, or a probe that called wget there, needs another way, such as an HTTP probe on /health from outside.
* **docker:** src/Presentation/<host>/Dockerfile is gone. Build an image from the root with docker build --build-arg PROJECT=src/Presentation/<host folder> . and point any script that named a host's Dockerfile there. The image has no HEALTHCHECK: probe /health from whatever runs the container.
* **auth:** login/external requires nonce, unless the provider's RequireNonce is false, and refuses a token whose nonce claim is not its SHA-256 or that was already presented. The IExternalIdentityVerifier port and SignInWithExternalProviderCommand take the nonce, null when the client sent none.
* **mcp:** ProblemResponse, ProblemDetailsNormaliser, ProblemTypes, ProblemTypeOptions and the exception handler move from the API's Common/Errors to AppTemplate.Presentation.Core.Http.Errors, and ErrorMapping.StatusCodeFor and TitleFor become ErrorStatuses there. RateLimitingOptions, the per-address limiter and ResponseContentSecurityPolicy move to AppTemplate.Presentation.Core.Http.Security, as do SecurityHeaderOptions, SecurityHeaderValues and AddSecurityHeaderOptions from Presentation.Core's Common/Security. AddApiProblemDetails becomes AddProblemDocuments, AddApiSecurityHeaders and UseApiSecurityHeaders become AddSecurityHeaderOptions and UseSecurityHeaders, and the portal's AddPortalSecurityHeaders and UsePortalSecurityHeaders are removed.
* **mcp:** under external auth the MCP server requires Mcp:ReadScope or Mcp:WriteScope in a token's scope or scp claim; a token holding neither reaches no tool.
* **presentation:** ReverseProxyOptions moves from the API's Common/Security to AppTemplate.Presentation.Core.Http.Security, and AddApiForwardedHeaders/UseApiForwardedHeaders become AddTrustedForwardedHeaders/UseTrustedForwardedHeaders.
* **auth:** Jwt:RequireHttpsMetadata is no longer read, and JwtOptions.RequireHttpsMetadata is removed; drop the key and the JWT_REQUIRE_HTTPS_METADATA variable from a deployment.
* **api:** Error.ToActionResult() without an HttpContext is removed; pass the request's HttpContext, as controllers do.
* **auth:** AddSessionTokens no longer registers the JWT bearer scheme nor the default schemes; a host composed by a team that reads bearer tokens registers the scheme itself, as the API does. The 401 and 403 of the local bearer scheme carry the type ProblemTypes:BaseUri followed by their code instead of https://httpstatuses.io/{status}. The portal's CookieSession takes a SessionTokenVerifier instead of IOptionsMonitor<JwtBearerOptions>.
* **api:** a problem the framework writes, such as a 404 for a route that matched nothing, a 405, a 415, or under external authentication a 401 or a 403, now carries the type ProblemTypes:BaseUri followed by its code instead of an RFC 9110 link.
* **auth:** the MCP server and the worker no longer read Jwt:*; remove the signing key and the other Jwt settings from their deployment.
* **auth:** AddAuthModule is replaced by AddAccountsCore and AddSessionTokens; a host composed by a team calls the halves it needs, both to sign callers in. ISessionTokensService.IssueAccessTokenAsync is now IAccessTokenIssuer.IssueAsync, and IssuedAccessToken moves with it to the Sessions.Ports.AccessTokens namespace.
* **idempotency:** a key reused with a different query string or Content-Type answers 409 idempotency.keyReused instead of a replay. Keys stored before the upgrade carry the old fingerprint: a retry of a key in flight across the upgrade answers 409 once, until Idempotency:Retention passes.
* **todo-lists:** POST /api/v1/todo-lists/{todoListId}/items/{todoItemId}/complete on an already completed item answers 200 with the unchanged item instead of 409 domain.invariantViolated.
* **reminders:** the Location of a scheduled reminder names /api/v1/reminders/{reminderId} instead of the item's reminders; an Idempotency-Key completed before the update replays the old Location.
* **reminders:** TodoList.RemoveItem takes the instant of the removal, and TodoLists raises TodoItemRemovedDomainEvent and TodoListDeletedDomainEvent; removing an item or deleting a list now cancels the pending reminders on its items.
* **reminders:** scheduling a reminder on a completed to-do item answers 409 with the code reminder.targetCompleted; ITodoItemQueries loses ExistsForOwnerAsync for GetStateForOwnerAsync.
* **reminders:** TodoItemCompletedDomainEvent gains an OwnerId between TodoItemId and Title; a consumer of the event that builds it, and an implementation of IReminderRepository, must follow.
* **reminders:** scheduling a reminder on an item that already holds ten pending ones answers 409 with the code reminder.limitReached.
* **reminders:** the status field of a reminder can now be failed. A client that switches on status must handle the new value.
* **files:** IFileContentStore gains DeleteManyAsync, which a project with its own store implements. StoredFileDeletedDomainEvent gains an OwnerDeleted member before OccurredOn, which changes its constructor and its deconstruction.
* **files:** with the S3 provider, a MaxGrantLifetime shorter than 30 minutes, which used to cut the upload grant silently, is now refused at startup against the default Files:UploadWindow. Lower Files:UploadWindow, or Files:DownloadWindow, to at most the ceiling, or raise Files:Storage:S3:MaxGrantLifetime.
* **files:** IFileContentStore gains ReadHeadAsync(objectKey, length); a project that wrote its own content store implements it as a bounded read of the first bytes, null when the key holds nothing.
* **files:** InspectDepositedFilesCommand takes the batch size it decides; a project that sends the command itself passes a BatchSize from 1 to 500.
* **files:** a configuration with Scan: true on a category whose MaxSizeInBytes exceeds Files:Scanning:MaxScannableBytes is refused at startup. Raise MaxScannableBytes, with the daemon's StreamMaxLength, or lower the category's MaxSizeInBytes.
* **files:** names holding a format character, a leading or trailing space, or a trailing dot are refused with 400 instead of being accepted or trimmed. Clients that sent padded names must trim them. Files already stored keep loading under their names.
* **files:** with scanning disabled, a file deposited in a category absent from the configuration is now quarantined instead of released. Files released before the update are untouched.
* **files:** a category with VerifySignature true that allows a media type other than text/* the signature table does not know now fails at start. Add the type's signature to StoredFileContentPolicy, or set VerifySignature to false for that category. Files released before the update are untouched.
* **architecture:** a generated project that already calls ExecuteUpdate or ExecuteUpdateAsync on a versioned record fails its architecture tests once it takes this rule; load the aggregate and save it through the unit of work instead.
* **launcher:** a feature generated with --deletion anonymise before this version keeps its old code: dotnet cleanarch upgrade-report shows the template's new version to compare. By hand, the store's or the aggregate's anonymisation sets OwnerId to UserId.DeletedAccount, the query that lists the data owners filters OwnerId != Guid.Empty, an aggregate's Anonymise() calls EraseAuthors() and its mapper writes OwnerId, and its record implements IAuthorless as OwnerId == Guid.Empty. No column changes and no back-fill is needed: the first sweep pass after the update tombstones the rows anonymised before, and the next sweeps nothing. UserId.DeletedAccount, IAuthorless and AuditableAggregateRoot.EraseAuthors are new.
* **infrastructure:** each domain event consumer runs in a dependency injection scope of its own. A consumer that relied on state staged by an earlier consumer of the same event, on the same context, no longer sees it, and must load what it needs. DomainEventDispatcher takes an IChildScopeFactory, and SweepDeletedAccountDataCommandHandler an IIsolatedRegistrationRunner; a host that serves both requests and background jobs in one process registers an IChildScopeFactory that opens a background scope from a background one, as the API's ApiChildScopeFactory does.
* **client:** a desktop or WebAssembly app that called another host through the API client no longer sends it the token; it uses its own HttpClient for that host.
* **api-client:** SessionStore is asynchronous and stores strings: open(id, value, expiresAt), find(id) and end(id) return promises, and the session logic no longer lives in it. A project that wrote its own store adapts it to this shape and passes it as the store option of serverSessions or providerSessions. The server also reads a sign-in body of 64 KiB at most, answering 413 past it, and gives up on an API silent for five minutes, answering 504; timeout and onError change the second.
* **auth:** access tokens issued before the update carry the stamp, not its fingerprint, and are refused once; callers refresh to get a new one. A team that used Identity's Email or Phone token provider registers it again with AddTokenProvider.
* **auth:** every access key now expires, within AccessKeys:MaximumLifetimeInDays (90 days by default); a request beyond it is refused with 400 request.validationFailed on expiresAt. A key stored without an expiry expires at its creation plus that maximum, with no migration. A password reset or an administrator's lock revokes every access key of the account. expiresAt is no longer nullable in AccessKeyResponse and CreatedAccessKeyResponse.
* **auth:** the status of auth.account.reAuthenticationRequired moves from 403 to 401 with WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age=300. A client of the project that branched on 403 for this code branches on the header instead; a client that refreshes on every 401 must exempt this one.
* **auth:** the current password sent to re-authenticate, to arm the second factor or to change the password now counts against Identity's lockout, like a wrong password at sign-in, so Identity:LockoutMaxFailedAccessAttempts failures lock the account for Identity:LockoutDurationInMinutes, and those routes answer 403 auth.account.lockedOut to a locked account; change-password and two-factor/confirm gain that response. A password stored under older hashing parameters is hashed again when it is checked there, which rotates the security stamp as at sign-in: the caller's access token ends and the client refreshes it. An account without a password can request an email change within five minutes of signing in. ITwoFactorService.ConfirmSetupAsync and DisableAsync and IEmailTokensService.IssueEmailChangeAsync no longer take the current password, and IReAuthenticationService.VerifyPasswordAsync returns a ReAuthenticationStatus. No migration.
* **auth:** re-authentication and the second factor now count against Identity's lockout, so Identity:LockoutMaxFailedAccessAttempts failures, of a password or a code alike, lock the account for Identity:LockoutDurationInMinutes. A stolen session can lock its holder out on purpose; the refresh checks the lockout, so the thief loses the session too. An authenticator code is accepted once. TwoFactor:MaxChallengeAttempts is no longer read, and nothing refuses it at start: remove it, the lockout settings replace it. No migration: a challenge issued before the upgrade reads as invalid, and its holder signs in again.
* **auth:** DELETE /api/v1/auth/passkeys/{credentialId} is replaced by POST /api/v1/auth/passkeys/{credentialId}/remove, whose body carries currentPassword and twoFactorCode. passkeys/register, access-keys, two-factor/disable and change-email accept twoFactorCode, which an account with the second factor armed must send; two-factor/disable and change-email no longer require currentPassword in the body, the policy names it when it is missing. DeleteMyAccountCommandHandler.RecentAuthenticationWindow is gone: ReAuthenticationPolicy.RecentSignInWindow replaces it.
* **auth:** an access token issued before this change carries no auth_time, so an operation that asks for a recent sign-in asks once to sign in again. ICurrentAccessToken is removed; a team implementation of it is deleted and a use case that read IssuedAt reads ICurrentSession.AuthenticatedAt.
* **email:** CurrentLanguage.Current, Tag, Default and UseRequestLanguage are gone (take ICurrentLanguage); the account mails of Register, ResendConfirmationEmail and RequestPasswordReset are queued after the answer; outside Development, http mailed links and AllowInsecureTransport: true under Email or Files:Storage:S3 stop the host at start; the SMTP settings move under Email:Smtp and Postmark's under Email:Postmark, an old key stopping the host and naming the new one (docs/guides/upgrading.md holds the table); IEmailSender.SendAsync and IBackgroundEmailSender.Enqueue take an EmailMessage with a text part, and a template placeholder given no value throws.
* ErrorType.TooManyRequests is removed; a project that used it maps its own error to 429. IAccountEmailFactory is synchronous: its methods are CreateConfirmation, CreatePasswordReset, CreateEmailChange and CreateAlreadyRegistered, with no CancellationToken. Files:OrphanSweep (PageSize, MaxPagesPerPass, 500 each) sets the orphan sweep's budget; a project that built ReclaimOrphanedContentCommandHandler by hand passes IOptions<FilesOptions>.
* **aspire:** move the app host to Aspire 17's packages
* a generated project with the app host moves it from src/AppHost/<Initials>.AppHost/ to src/AppHost/, as the upgrade guide says.
* a generated project ships five decision records, numbered 0001 to 0005, in place of the forty-one it carried; links to the removed records now point at the pages that hold their reasons.
* **template:** `dotnet new cleanarch-presentation` refuses `--agent-files`; leave it out.
* a generated project's root folders are src, tests and tools. A project generated from 1.x moves its own Src, Tests and Tools, and rewrites the paths that name them, as docs/guides/upgrading.md says.
* a generated project no longer ships Tools/Tasks.cs nor its generators; run dotnet cleanarch <command>.
* a generated project's first step is `dotnet tool restore` then `dotnet cleanarch bootstrap`, no longer `dotnet run Tools/Tasks.cs bootstrap`, and that bootstrap no longer installs CleanArch.Cli.
* **web:** `pnpm api` needs `dotnet cleanarch` on the path and no longer writes packages/api-client/openapi/document.json.
* **launcher:** `dnx CleanArch.Create -- web-app`, `-- web-package` and `-- presentation` no longer exist. Run `dotnet cleanarch add web-app`, `add web-package` or `add presentation` in the project instead.

### Features

* **api-client:** keep server sessions in a store the server is given ([90b3ca3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/90b3ca3ee659ab551092d2156114704067ff96cb))
* **auth:** answer a stale sign-in with RFC 9470's step-up 401 ([630d7b3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/630d7b3ed7613a10d537a651fc5f8164a43c127f))
* **auth:** bound access keys and revoke them on account takeover ([2ff69c3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/2ff69c3e911e3b1a50e3dba90cafa34d387b28aa))
* **auth:** encrypt the Data Protection key ring with a certificate ([674e842](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/674e8421b2c35add9642280d0d888d34911c345b))
* **auth:** guard sensitive operations with one re-authentication rule ([6295ee5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/6295ee537b8a9f9e9148cc5eb4599e12fb7bb19f))
* **cli:** add fields through the code templates a feature was written from ([e9c28be](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e9c28be1e4fe53ed94ff39e3a7736912df283d6f))
* **cli:** check what a change touches ([6ead303](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/6ead3034040d8cfbbff114860d056af71cbc424b)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **cli:** close a launched process's input when a step asks it ([145cadf](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/145cadf63ca7b2242878fd4093775bb05352ae68)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **cli:** copy a generator's templates into the project ([ed860f4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ed860f453cd42164087012d55e89c04ea419292c))
* **cli:** copy add use-case's code templates with templates copy ([7645a2a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7645a2a3d09b3311d80ff88dfa718c7945e62368))
* **cli:** copy the code templates of add event ([15344ed](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/15344ede2f9d27f1bc170681cc364df83179fb94))
* **cli:** copy the code templates of add setting ([5471e94](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5471e94d7b0ea2a67623571f1a2cd6ced27a7c26))
* **cli:** create the projects and apps a scaffold.json describes ([5fe297b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5fe297bc2a1f3a6775af732c9a8fe0dfb85a9c90)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **cli:** hold the coverage floor inside the tool ([87906e1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/87906e167a7fd2081ff3686840b6ea55b1348a1f)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **cli:** join presentation projects and web apps as their README lists ([7b6950e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7b6950e8e652777466971357c865e56274768f35)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **cli:** leave the web schema out of openapi with --no-web ([c377abb](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c377abb51f3a008ad49ce9c64df7d735abf5b706)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **cli:** let a project override a generator's report ([5c232d6](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5c232d697273dcf26604368b1d30ab3392c06825))
* **cli:** let a project override add use-case's code templates ([cb491dc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/cb491dc357ec340ac6bac7b905e9c538eb5ff14d))
* **cli:** let a project override the code templates of add event ([6aa3986](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/6aa398623d29bc3473563267c9b9353c322abcad))
* **cli:** let a project override the code templates of add setting ([3d7b9b5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/3d7b9b5ff7d8bd72de12368cca132e19d995793c))
* **cli:** let a project without authentication copy code templates ([e3ce0b5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e3ce0b53b4a2fb3930b7de67346dd829ce7fb37b))
* **cli:** let a starter drop a package its template declares ([ffdeb98](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ffdeb98423b17ad0c8db17410368a4551b1e49ba)), closes [#219](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/219)
* **cli:** pair root folders cased otherwise in upgrade-report ([146b21b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/146b21b23ce1daadedaa7c2d3483823525624daa)), closes [#364](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/364)
* **cli:** report what a newer template version changes ([9866d62](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9866d621b62dc5b9db79fc1fc01d94d10264d8b0)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **cli:** run an addition's join and scaffold steps in the tool ([6c592c1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/6c592c1387fae908fdf66185c7064894d85b68f9))
* **cli:** run no script of Tools/ in verify outside the template ([5de990a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5de990a52b91b570a18e9035f11615f44264c65a))
* **cli:** run the generators' steps as the tool's own commands ([ca19a7d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ca19a7de8ea4463ab6ca8310de65ebf5a05fd57b))
* **cli:** total the test reports with test --summary and --reports-only ([da4972b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/da4972bdb8376ffb0a8fcc02b19600ce9f7dd0a5))
* **cli:** warn when the tool changes a template the project overrides ([714bd2d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/714bd2d57c6de5704ad4f2b9a8463f79c019d8f1))
* **cli:** write a use case's parameters one per line ([c5232c5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c5232c58c505dc947028d7c5b8ec81ddd9e2e31b))
* **cli:** write add feature's files from the project's code templates ([915ebb5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/915ebb573660362d623f7d390622c192bd08fd3b))
* **cli:** write and check the documentation index ([49ec1d8](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/49ec1d862dc90cea0f0655ce60e70fa6643f93ef)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **files:** make the upload and download windows settings ([5c9c978](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5c9c978cdced884f44dae133e5a2111ba73439ef))
* **files:** reclaim a deleted account's content in batches ([9c7abaf](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9c7abaf214373e9dfcc1b3830d31a5657935e54f))
* **files:** size the inspection batch and serve its order by the index ([96912e7](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/96912e76533b91b1127013d72da9f3f340fc71f9))
* **items:** complete an added item with dotnet cleanarch add ([55067ca](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/55067caffe299ec31b91f148efa31a46b88323ea)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* keep a project on its .NET line and number versions after .NET ([#73](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/73)) ([3136104](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/31361041b8d2a7e1019af74884718f23b9b5d6f8)), closes [#70](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/70)
* **launcher:** create projects only, leave additions to the tool ([15ac4e5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/15ac4e50d7eab0a24ce7143243864c7439affd31)), closes [#360](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/360) [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **launcher:** name the code a generated feature can shed on upgrade ([aeff26b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/aeff26b87fc137b543e99177441d417e074b9aae)), closes [#202](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/202)
* **launcher:** name the events a removed feature leaves unconsumed ([29cd23c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/29cd23cad1a908b0ec097aab50a9a781bcf96b72)), closes [#201](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/201)
* **launcher:** name the project after its folder and generate there ([9bd92dd](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9bd92dd5e3fe824965d8399543118ec193b7517b)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **launcher:** pass an aggregate's values as one record ([c18360a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c18360a16d0d5fd64660270114f6395f05245eaf))
* **observability:** trace and time each domain event consumer ([57e49c4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/57e49c425882cae46318a2d32adae703fa851917))
* **observability:** trace SQL in every host from the persistence module ([95ce6cc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/95ce6cc2bed663afa4a147c884c789577b676dbc)), closes [#141](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/141)
* pin dotnet cleanarch at generation and restore it first ([ee6d759](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ee6d75995abde27eb77dc4cebd7cc0582281ac1d))
* **reminders:** purge settled reminders after a retention ([42f72dc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/42f72dc4f764ddb9e27840c7150b9e82f181eb23)), closes [#130](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/130)
* **reminders:** read one reminder by id, and point the schedule at it ([89b8686](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/89b8686cc83e95b423c9cb849ea0d0c83c9ebdc7)), closes [#136](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/136)
* remove Tools/Tasks.cs and its generators from the project ([f0d02a3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/f0d02a37c3d4e1bdaa0cd5e910089f6261a578b0))
* **template:** choose the code host at generation, GitHub or none ([#33](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/33)) ([a2b4410](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a2b44109db445ec171f69abcdaa3981d4021e6aa)), closes [#10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/10)
* **template:** give a GitLab project its merge request and issue templates ([d12cf4c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d12cf4c8930326a30fb000b0ac2b125baf8c7c1b)), closes [#10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/10)
* **template:** give a GitLab project the gate ci.yml runs ([9e2fec3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9e2fec397b70ba9c5595c7f6d2d84f8cb0477c37)), closes [#10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/10)
* **template:** keep a GitLab project's dependencies current with Renovate ([#47](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/47)) ([71bca4a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/71bca4a3a7675389cb5073b07a44749e946a0d89)), closes [#10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/10)
* **template:** offer example lines in the project section of AGENTS.md ([dfccaea](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/dfccaea0681377f52e04c1f8ab9ce9d76d253dcd))
* **template:** offer gitlab as a --code-host value ([#48](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/48)) ([dde62f2](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/dde62f2d0457223201afc4aa0b0d837094841212))
* **template:** release a GitLab project on a tag ([#45](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/45)) ([2ddd5b6](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/2ddd5b612a307c094802788feaa893c10332f297)), closes [#10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/10)
* **template:** run a GitLab project's image, stack and web jobs ([#41](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/41)) ([4427a82](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/4427a824bd0451d2982d15d0fca2cf633b86e282)), closes [#10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/10)
* **tools:** lock the generated web shapes with Tools/WebLockfiles.cs ([cb0e9a4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/cb0e9a4f261125ab89738fc5bb11cf9ac12efd15)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **user-data:** erase a deleted account from shared rows' authors ([b94fb09](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/b94fb09ef67befe27c65b2ba209462b7ddec2de0)), closes [#130](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/130)


### Bug fixes

* **api-client:** cap the sign-in body the server reads at 64 KiB ([a919cf4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a919cf4574de89d75711af83bc4bf1fd853b1019)), closes [#157](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/157)
* **api-client:** relay on the path with its dot segments resolved ([addf8a3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/addf8a33f0e247e244e47421fc03b5c6aad44bb5)), closes [#157](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/157)
* **api-client:** time out and log the server's calls to the API ([feb9c73](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/feb9c730d9aa4f6549f5069c412786888f9446da)), closes [#157](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/157)
* **api:** bind the upload's file part as a collection ([e0e6d3b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e0e6d3bb6a0444451521e8f6c9010fe6ce699fe5)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **api:** bound readiness with a rate limit of its own ([ff36eb4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ff36eb48cbcc2d09c6f557e586523593fa2465f8)), closes [#150](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/150)
* **api:** declare the bearer requirement on each authenticated operation ([e1c69e2](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e1c69e21f7aea5f285f801c209b0633618695851)), closes [#149](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/149)
* **api:** give framework problems the trace id the request log writes ([7b89743](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7b8974342a239408a1008bf7a028b61a0cfc30a8))
* **api:** keep Authorization in Vary beside the Origin CORS writes ([48f1a86](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/48f1a864cbc784cb80a68e7ecfcde084dffadb5a)), closes [#151](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/151)
* **api:** negate the no-scheme checks without a Boolean literal ([ad05283](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ad0528318141abb715b94d78ab56db5b2cd67d86)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **api:** write "to-do list" in prose ([8d74cad](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/8d74cadef370a1378b8e7b7b56bd76a067e3718e)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **api:** write problems through one writer with the project's type ([1b279fc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/1b279fca17a5764cc4178100484a82f083e104bb)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **app-host:** keep the object store's data in a volume ([7cc6b92](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7cc6b92c897d9c2d9ab5b1dd5b83f534a70918bc)), closes [#147](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/147)
* **auth:** bind an external id_token to a nonce and spend it once ([5dd6d63](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5dd6d634813e22cef56448d4b516d4f8c8f4ffcd)), closes [#115](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/115)
* **auth:** carry a security stamp fingerprint in the access token ([781ae2a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/781ae2ab3ecb139a592184c16073c839b7577d09))
* **auth:** check every current password through Identity's sign-in ([3faaffb](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/3faaffb3d6593012a2f43e88d4c61fc9b1937914))
* **auth:** check the token type the external bearers expect ([8b7b47c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/8b7b47cda68d0d32b6710962adfeee00298e33fc)), closes [#115](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/115)
* **auth:** confirm an email through the credential invalidation policy ([60365b5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/60365b574a3f28765f234baf4490c44761b48ed2)), closes [#198](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/198)
* **auth:** count wrong second factors against lockout, use codes once ([b8d5dbb](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/b8d5dbb59cbddc4bd7a5702f6253885cdde85da9))
* **auth:** end an access token with its session ([5d3017a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5d3017a5673278ac30a270c40a5040da9b66da80)), closes [#173](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/173)
* **auth:** fetch a provider's keys only from an https jwks_uri ([eff8089](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/eff8089464a126dd3f1ad59ae1dfa4f89eaa19ce)), closes [#115](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/115)
* **auth:** keep the signing key off the hosts that issue no session ([80ca8f3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/80ca8f39af5e206801abc1999997d02cc47e4875)), closes [#112](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/112)
* **auth:** read a recent sign-in from auth_time, no refresh renews it ([8981b22](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/8981b22cacd81af22a40fca1b24a7a6d6d71b4c2))
* **auth:** read each provider's own proof of an email address ([9973681](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9973681f96dbf2e37030d93431ed5fdb9fd769cc)), closes [#116](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/116)
* **auth:** scope the refresh cookie to the API version that set it ([6355e03](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/6355e03ed231b1537c71fc57ea34f7482f5bd97a)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **auth:** stop shipping Jwt:RequireHttpsMetadata, which nothing used ([d96497c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d96497c1adf69ae7efc41add0831c9411daf8daf)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **ci:** build the Blazor WebAssembly app's image in the web pipeline ([2f03ad7](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/2f03ad7cbfa539875d2f55d55bbf6aae70688b1e)), closes [#54](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/54)
* **ci:** give the web image job one leg per app object ([0452058](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/045205846c036d0c5e98389bfe38f760f533030e)), closes [#54](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/54)
* **ci:** write the web lockfiles from the pull request's head ([b4adac5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/b4adac5b9cd527840dcfd4c248bf0a90b3ff37f1)), closes [#223](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/223)
* **cli:** complete an addition whose folder exists, not refuse it ([9fdb3f7](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9fdb3f7bd0c5e4c0c72feccf949a163bbd9ff11a))
* **cli:** delete openapi --check's temporary folder when the build fails ([65c511c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/65c511c308c801e7e2c7348d62bfd816237f8ea1)), closes [#359](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/359)
* **client:** send the access token to the API's origin alone ([785b428](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/785b4287e08e19f78c36d35436eed026b07e4fe5)), closes [#159](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/159)
* **cli:** name a skipped test project after the run as well as before ([0fb0302](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/0fb0302829286ff0ba312b871c78ea348c4f3544)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **cli:** name dotnet cleanarch in the documentation index's notice ([5faba65](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5faba65e8c8ab921bc58162360c3d5edd8e0201a)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **cli:** name generated event and setting tests after their files ([e8e8945](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e8e894538db3290916245e28e40aa9afdfc478a8))
* **cli:** name the tool's commands in the generators' messages ([2c3139d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/2c3139db51ea429e676a5b7fa0fc1b700d68bffd))
* **cli:** name the tool's own commands in what its messages advise ([bef3a3d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/bef3a3d3f1ae5609e6ec1a46811b3aa8bd547fc4))
* **cli:** pass coverage its settings file as a full path ([36dca97](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/36dca979c6ec0ca2124accfe4faeed5e58a3eb68)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **cli:** refuse a package whose template.json cannot be read ([5f84baa](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5f84baa7015c062600bec3253fd4fe5d8d8b8ed3))
* **cli:** write the .NET client in the namespace the template gives it ([f02ef10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/f02ef1037d8b477d861c1bbb53eed3fac0c6bcd3)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **compose:** make an added portal or MCP server wait for migrate too ([d978062](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d97806262b7e0e138aaeeb5a50708d9e0c7424a8)), closes [#162](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/162)
* **compose:** migrate before every host, the API included ([10f0987](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/10f0987c26fdabef94551bbfc4c456c69297ca4b)), closes [#162](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/162)
* **compose:** migrate the database before hosts that do not migrate ([a8a3a0c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a8a3a0ce882a25e9f1ab4134bbb150f1723c59aa)), closes [#162](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/162)
* **configuration:** keep the settings files strict JSON ([008d6e1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/008d6e193270615d4dcfbd02f1e3cb3bd05192fa)), closes [#147](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/147)
* **deps:** lift cross-spawn past GHSA-ghv9-86vm-4v8m ([e250fc1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e250fc132559a66047d75e90f2ce25344cbbdc71))
* **desktop:** write the loopback redirect as the 127.0.0.1 literal ([e89f8ea](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e89f8ea9c24ac818d9416dc388ff3ee4cf5018d7)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **email:** fix the mail path from language to transport ([#176](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/176)) ([cf13f8e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/cf13f8ed1f56f0c25135e81438e1846bd04714d2))
* **email:** send through MailKit 5's SendRequest ([6bdc9b2](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/6bdc9b2e495a3963f610fe290bbbf35549a6e5e0))
* **end-to-end:** give the portal the client it signs in as ([545518c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/545518cfe2592e0eec3e30bcbf243d17cf53e090)), closes [#162](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/162)
* **errors:** strip line breaks from the request line the handler logs ([07b695b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/07b695b6cba6ead44a54da0ce326acd480dedf29)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **files:** have the disabled scanner vouch for nothing ([feb8cd1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/feb8cd19737984c6faa57019488df56152db7fea))
* **files:** load a stored file's tags without replaying input rules ([0a8ff5e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/0a8ff5e087d5eab78c63ecf4086aa80e47a4c1b9)), closes [#187](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/187)
* **files:** quarantine a declared type the signature table cannot check ([e73cf5b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e73cf5bb3e85740cd3dde0c542bcd3068d280ac3))
* **files:** quarantine a deposited file whose bytes are gone ([73b8a1c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/73b8a1c159898f1086942531f7d8c73c1fd7c538))
* **files:** refuse a scanned category larger than the scanning ceiling ([c2707e2](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c2707e2eb8541c90396bcda90e450d369bdcad44))
* **files:** refuse format characters and padded names, never rewrite ([0d2a170](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/0d2a170761eecf00e654548c7f73db7bba5f331d))
* **files:** size the S3 write timeout on the declared length ([a48deef](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a48deef2c0b06aca55d8c29156dc6803ddec0db1))
* **files:** take the quota lock in the registration's transaction ([a62399b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a62399b878b29ce92418818b4cd505fd441123ec))
* **idempotency:** survive a vanished claim and widen the fingerprint ([74ed05b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/74ed05b1415b63baf94f5bfa8c4eac3a0624d015)), closes [#128](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/128)
* **infrastructure:** give a failed transaction's events back ([ae3a6e1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ae3a6e1532d88f5f122ee78eae671009a613bebd))
* **infrastructure:** give each empty catch its reason and use Lock ([f2245bd](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/f2245bd4d4a8f6bad195229bd19e6395675cf618)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **infrastructure:** run each event consumer in a scope of its own ([20eb8dc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/20eb8dcc28991f867ee7a73891e0b8fa02e0f7a2))
* **jobs:** log a lease refusal in the lease, say a disabled pass once ([679b825](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/679b825765dcea0157688b1d3605723e57b8cffe))
* **launcher:** copy the erasure policy as its source now reads ([ab50670](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ab506705dff70f0d74efbd580b5b06323d2726ff)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **launcher:** give the records add use-case leaves to fill a member ([de492fa](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/de492fa0292383330bb454838f1e033eaa0a4bf5)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **launcher:** make --deletion anonymise converge and erase author ids ([1690fd9](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/1690fd95c2ee379bf317ef5e4c111c1ec269c63b))
* **launcher:** refuse end-to-end in the template's checkout ([ee24baa](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ee24baaca198f65af10960a5be561240f0e559c3)), closes [#200](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/200)
* **launcher:** rehydrate an anonymised row as the deleted account's ([c12df49](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c12df49a67935bd900de9830e5c9f539de166554))
* **launcher:** release an awaited port with its first consumer ([74aa8c2](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/74aa8c225550f6fd18887e669a249ea70cdf4e8d)), closes [#168](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/168)
* **launcher:** seal the weather page's class dotnet new blazor writes ([ff2694e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ff2694e1a78b5b456310d660116f5d64bbde0a01)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **load:** sign the smoke in, so its paged read runs ([7424361](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7424361743388ecc2cfddc55adec755daf65d346)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **logs:** print no secret from a record, no title from a consumer ([2d42d32](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/2d42d32cf2621563d20c1ca9f580e9b43bdf4f0d))
* **mcp:** give the failing-tools probe the constructor Sonar asks for ([d0cfe9b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d0cfe9b70ba91cf999ea7b0eeacf3b20ebfa016b)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **mcp:** give the MCP server the guards of every HTTP host ([289dffa](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/289dffa2401777b36620edf62f5016d818bf426a)), closes [#111](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/111)
* **mcp:** require the read or write scope of an external token ([66de4f5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/66de4f52a969b3b08924da9c8a29fee05ee317c9)), closes [#111](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/111)
* **persistence:** escape LIKE wildcards once, with [ under SQL Server ([dee34e8](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/dee34e8dfa7eb38a521254c32eca067ab768e1ac))
* **persistence:** keep a removed aggregate removed for the scope ([e162374](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e162374a0301f7162b8ebe3db47fe26a73c2bb90))
* **persistence:** link a provider subject only on a unique violation ([3c365c5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/3c365c5eb1626d28a1a37b5486db2d0483a1c37f))
* **portal:** drop a using two portal tests never read ([b89128a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/b89128a766090c9c9b86670899c93e6b614672d9)), closes [#114](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/114)
* **portal:** record the origin a circuit started from in security events ([34c1421](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/34c1421fd68928060796649291fbfbb16ee31842)), closes [#114](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/114)
* **portal:** test the bearer scheme only where the portal authenticates ([d7a4ee4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d7a4ee4663cd29ee11c5a791ba50f7dcdad7b5a2)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **presentation:** bring the Http folder with the first web host ([c58b42f](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c58b42f19db2295e67aeaad8a83a0f075693429c)), closes [#114](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/114)
* **presentation:** honour forwarded headers in every HTTP host ([8177d5e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/8177d5e3fef5b803f1bc2f33cb6a2252128e62a2)), closes [#114](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/114)
* **presentation:** pin Polly to the version that validates serially ([a59b4c4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a59b4c436c8b89524ecbc358afaad4a4fb380b6b)), closes [#199](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/199)
* **presentation:** place the desktop client after the Http layout line ([a4b1ef7](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a4b1ef7f808eefab799a191eb93c767142b49c75)), closes [#114](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/114)
* **release:** let the release pull request read its own release-as ([436f63a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/436f63a0bdfe08afaacf3e78c97bf53e31d3415f))
* **reminders:** cancel on completion only while the item stays completed ([72e97ac](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/72e97ac3bc46498206ea339ea125c2afbc5a3b78)), closes [#135](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/135)
* **reminders:** cancel reminders when their item or its list goes away ([c6a5819](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c6a5819e502537125aa36d25942e5035f7f7f154)), closes [#135](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/135)
* **reminders:** give a reminder up after its tenth failed attempt ([ef5ee1d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ef5ee1d649bb9536f2c6008795c59dafb0ade82f)), closes [#129](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/129)
* **reminders:** name the item and write the mail in its reader's language ([5ec53bd](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5ec53bd8e08d6a46f8e1a10829c8b06041b70cd3)), closes [#140](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/140)
* **reminders:** read an item's reminders for the owner the event names ([610cfe8](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/610cfe873292c3700e25c2d11a657074c6a6b823)), closes [#135](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/135)
* **reminders:** record a sent reminder even when the host is stopping ([e0d1f35](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e0d1f358c9e08bf89b026de4b790b0437362aac1)), closes [#129](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/129)
* **reminders:** refuse a reminder on a to-do item already completed ([d8d6cdb](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d8d6cdbe720175cf638db8e6643b4d5105e46463)), closes [#135](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/135)
* **reminders:** refuse a reminder past ten pending on one item ([424167d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/424167dea4f532683a8e236be1ae4dafda886ab8)), closes [#129](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/129)
* **stack:** let the local API believe the web apps that relay to it ([64f55d3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/64f55d3a116e1c3d922b9b6b56f972667f1b101a)), closes [#114](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/114)
* **template:** allow Configuration/Options when reminders is generated ([eccd5f8](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/eccd5f8263d91928b7ba5f2c61a072d652963625)), closes [#206](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/206)
* **template:** drop the project-file variants no source copies ([8638c82](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/8638c82f436dda814bc64f627f0259db25449c65))
* **template:** leave Avalonia's developer tools out of its starter ([9457042](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/94570427dd8c35fc2f6ce70a33e860cc68c52edc)), closes [#219](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/219)
* **template:** qualify Host so a project named &lt;X&gt;.Host compiles ([1cc2d7b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/1cc2d7b6443bfcc129b9de79198da97163d19b01)), closes [#55](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/55)
* **test:** declare the connection reference only where it is read ([933ebb4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/933ebb488549fd0a59f59270c0726a1a8f2d3e24)), closes [#225](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/225)
* **tests:** flatten the test helpers and silence probe-only rules ([5d49096](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/5d49096f59d3cfe38ee7ff5c614907f7360065b7)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **tests:** pass the token, the culture and the Guid the call needs ([d592e76](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d592e7686c2d5d3e14767d440926092075654ca7)), closes [#172](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/172)
* **todo-lists:** complete an already completed item as a no-op ([c315579](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c315579ad19850f47c4cf16ac50279394b2fbbaf)), closes [#137](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/137)
* **todo-lists:** load stored lists without replaying input rules ([07f3c12](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/07f3c12c6a81b62d0d5c7e856164a19676f99721)), closes [#131](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/131)
* **tools:** skip the launcher's scratch folders in both tree gates ([002c34a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/002c34a5db5570cbfbb3cde58c9b56f6c3825f80)), closes [#207](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/207)
* **webapp:** place the Blazor client after the Http layout line ([3e98599](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/3e98599cb5b5dcb50680ee75b79bf03fb978178f)), closes [#114](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/114)
* **web:** keep a web workspace on one Node.js version ([#31](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/31)) ([22c4e93](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/22c4e932759573faea95c6282df752fd54e0046e))
* **web:** keep Blazor WebAssembly Bootstrap files out of the dist rule ([8529d90](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/8529d900258638efbae6c2f151ac35d3a4b22d9e)), closes [#53](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/53)
* **web:** keep the nginx body-size facts to projects with the API ([9d1e52d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9d1e52de6deea9cac3ba5e264a58a03a0fd8e161)), closes [#158](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/158)
* **web:** let ng test compile an Angular starter that imports the workspace packages by .ts path ([8fd93e4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/8fd93e4d4ee76533bd6bf2029b6defcee1b50ed0))
* **web:** let nginx pass API uploads and cache one fingerprint shape ([79f21b8](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/79f21b848fd540bc682048f022250bef861aa988)), closes [#158](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/158)


### Performance

* **files:** page the file-system inventory without sorting the tree ([3245f47](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/3245f474689189ce5cf752896d24dd3985a3aa01))
* **files:** read only the head of a file whose category does not scan ([95b98a2](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/95b98a23a5710fbe47508a138d11a4af531964b2))
* **user-data:** sweep orphaned data a page of owners at a time ([450b803](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/450b80379d69413dee8d5dab26920fb312a00a05)), closes [#130](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/130)


### Documentation

* **agents:** rewrite AGENTS.md as a short brief leading into the docs ([371fb10](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/371fb108ea1a7698d19a6088e064415835b2dcd7))
* **agents:** say plainly when a project line is no rule yet ([7c8e24d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7c8e24dd87092a386a6b4c590add9a35e5ce93c8))
* **auth:** say SignInManager is why the identity module needs ASP.NET ([51c3d13](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/51c3d13bfa775710e020977eef7103a7a7b3335c)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **build:** say why SQL Server's ICU is a runtime option only ([4556522](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/4556522de96312795d2e67b164dec2a77e7418f8)), closes [#161](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/161)
* cite no API page in the guide to code templates ([e5f82a3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e5f82a372a9db3a051dc0b1306e7160d97f8ed11))
* cite the commands of dotnet cleanarch in guides and decisions ([7e49427](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7e4942739f475d7c9d505734a9eff5ca518b00a7)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **cli:** describe check, docs-index, upgrade-report and coverage ([2651267](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/2651267a104d7cf151ebfacf558102916af5a6a2)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* correct the pages the code contradicts ([34c0148](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/34c01480ce0f3d8f5da0b31dbeb81970fa39df36)), closes [#166](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/166)
* decide the code templates' key, language and vocabulary ([f1ad070](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/f1ad0702d4e69f44239fb8f1f97c921aefc8199a))
* describe the project tool as the one way to run this project ([00e5572](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/00e5572934c3f01b4f0bf38b51e73c0a7f94ddee)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* explain how a project changes the code generators write ([8711374](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/87113743e23cf5e9ee83feafd92308cc7d2c0026))
* **files:** write down what makes a store S3-compatible ([bfeda5a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/bfeda5ae26b9e4a119cd807b3a556669a6c12aea))
* hold the decisions to the code templates as built ([99664c0](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/99664c07c9af3bbad377ab36443549313df54166))
* mark code templates done on the roadmap ([a32d0a2](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a32d0a2839aee55e66423cba92e23a378bac896d))
* name every generator's flags on the maintenance page ([97c7706](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/97c7706e9f380cff5da67d71995cebae3eb1b417))
* **persistence:** write down the 409 of a replayed, committed save ([a5f85cc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a5f85cc089f28f3013cf8282e578f6eb4bff35f4))
* point the project pages to code templates ([be939bd](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/be939bd7b6a61a337623d6db140e02ead37e49ca))
* record the tool pinned at generation in the template decisions ([52fdf8f](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/52fdf8f6abd2cc66fceadf8d95df3e67c002ca71)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* say how a dependency bump reaches every copy of its version ([a973393](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a973393bc5d4f2d524411a702c045e1d7a953077)), closes [#223](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/223)
* say how to take the tool's change to a copied template ([1e8036d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/1e8036d3d48899545f48128b6563f57c1efb84d2))
* start a project with dotnet tool restore and dotnet cleanarch ([a5cd51b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/a5cd51b31b7b4d965d2223c0323018ea9d204eff)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **tagging:** fix a typo in where the shared tag rules live ([85a1c0e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/85a1c0e1be91b0b78258c07bb6b1781f8c50a1ae))
* **template:** describe the launcher's projects as they now stand ([eb9d43c](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/eb9d43cfccd60b88aa06e35552cdbd3da267c553)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **template:** name the self-test gates and the checkout's migrations ([11e66ad](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/11e66ad7287c91712a20df7e516f331e06244e07)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)
* **template:** say what proves a GitLab pipeline now that gitlab is offered ([#49](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/49)) ([4f7b7d9](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/4f7b7d96055b0a17e96f3eb2e3fd209c60085992))
* **todo-lists:** say that a write to an item answers the item ([35049fc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/35049fcb22c633978667ad2f8f3deb9c2cef83fa)), closes [#137](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/137)
* write the way out of each single-maintainer dependency ([381051a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/381051a6df85b2c0f677fb6722283ed3d03915c0)), closes [#167](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/167)


### Refactoring

* **api:** log requests with ASP.NET Core's HTTP logging ([700c0d5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/700c0d50c02e36bc14b1042a8cc1ef0a17276374)), closes [#148](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/148)
* **api:** map an error to a result only with its request ([05cb0b9](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/05cb0b92a4b8548ea37efa7260e192ba0fa84733)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **app-host:** let the machine choose the ports, keep the data ([0d1b6a0](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/0d1b6a0ecefcac162c994d28204f8c3b16b1ebc5)), closes [#147](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/147)
* **app-host:** set only what differs from the Development files ([d96a224](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d96a2247cfebe8acd5ab45e8d64d70a0c5ade398)), closes [#147](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/147)
* **auth:** compose the bearer scheme in the API, not the module ([47bc1c4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/47bc1c4f67a254223e54b9a351ac7a320464a13c)), closes [#113](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/113)
* **auth:** decide replays and stamp rotations in the application ([592e64e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/592e64ee075e86b6d2ac01803b866c8b0d2c13ce)), closes [#142](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/142)
* **auth:** keep each authentication feature to itself ([1dba9d6](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/1dba9d604eec4e3222cdf246b5b06f87c6c4975b)), closes [#142](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/142)
* **auth:** name the refresh-token row and key cache by folder ([0d840d5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/0d840d52665b149b8032e75258e1c13e58bbcd2a)), closes [#168](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/168)
* **auth:** split the identity module into accounts and sessions ([92e0cd3](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/92e0cd3d151d0284ba93ef9229df16ca09d33f17)), closes [#112](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/112)
* **composition:** apply each feature's configuration by a scan ([f6ecfd0](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/f6ecfd0d6c21a9eaa7b284cec99a993649e6fcd2)), closes [#139](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/139)
* **composition:** compose each host through its own AddServices ([c745fd1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/c745fd197ca5c29c22df6209e6b2a214da156626)), closes [#138](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/138)
* **composition:** register adapters and features by convention ([d19cc62](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/d19cc628c1635f88fb0a14e6455bb9a14aa0ae5e)), closes [#139](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/139)
* **composition:** say which registrations a project can delete ([cdbe7ad](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/cdbe7ad54bb3fec78ac2814233bf98c2d3426149)), closes [#139](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/139)
* **composition:** stop generators registering a feature by name ([78979a4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/78979a4d02ea0e5f9e0ada79ced261a1971b59c1)), closes [#139](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/139)
* **configuration:** keep in appsettings.json only what code lacks ([aa27f64](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/aa27f64f837778e2bc46bc2b4142d0ea775562f2)), closes [#147](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/147)
* **hosts:** let the modules own the account directories and actor ([85fdf1e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/85fdf1ee50e0b68ed23f09c828cd9f3fa05b5ac6)), closes [#140](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/140)
* lowercase the root folders src, tests, tools and launcher ([af2aba0](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/af2aba047f4ce5106003ce9d9ac9862ada0547b6)), closes [#364](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/364)
* **observability:** read the OTLP export from the OTEL_* variables ([82e58f5](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/82e58f55c054648059c597940d2457a566e3557a)), closes [#146](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/146)
* **persistence:** give the aggregate tracker a default flush ([53a2f94](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/53a2f941d9c0ce93cfe18f0d27aae0a6f8447c8a)), closes [#170](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/170)
* place the app host at the root of src/AppHost ([ceb036a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/ceb036a96c4aa429f5800641df3a84ffd15cd323)), closes [#69](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/69)
* **presentation:** name three options classes after their section ([848fdf1](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/848fdf1ed8c514e59dfe26dcd151f56a311589d2))
* **reminders:** reach the recipient through the account directory ([9b4e2e8](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/9b4e2e84bafd0ec0ae44498f674078497bd2479c)), closes [#140](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/140)
* remove leftovers that mislead a reader of a generated project ([cd7e463](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/cd7e46346d69a6a5961f058c92af44ef7f098cd4))
* **template:** drop --agent-files from cleanarch-presentation ([26f76a6](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/26f76a64baf43e87327089b2380c5e5b5cdc35a7))
* **user-data:** name the deleted-account sweep after orphaned data ([0fee91b](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/0fee91b59a739f2efbf7ceedd81061f7913429ec)), closes [#130](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/130)
* **web:** write the web schema from the reference the tool names ([931733d](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/931733df0b6f5c89169d2748499a5209b90cc577)), closes [#363](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/363)


### Tests

* **architecture:** refuse a bulk update of a versioned record ([bcb0e63](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/bcb0e63303098289f6cd06baa3c1e6fff037248f))


### Build

* **aspire:** move the app host to Aspire 17's packages ([30222dc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/30222dc69b34ea3cfb2faad20709eb5c47c44633))
* **compose:** probe each host's /health from outside the stack ([f0b565e](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/f0b565ede4d1c432f1697a2ad109250ff5133fda)), closes [#161](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/161)
* **docker:** build every host from one Dockerfile at the root ([2e5a5a4](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/2e5a5a446a6732cdd1efbafc4546f01d2125157c)), closes [#161](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/161)
* **docker:** run every host on ASP.NET Core's chiseled image ([e53187a](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/e53187a17ee9c0ac4cc1d2bec48138ede3493987)), closes [#161](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/161)


### Continuous integration

* **gate:** fold the docs-index check into build-test, drop two jobs ([7e7befc](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/7e7befcc5f3146eec94358ea862039c9d5d2fdd9)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **gate:** leave the image checks to end-to-end alone ([fd6fdd9](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/fd6fdd93ca7b3d386366000ed7b6ae236ec6c436)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)
* **load:** run the load smoke weekly and on demand, never on a change ([68d8239](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/68d8239a36f4a0994cfd0e6d78c9a4d3146c6b98)), closes [#163](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/163)


### Chores

* carry develop over from the previous repository ([#22](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/issues/22)) ([f450944](https://github.com/Pierre-MarieMarchio/cleanarch-dotnet/commit/f4509444181b2e0158ce94eec4b13e64055011f2))

## 1.0.0 (2026-10-22)


### Documentation

* **security:** ask a SQLite project to move to a server database before it deploys ([32b93c6](https://github.com/Pierre-MarieMarchio/Template-DotNet_Clean_Architecture/commit/32b93c6dee8d384f567039de1699a83e508a414a))

## 1.0.0: what the first release contains

### Added

- **`--database`.** A generation option naming the database a project runs on: `postgresql` (the
  default), `sqlserver` or `sqlite`; `mysql` stays refused, as its stable EF Core 10 provider cannot map
  the owned JSON entity Identity's passkeys use. A project carries its provider only, no setting
  chooses it, and none ships a migration: `bootstrap` creates each context's initial one. SQL Server
  keeps the schemas, takes its leases from `sp_getapplock` and keeps the row version as a counter the
  save stamps (`VersionStampingSaveChangesInterceptor`). SQLite is a development database: each
  feature's schema becomes a table prefix (`SchemaAsTablePrefixConvention`), leases are in process,
  `DateTimeOffset` is stored as binary at 0.1 ms, text folds ASCII case only, the API refuses to start
  outside Development, and the project has no release workflow, migration bundle or database service
  in Compose. A search lowercases both sides and compares with `LIKE` on every provider. The pages
  that name PostgreSQL, a schema or `xmin` say the right thing for each provider, and
  ADR 0021, generated with SQLite projects only, records the SQLite refusal.
- **`--agent-files`.** A generation option, `true` by default, that leaves out `AGENTS.md` and
  `Src/Web/AGENTS.md` when `false`; `cleanarch-webapp` takes it too, read from the project by the
  launcher. The pages that point to `AGENTS.md` point to the page that owns the rule when it is
  absent.
- **Callers authenticated by an external OpenID Connect provider.** `AddExternalAuthentication`
  (`Api/Features/ExternalIdentity/Composition/`) validates access tokens from Keycloak, Entra ID,
  Auth0 or any provider with a discovery document, configured by the new, start-up-validated
  `Authentication:External` section. The provider's (issuer, subject) is mapped to an internal
  `UserId` in the new `external_identity.ExternalIdentities` table of the business schema, created on
  the caller's first request under a unique index (a lost race reads the winner's row, so one caller
  is one owner) and refreshed when the provider's email or name changes; `ICurrentUser` returns that
  id, never the subject, and a token that cannot be mapped is a 401. Roles come from a configurable
  claim path (`roles`, `realm_access.roles`, a namespaced claim) or from the local
  `external_identity.RoleAssignments` table, and the `Administrator` policy requires the configured
  role. `ExternalIdentityReminderRecipientDirectory` reaches a reminder's owner through the address
  kept on the mapping. `dotnet new cleanarch-webapi --auth external` generates a project composed
  this way: no Auth projects or tests, `AddExternalAuthentication` in `Program.cs`, the
  `Authentication:External` section in `appsettings.json`, `.env.example` and Compose, the two
  `external_identity` tables in the business `InitialCreate` migration, the external reminder
  recipient when `Reminders` is generated, and the examples and `Files` as with `local`. The
  integration tests sign callers in with tokens from a stand-in provider. With `--auth local` or
  `--auth none` none of it is generated.
- **A public API without the supplied accounts.** `dotnet new cleanarch-webapi` takes
  `--auth local|external|none`, `local` by default. `none` generates no Auth projects or tests, no
  account routes, no identity schema, migration, readiness check or development seed, no
  refresh-token purge, no `Administrator` policy and so no maintenance endpoint, and no `Jwt`,
  `Identity` or account-mail settings in configuration, Compose or the release workflow. Public
  access is stated in `Program.cs` as a fallback policy that admits every caller, with no
  authentication middleware; `ICurrentUser` answers no one, so an operation that needs a caller still
  fails, and an `[Authorize]` endpoint errors rather than opens. `--auth none` refuses the examples
  and `Files` at generation (`Missing mandatory option(s)`, naming the option to add), and
  `Tools/NewFeature.cs` refuses to scaffold a feature in such a project. The email module stays in
  every mode.
- **Choosing the example features.** `dotnet new cleanarch-webapi` takes `--examples none|notes|all`,
  `all` by default. `all` generates `TodoLists`, `Reminders` and `Notes`; `notes` generates `Notes`
  only; `none` generates no example feature. `Reminders` needs `TodoLists` and comes only with
  `all`. What examples share follows its real users: the domain's and the application's tagging
  stays while `TodoLists` or `Files` is generated, the reminder recipient directory, notifier and
  job leave with `Reminders`, and the migration, the snapshot, the composition calls, the settings,
  the sample requests and the tests whose subject is an example are conditioned the same way as
  `--files`. Every combination with `--files` builds without warnings, passes its Docker-free tests
  and reports no pending model change for either context; a unit-test project left with no test
  yet accepts a run of none until its first `Features/` folder appears.
- **Generation options.** `dotnet new cleanarch-webapi` takes `--files`, `--ci` and `--sonar`, all
  `true` by default. `--files false` generates no Files feature in any layer, no storage module or
  its unit-test project, no MinIO services, no `Files`/`FileWorker` settings and no `files` schema
  in the business migration; `--ci false` drops the build and release workflows and the workflow
  gate; `--sonar false` drops the local SonarQube profile, the scanner image, task and tool, and
  the SonarQube Cloud workflow, which is generated only when both `--ci` and `--sonar` are true.
  Each generation builds without warnings, passes its Docker-free tests and reports no pending
  model change for either context. Exclusion is `template.json` path conditions plus conditions
  written as comments in the files that compose a module, so the repository itself still builds
  and tests as the default generation.
- **Upload through the API.** `POST /api/v1/files/uploads` takes `multipart/form-data` with
  `category`, exactly one `file` part (its `Content-Type` is the declared media type) and an
  optional `name` (the part's file name otherwise), and answers `201` with the file `deposited`,
  its `ETag` and a `Location` — the state a confirmed direct upload reaches, and the same
  background inspection follows. The API computes the SHA-256, commits the registration through
  the same quota path as a direct one, writes the bytes outside the quota lock and commits the
  confirmation; when the write or the confirmation fails the registration is removed at once, and
  a removal that fails too is left to the abandonment purge and the orphan sweep. The body limit is
  raised for this endpoint alone to `Files:ApiUploadMaxBytes` plus 16 KiB of framing (`413`
  beyond); a file above the ceiling or the category maximum is `400` on `file`; a category without
  `Api` in `UploadModes` is `409` `storedFile.apiUploadUnavailable`. Not `[Idempotent]`: a retry
  uploads a second file. It is the upload path of the `FileSystem` store, which cannot sign.
  `RequestBodyLimitAttribute` is the mechanism an endpoint uses to raise the limit from
  configuration.

- **File categories declared in configuration.** `Files:Categories` names each category a file may
  be registered under — allowed media types, maximum size, `Scan`, `VerifySignature`, `Visibility`
  (`Private` or `Authenticated`), `UploadModes` (`Direct`, `Api`) and a `Quota` — validated at
  start-up together with `Files:ApiUploadMaxBytes`. `POST /api/v1/files` requires `category`;
  every file representation carries it; the quota is counted per owner and per category; the
  inspection scans and checks signatures as the category says (markup is refused in every
  category); and an `Authenticated` category lets any signed-in user download an available file
  of it. `appsettings.json` ships `document` and `image`. **Breaking** for an existing client: a
  registration without `category` is `400`. The business `InitialCreate` gains the `Category`
  column and its index.

- **A local file system store for the Files feature.** `Files:Storage:Provider` chooses `S3` (the
  default) or `FileSystem`; the latter keeps each object at `RootPath/<object key>`, writes through a
  temporary file published only when its size and SHA-256 match, and refuses a key that resolves
  outside the root. It cannot sign URLs, so registering for a direct upload answers `409`
  `storedFile.directUploadUnavailable` and `GET /api/v1/files/{id}/content` streams the bytes
  (`200`, attachment, `nosniff`, `no-store`) instead of redirecting.

- **A feature with no domain model: `Notes`, and the question that chooses its shape.**
  `api/v1/notes` is a caller's private notes — list, read, create, replace, delete — and it is built
  as a service over storage rather than as an aggregate: `INoteService` with one method per
  operation, an `INoteStore` that stages writes and an `INoteQueries` that projects reads, a
  `NoteRecord` that is the only model there is, and no mapper, tracker or domain-event source. The
  rule it teaches is one question, *does the feature have rules that protect a state?* — `Notes` has
  none, `TodoLists` has several — and `docs/ADDING-A-FEATURE.md` states it, tabulates both shapes and
  documents the path from the simple one to the rich one. Both shapes keep the same commit boundary
  (`IUnitOfWork`), the same CQS (a read stages and commits nothing) and the same modular rule.
  The guarantees are the ones the other examples make, held at the real boundary: the owner comes
  from `ICurrentUser` and never from the body, and a missing note and somebody else's are one `404`
  `note.notFound`; a single read publishes an `ETag` and an update or delete honours `If-Match`;
  the version is the row's `xmin`, and the `UPDATE` and `DELETE` carry the version they loaded, so a
  writer that loses a race is refused by the database (`409` `concurrency.conflict`) and a stale
  `If-Match` is `412`; and the create takes `Idempotency-Key`. The business `InitialCreate` now
  includes `notes.Notes`; the template is unreleased, so the migration was regenerated under the same
  id rather than followed by a second one, and a development database that applied the previous one
  has to be recreated.
  **Two architecture rules were adapted, and none weakened.** A feature may omit its domain folder
  only while it is a service over a store port with no use cases
  (`FeatureIsolationTests.AFeatureWithoutADomainFolder_IsAServiceOverAStore` replaces the rule that
  every feature has one), and `Validators/` and `Stores/` joined the two closed folder vocabularies
  as the words this shape needs. The port-width rule is unchanged, which is why storage is a read
  port and a write port.
  `docs/API-CONVENTIONS.md` now says what it always meant: `ETag` and `If-Match` belong to versioned
  resources, and a resource without a version is last-write-wins.
  `docs/REMOVING-THE-EXAMPLE-FEATURES.md` lists what removing `Notes` takes out.
  Integration tests for it need Docker and are compiled but were not run where this was written.

- **Features meet only through ports and domain events, and a test says so.**
  `FeatureIsolationTests` fails when a type under `Features/<A>/` of the application or persistence
  project names anything of `Features/<B>/` except its `Ports/` or its domain `Events/` — no record,
  EF configuration, `DbSet`, DTO or use case. `Reminders` was the one offender: it read
  `TodoLists`' item rows from its own persistence folder and loaded a whole list (up to 500 items)
  to check a single item. It now asks `ITodoItemQueries`, a two-question port that `TodoLists`
  declares and implements, and `GetRemindersUseCase` reads through a new `IReminderQueries` that
  filters and orders in SQL instead of loading aggregates and filtering in memory. `IReminderTargetQueries`
  is gone. Routes, responses and error codes are unchanged. The idea is that every feature stays
  extractable: the day one leaves, the port is the only thing the others need replaced.

- **SonarQube analysis, in its own workflow rather than in the gate.**
  `.github/workflows/sonarqube.yml` analyses the solution on SonarQube Cloud, and the six gates are
  unchanged: the gate stays answerable from a clone alone, with no account and no token, so a
  verdict that needs a third-party service gets its own file. A generated project inherits the
  workflow blocks on the quality gate, so a red gate is a red check — affordable because the default
  gate judges new code only, which lets existing debt sit while keeping new work clean. It arrives
  switched off — the job is skipped unless the repository variables `SONAR_ORGANIZATION`
  and `SONAR_PROJECT_KEY` are both set, and skipped for pull requests from forks, which get no
  secrets. Hard-coding an organisation key would have pointed every generated project at somebody
  else's dashboard. Coverage reaches Sonar from the Cobertura reports and the `coverage.runsettings`
  the coverage gate already uses. Locally, `dotnet run Tools/Tasks.cs sonar` runs the same analysis
  against a SonarQube Community server behind the `sonar` Compose profile;
  `Tools/sonar-scanner.Dockerfile` supplies the JRE the scanner needs, so the prerequisites are
  still the SDK and Docker.

- **One more use case in a feature: `dotnet run Tools/Tasks.cs new-use-case Invoices ApproveInvoice --kind command`.**
  `--kind command|query` is required and `--input id|none` defaults to `id`, a command or query carrying
  the id of the aggregate the feature's repository names. It writes the use case's folder (the input,
  its validator, the named interface, the use case), a query's DTO, and with an input one unit test that
  an empty id is refused before the use case acts; the use case validates, then throws
  `NotImplementedException` until its body is written. It edits nothing: `AddFeature` registers it by
  folder, and the controller action, its using and constructor parameter, and a query's response
  contract are printed. A feature of the simple shape, a missing feature and an existing use case are
  refused before anything is written. When the feature has a manifest, the files join it, so
  `remove-feature --apply` still removes an untouched feature whole. Its `--self-test` runs with the
  other hygiene gates.
- **`dotnet run Tools/Tasks.cs remove-feature Widgets` reports what removing a feature involves, and `--apply` undoes an untouched generated one.**
  The report lists the files the feature owns, what elsewhere is confirmed to depend on it (a registration,
  an EF model configuration, a migration or the snapshot, a use of its types or namespace), what only
  contains its name, and the checks to run afterwards; it writes nothing and can be run on a dirty tree.
  `--apply` reads the manifest `new-feature` wrote and deletes the listed files, the manifest and the
  folders left empty, only when every file still hashes as written, nothing was added to the feature's
  generated folders, and none of the six hand edits the generator prints has been made. Otherwise it
  refuses before deleting anything. A migration is never touched, and a feature with no manifest, such as
  a shipped example, is only reported. Its `--self-test` generates features with the real generator and
  removes them, with the other hygiene gates.
- **A feature generator with four choices: `dotnet run Tools/Tasks.cs new-feature Widgets Widget --access shared`.**
  `--access owner|shared` is required; `--operations` (default all five), `--model record|aggregate`
  (default `record`) and `--concurrency none|etag` (default `none`, last-write-wins) are the rest. The
  `record` model writes the shape of `Notes` — a service over a store and a queries port — and
  `aggregate` the shape of `TodoLists` — an aggregate, a repository port, one use case per operation,
  a record, a mapper and a tracker. An operation left out produces no file, method, route or
  registration. Combinations that would not hold together, such as `create` without `get` or an
  aggregate without `etag`, are refused before anything is written. The product prefix is read off the
  tree, so it works in a project generated under its own name. **It creates files and edits none:**
  the registrations, the context edits and the migration step are printed. A manifest of the options
  and a hash of each created file is written to `.feature-manifest/`, for a later removal command. Its
  `--self-test` runs the real command against throwaway trees with the other hygiene gates.
- **An aggregate no longer declares its own audit and version stamps.**
  `AuditableAggregateRoot<TId>` in `AppTemplate.Domain.Core` holds the five properties and the two
  explicitly implemented interfaces that were byte-identical in all three aggregates, so a new
  aggregate wanting audit columns and optimistic concurrency derives from it and writes none of
  them. The guarantee is unchanged — the setters are still reachable only by casting to
  `IAuditable` or `IVersioned` — and `DomainModelTests` now reads it off the whole inheritance chain,
  so a stamp declared on a base is checked rather than skipped. Adopting this in an existing project:
  a `<see cref>` naming an inherited stamp through the aggregate stops resolving, and names the
  interface instead.
- **Ownership and the version precondition are checked in one place.**
  `OwnedAggregate.Require` in `AppTemplate.Application.Core/Common/Ownership/` takes the loaded
  aggregate, the caller, the feature's own not-found error and the precondition, and answers the
  aggregate or the first refusal. An aggregate declares `IOwnedAggregate`; a feature's service keeps
  its named interface and its error, and its body is a call. Which error says "absent" stays the
  feature's decision, so a non-owner goes on being answered exactly as an unknown id.
- **One paginated collection contract instead of one per feature.**
  `FeaturePageRequest<TFilter>` and `CollectionBinding.Bind` in
  `AppTemplate.Application.Core/Common/Collections/` replace the page-request record and the
  binder each collection was carrying its own copy of. A feature declares `ICollectionQuery` on its
  query record — its positional members, and so the OpenAPI parameters it publishes, are untouched —
  and writes only what it alone knows: its policy, its filter and its tiebreaker field. The request
  is unconstructible outside the project that validates it, which is stronger than the per-feature
  records were.
- **Five projects are vendored SDK projects, and a derived project writes only its own features.**
  `AppTemplate.Domain.Core` holds the primitives an aggregate is built from;
  `AppTemplate.Application.Core` the mechanisms a use case is written *from* — `Result`, the
  `IUseCase` marker, validation, paging, idempotency, concurrency, the cross-cutting ports;
  `AppTemplate.Application.Auth` authentication as use cases behind nine intent-shaped ports, naming no domain
  type; `AppTemplate.Infrastructure.Core` the mechanisms no module owns;
  and `AppTemplate.Presentation.Core` what any host needs whatever its transport, with no framework
  reference. The HTTP pipeline is not one of them: only the API consumes it, so it lives under
  `AppTemplate.Api/Common`, behind one `UseHttpPipeline()`, and `Common/` may not name a feature.
  Each has `CS1591` re-enabled, so every public member owes the reader a sentence, and the
  architecture tests hold their boundary — among them that none of the five, nor the domain,
  application or infrastructure projects around them, requires the ASP.NET shared framework, the
  bearer-token adapter in `AppTemplate.Infrastructure.Auth` excepted.
  They carry **no version**: they are vendored, and a project needing something one of them lacks
  copies it and tunes it. Two things follow for anyone adopting this in an existing project. Every
  `AppTemplate.Application.*` and `AppTemplate.Domain.*` namespace a file names may have moved one
  project inwards, and **there is deliberately no `AddApplicationCore()`** — a call that registered
  nothing would read like the seam that makes the split work.
- **`AppTemplate.Infrastructure.Core`, the infrastructure layer's agnostic half.** An infrastructure
  module may not reference a sibling, so two modules needing one mechanism each kept a copy — which
  is what had happened to multilingual mail rendering, written twice at 196 and 131 lines with
  `RenderedEmail` declared in both. The engine now lives here once, as `EmailTemplate`, rendering a
  module's *own* embedded resources and reading the subject out of the template; both modules render
  through it, and a derived project can render its own mail through it too, which neither `internal`
  copy allowed. `InfrastructureModules_ReferenceOnlyPersistenceHorizontally` is widened to permit
  exactly one more edge — the layer's own `.Core` — with its non-vacuity assertion kept, so the
  permission cannot become a hole nothing uses.
- **A cache, behind `ICacheStore`, with one `HybridCache` adapter.** `AddCacheStore()` is one line of
  each host's composition and registers it in process, so the template runs on `dotnet run` with
  nothing to deploy; a deployment wanting a shared second level registers an `IDistributedCache`
  beside that call and no caller changes. The port's documentation is a short list of what may go
  through it: an answer whose staleness is harmless, and nothing that decides an authorisation,
  enforces a bound, becomes an `ETag`, or tells something else what to delete. Two reads consume it,
  and they are new — `GET /api/v1/todo-lists/tags` and `GET /api/v1/files/tags`, the tags an owner
  has already used, for a picker. No read that existed tolerated staleness. Output caching is
  deliberately absent, and `docs/ARCHITECTURE.md` says why.
- **`Common/Tagging/`, the worked example of a business `Common/`.** A to-do item and a stored file
  are both tagged by the same rule, so `Tag` and `TagSet` sit in `AppTemplate.Domain/Common/Tagging/`
  and `TagValidation` and `UsedTagsCache` in `AppTemplate.Application/Common/Tagging/`. **Two folders
  now share the name `Common/` and the difference is load-bearing:** `<Layer>.Core/Common/` is the
  agnostic half and may never know a feature, `<Layer>/Common/` is the business-shared half. The
  sorting test is one question — does it know a feature? — and it is mechanical rather than a matter
  of taste: `TagSet` names `Tag`, and a `.Core` project may name no business type. What is *not*
  there is as informative: the ownership check every feature performs and the paginated read every
  feature exposes are duplicated and agnostic, so they belong one project inwards.
- **`PeriodicJob`, the loop a host's recurring work is written on.** One interval, one asynchronous
  iteration, ticks coalesced so an iteration never overlaps itself, and a return rather than a throw
  when the host stops — so a shutdown log after the call always runs. It is a **primitive a service
  composes, not a base class it derives from**, which is what lets one service run three passes on
  three intervals without three classes. It deliberately decides nothing else: each loop keeps its
  own logs, span and counter names, scope granularity and treatment of a disabled pass. Two defects
  in the worker loops are fixed rather than carried across: a disabled maintenance purge is now
  counted and logged with its consequence, where it had been indistinguishable from a dead loop, and
  the maintenance and reminder loops now run their shutdown log when the stop lands mid-iteration.

- **docs/INTEGRATING-INTO-AN-EXISTING-REPOSITORY.md**, for the case the generator does not cover: a
  repository that already exists and already has root files of its own. Two shapes, measured against
  each other. Putting the generated tree at the repository root keeps every tool working as
  documented, because each one assumes the solution and the repository root are the same directory.
  Putting it in a subdirectory keeps the host's root untouched and costs six repairs instead, all of
  them listed with the failure and the exit code that produced it. The two that surprise: `dotnet test`
  run from the host's root fails on every test project until the host's `global.json` names the test
  runner, and two hygiene gates go red the moment the workflows move to the git root, where GitHub is
  the only thing that will read them.

- **Mail is written in the reader's language.** Every mail ships one template per language — English
  and French — and the subject is that template's `<title>`, so a subject and a body can no longer
  end up in different languages. `AppTemplate.Api` takes the language from `Accept-Language`;
  `AppTemplate.Worker`, which has no request to read one from, uses `Localization:DefaultCulture`.
  A language with no template falls back to English, and `fr-CA` reaches the `fr` template first.
  Adding a language is adding `<Mail>EmailTemplate.<tag>.html` to two folders and nothing else:
  there is no list of supported languages, because a list can name a language no template backs.
  Two things a reader should know before touching this. The repository builds with
  `InvariantGlobalization=true` — the API's runtime image ships no ICU — so there is no `CultureInfo`
  to carry a language in and `CurrentLanguage` carries a BCP-47 tag instead. And an
  `EmbeddedResource` named `*.fr.html` needs `WithCulture="false"`, or MSBuild reads the second-to-
  last extension as a culture and compiles the template into a satellite assembly, leaving the build
  green and every mail throwing at the first send.
- **`Localization:DefaultCulture`**, bound by both hosts from twin options classes, so one deployment
  cannot answer in two languages.
- **`FileWorker:InspectDepositedFilesInterval` and `…Enabled` are reachable from `.env`**, along with
  the six `FILE_WORKER_*` and `REMINDER_WORKER_*` variables `docker-compose.yml` already read and
  `.env.example` never mentioned. The inspection interval is the one a user waits on, and it was the
  only `FileWorker` key an operator could not turn.
- **Five rules over the mail templates** (`EmailTemplateCoverageTests`): the two modules ship the
  same languages, every mail ships the fallback one, every template carries a non-empty subject, and
  no two languages of one mail share a subject — which is what a file copied and translated in the
  body only looks like.
- **A unit test for `AuditingSaveChangesInterceptor`**, which had none: it was covered only through
  the API, where the current user always resolves.
- **`CollectionOrderTests`**, which did not exist, for the one class that sees the paging mode and
  the sort order together.

- **`Storage:PublicEndpoint`, because a presigned URL covers the host it was signed for.** Measured:
  sign for `127.0.0.1:19000`, follow the URL as `localhost:19000` — same machine, same port, same
  server — and the store answers `403 SignatureDoesNotMatch`. Nothing downstream can rewrite the
  host, so the name has to be right at signing time. As shipped, `docker-compose.yml` was minting
  URLs only a container could follow, because the API reaches MinIO at `minio:9000` and a browser
  does not. Defaults to `Endpoint`, so a deployment that never knew the key is unchanged.
  It also moves two validation rules onto the endpoint they were always about: the scheme of the
  signed URL, and the refusal to hand out a bearer right in clear. The typical deployment is the
  inverse of what the code assumed — plain inside the mesh, TLS at the ingress — and was being made
  to allow insecure transport for the internal hop and then sign `http://` URLs for an `https://`
  public.
- **Deposited files are inspected before they are readable, and refused ones are quarantined.** The
  declared media type is now checked against the leading bytes and the content is scanned, which
  closes the two holes `SECURITY.md` had named — SVG declared as an image is refused outright, since
  there is no safe version of serving one inline. Inspection runs in the worker rather than in the
  request, because scanning 200 MiB inside an HTTP call is the same CPU-denial problem as resizing
  an image there: the visible consequence is a `deposited` state a client can observe, and
  `FileWorker:InspectDepositedFilesInterval` is therefore a user-facing latency rather than a
  background cost. **A scanner that cannot be reached never releases a file** — fail-open would make
  an outage the way through. `Quarantined` is persisted and terminal and costs no query a predicate,
  because the one place that hands out bytes guards with an allow-list, which refuses a new state
  the day it is added rather than the day someone extends a predicate. The refusal deliberately does
  not say what tripped it; that goes to the operator's log, not to the depositor. ClamAV speaks its
  own TCP protocol, so it escapes the outbound HTTP policy exactly as the S3 SDK does, and says so.
- **A blocking end-to-end suite, shipped in every generated project.**
  `Tests/EndToEnd/AppTemplate.EndToEnd.Tests` talks HTTP to the Compose stack and to Mailpit's API:
  readiness and an unmapped route's refusal everywhere; with local accounts, register, the mailed
  link, confirm, sign-in, `/auth/me`, refresh, sign-out and the refresh refused after it; with files,
  a deposit on the signed grant read back once inspected; with a web app, its page and its `/api`
  relay. `dotnet run Tools/Tasks.cs end-to-end` starts the stack under its own project name, runs the
  suite and removes the stack (`--keep-stack` keeps it); `dotnet test` over the solution leaves the
  project out. A CI job runs it after the Compose manifest, and the acceptance matrix's defaults leg
  runs it in the generated project.
- **A load smoke test, run non-blocking in CI.** Every timeout, pool size and rate limit in this
  template was chosen by reasoning and none had ever been observed under concurrency. Its thresholds
  describe a broken system rather than a slow one, and a `429` counts as a pass — punishing the rate
  limiter for working would push someone to loosen it to get a green.
- **A third `IEmailSender`, over an HTTP API rather than SMTP.** `Email:Transport` picks between
  them and defaults to `Smtp`, so no existing deployment changes behaviour; an unrecognised value
  stops the process rather than falling back. It is the first real consumer of the outbound HTTP
  policy — a typed client that inherited the whole budget without asking — and it is what a
  deployment usually needs, since outbound SMTP is blocked at most hosting providers. The SMTP
  settings stop being required when the transport is HTTP, which is the point. Adds `Common/Http/`
  to the email module's folder vocabulary and a `Postmark` section whose token is a secret.
- **The rate limiter counts behind a seam, still in-process, and still without Redis.** The
  effective limit remains the configured one times the replica count — that has not changed and is
  documented — but the counting is now one type behind an abstraction, so a deployment that needs a
  shared count writes an adapter instead of rewriting middleware. Not one existing rate-limiting
  test was touched, which is the evidence that the behaviour did not move.
- **A consumer for `StoredFileDeletedDomainEvent`, which three files already claimed existed.** It
  reclaims a deleted file's bytes promptly; the sweep is what makes reclamation correct. The claim
  had been written in the persistence tracker, the worker options and the reclamation use case
  before anything implemented it, and every test was green — so `DomainEventTests` now requires
  every domain event to be either consumed or listed, with the reason, as a decision.
- **Signing in through an external identity provider, without a cookie or a redirect in sight.** The
  client runs OAuth/PKCE itself and posts the provider's `id_token`; the API verifies it — signature
  against cached JWKS, `iss`, `aud`, `exp`, `nbf` — and mints its own access/refresh pair. The token
  model is untouched, so the same endpoint serves a SPA, a mobile app and a desktop client, and
  ASP.NET's cookie-based `AddGoogle()` middleware would have contradicted the whole design.
  **One adapter driven by configuration, not one class per provider**: Google, Microsoft and Apple
  differ in values rather than behaviour, so adding Okta is a configuration entry. A link is keyed on
  `(provider, subject)` and never on the address, because Apple returns the address only at the first
  authorisation. Automatic linking needs both sides to have proved the address — a local account that
  never confirmed its own is refused rather than linked, which is the account-takeover vector this
  decision exists to close. And external sign-in runs the same tail as local sign-in, so two-factor is
  not bypassed by it. `AspNetUserLogins` had been mapped and unused since the beginning; it is now
  what the link is stored in. See `SECURITY.md`.
- **A third example feature, `Files` — the first whose two halves live in different stores.** A
  `StoredFile` aggregate in PostgreSQL and its bytes in an S3-compatible object store, joined only
  inside a use case. Upload is two-step by necessity, not by taste: the API registers metadata as
  `Pending` and returns a signed upload grant, the client writes to the store directly, and a
  confirmation verifies size and checksum against what the store reports before the file becomes
  `Available`. `RequestLimits:MaxRequestBodyBytes` is 65 536 and `IdempotencyFilter` SHA-256s the
  whole body of every `POST`, so routing bytes through the API was never on the table. Reading works
  the same way in reverse: the API issues a signed download grant and never serves a byte.
  **There is no soft delete**: `DELETE` removes the row, and the bytes are reclaimed by a sweep that
  deletes every object no row references — an effect that re-derives its own precondition, so it
  needs no outbox and no tombstone. The object key is *stored, never derived*, so changing the key
  scheme later moves no bytes; it carries an opaque prefix segment reserved for multi-tenancy that
  nothing uses yet, because adding one after two years of files would mean moving every object.
  Adds `AppTemplate.Infrastructure.Storage` (AWSSDK.S3), a `Storage` configuration section, and
  `minio` to `docker-compose.yml`. `FilesController` exposes the six user-facing operations, and
  `AppTemplate.Worker` gains a third loop for the two sweeps — the reclamation one being the
  feature's correctness guarantee rather than housekeeping, which `FileWorker:ReclaimOrphanedContentEnabled`
  says out loud. Content sniffing is deliberately still absent and is named in `SECURITY.md` as the
  gap most likely to be exploited.
- **One outbound HTTP budget, installed before the first outbound call exists.** 10 s per attempt,
  30 s in total, three retries with jitter on safe verbs only, plus the standard circuit breaker and
  concurrency limiter — set on `IHttpClientFactory`'s defaults in each host, so a module that
  registers a typed client inherits it without opting in and cannot forget it. The 30 s is chosen
  against `RequestTimeouts:Default`'s 5 minutes: an outbound call happens inside an inbound request,
  so the enclosing budget must be the longer one. Deliberately not configurable — see
  `docs/CONFIGURATION.md`. Two rules guard the escapes: `NoType_ConstructsItsOwnHttpClient` and
  `EveryHost_InstallsTheOutboundPolicy`. Adds `Microsoft.Extensions.Http.Resilience` (which brings
  Polly transitively) and `Common/Outbound/` to both hosts' folder vocabulary; the worker also gains
  outbound HTTP instrumentation, which its telemetry had skipped on the grounds that it made no
  outbound calls.
- **`ILeaderLease`, so the worker can run at more than one replica.** The reminder pass runs under
  a PostgreSQL session-level advisory lock (`PostgresLeaderLease`, on its own unpooled connection),
  which one host takes and the rest skip without waiting. Losing that host closes the session and
  releases the lock, which is the whole reason for choosing an advisory lock over a lease row with
  an expiry. The guard is in `FireDueRemindersUseCase` and not in `ReminderBackgroundService`,
  because "one host at a time" is a property of the operation and not of the timer that starts it.
  It is **not** a fencing token: leadership can be lost mid-run, so delivery stays at-least-once.
  Adds `Common/Leases/` to the persistence project's folder vocabulary, and one unpooled connection
  per replica running a leased loop to the `Database:MaxPoolSize` budget — see
  `docs/CONFIGURATION.md`, which also says why a transaction-pooling proxy would break it silently.
- **A second example feature, `Reminders`: a flat aggregate, no child entities.** A reminder is
  scheduled on a to-do item, fired by `AppTemplate.Worker` on a due-date query, and cancelled when
  its item is completed. It exists to be *different in shape* from `TodoLists` — what a to-do list's
  persistence needs only because it owns items is now legible from what a reminder does without, and
  that comparison is what decided which parts of the persistence layer were extracted and which were
  left duplicated.
- **Correctness that does not depend on event delivery** . Firing a
  reminder re-reads whether its item is still outstanding rather than trusting the event that should
  have cancelled it, cancellation assigns a state so a redelivery is a no-op, and the case where
  re-reading finds an already-completed item increments
  `apptemplate.reminders.missed_cancellations` — the number of domain events that went missing.
  Deleting an item needs no domain event at all: its reminders retire at their next due date.
- **Changing an email address**, with the current password required, the token issued for and mailed
  to the *new* address under its own named provider, an unchanged answer when that address is
  already taken, and the refresh-token revocation that a security-stamp rotation does not perform by
  itself.
- **Administrative account operations are covered by a lease on every claim** — see Fixed.
- **Raw Kubernetes manifests** under `deploy/kubernetes/`, with `docs/DEPLOYMENT.md`. Deployment,
  Service and Ingress for the API, a Deployment of its own for the worker, and a migration Job
  because the application refuses to migrate at startup. `preStop`, `Shutdown__Timeout` and
  `terminationGracePeriodSeconds` are one arithmetic and the manifests say which constrains which.
- **`docs/REMOVING-THE-EXAMPLE-FEATURES.md`**, a procedure that was carried out before it was
  written, and which states what stops being demonstrated once the examples are gone.

- **A collection-query contract: sorting, filtering and two paging modes.** `GET /api/v1/todo-lists`
  now takes `sort`, `search`, `createdAfter`, `createdBefore`, `paging`, `cursor` alongside
  `page`/`pageSize`. Sorting is multi-field with a direction per field over a **per-feature
  whitelist** (`ICollectionPolicy` in `Common/Collections/`, declared by
  `TodoListCollectionPolicy`); an unknown or unwhitelisted field is refused before a query is built,
  so no caller string ever reaches a LINQ expression. Every order ends in a unique `Id` tiebreaker,
  because without one two rows with equal keys can swap between pages and be served twice or never.
  `search` is a case-insensitive contains on the list name, executed in PostgreSQL via `ILIKE` with
  `%`, `_` and `\` escaped — it is deliberately **not** accent-insensitive. Every bound (page size,
  sort-term count, filter length, cursor length) is a `400` with its own stable code:
  `paging.invalid`, `sort.invalid`, `filter.invalid`, `cursor.invalid`.
- **Keyset (cursor) pagination alongside offset paging.** `paging=cursor` resumes from the last row
  served, so a concurrent insert cannot shift a caller's position and a deep page costs what the
  first page costs. It answers no `totalCount` — counting the match set is a second scan of it — and
  allows one sort term over a field declared keyset-capable (`lastModifiedAt` is not, being
  nullable). The cursor is opaque but unsigned, which is safe because it carries only values from a
  row the caller was served and the read query filters by owner regardless. `PagedResult<T>` gained
  `nextCursor`, and `page`/`totalCount`/`totalPages` are now nullable, being absent in cursor mode.
- **Composite indexes** `(OwnerId, <sortable field>, Id)` for each whitelisted sort field, so both
  the order and the keyset comparison are index-ordered. Migration `AddExampleFeatures`.
- **Idempotency keys on POST.** An action marked `[Idempotent]` — `POST /api/v1/todo-lists` and
  `POST /api/v1/todo-lists/{id}/items` — honours an `Idempotency-Key` header, so a client retrying
  through a flaky network cannot create twice. A replay returns the original status, body and
  `Location` plus `Idempotency-Replayed: true`; the same key with a different body is `409`
  `idempotency.keyReused`; a still-running duplicate is `409` `idempotency.inProgress`; a failed
  request releases its claim so a corrected retry succeeds. Keys are scoped **per user**, so two
  callers may use the same key string. New `Idempotency` configuration section and a `platform`
  schema; migration `InitialCreate`. Auth endpoints are deliberately **not** marked: replaying
  a login would store a bearer token in the database.
- **Policy-based authorisation, with a real operation behind it.**
  `DELETE /api/v1/maintenance/idempotency-keys/expired` requires the `Administrator` policy and
  prunes expired keys — the seeded `Admin` role now authorises something. The role name has one
  declaration (`IdentityRoles.Administrator`) shared by the seeder and the policy.
- **`Cache-Control: private, no-cache` on reads**, which is what makes the strong `ETag` this API
  already publishes worth having: a client may store a response but must revalidate, and
  `If-None-Match` then answers `304`.
- **A request body size limit** (`RequestLimits:MaxRequestBodyBytes`, default 64 KiB) replacing
  Kestrel's 30 MB default. Enforced both by middleware on `Content-Length` — answering `413`
  `request.tooLarge`, a code that already existed with nothing able to produce it — and by Kestrel
  as the backstop for a chunked body.
- **Per-consumer isolation for domain events.** A consumer that throws no longer prevents the other
  consumers *of the same event* from running; the failure is logged with the event and consumer
  type. This narrows the known gap below without pretending to close it.
- **Packaged as a `dotnet new` template.** `dotnet new install <path>` followed by
  `dotnet new cleanarch-webapi -n Your.Project` generates a solution under your own
  name, namespace, and Compose/Docker identifiers — see the README's "Using this as
  a `dotnet new` template" section. `.github/workflows/ci.yml`
  gained a `template` job that installs, generates under a different name, builds
  and tests the result on every push.
- `docs/ADDING-A-FEATURE.md`, a full walkthrough of the vertical `CONTRIBUTING.md`'s
  "Adding a feature" section summarises — aggregate → EF model → mapper → tracker →
  store → use case (with its named interface) → controller → tests → migration —
  plus what to remove by hand if you do not want the `TodoLists` sample.
- **Conditional requests on the `TodoList` aggregate.** Every read of a list or item publishes a
  strong, opaque `ETag`; every write honours `If-Match`, refusing a stale, malformed or
  unrecognised version with `412`, and `If-Match: *` against a missing or someone-else's list also
  answers `412` rather than `404`. A repeated `GET` naming the current `ETag` in `If-None-Match`
  answers `304` with no body. New `Concurrency:IfMatch` section (`Optional` by default; `Required`
  refuses a write with no `If-Match` at all with `428`).
- `ReverseProxy` configuration section (`Enabled`, `KnownProxies`, `KnownNetworks`, `ForwardLimit`)
  driving `UseForwardedHeaders`. Off by default, and the validator **refuses to start** when it is
  enabled with an empty trust set — because ASP.NET Core treats two empty lists as "trust every
  caller", which would let a client choose its own rate-limit partition.
- `TodoItem.MaxTags`, enforced by the aggregate and surfaced as a 400 by the validator, bounding
  per-item tag growth.
- `IDomainEventSource.Restore`, so events survive a failed save and a retry publishes them.
- `Tests/Integration/AppTemplate.Infrastructure.Auth.IntegrationTests`, including a real
  two-context race against PostgreSQL proving refresh-token rotation is single-use.
- A coverage floor in `coverage.minimum`, read by CI and `tasks.ps1` from the same file. Set from
  measurement (86.53% of lines over 974 tests), not invented, and the file records the measurements
  it was derived from.
- `tasks.ps1`, `AppTemplate.Api.http`, `CONTRIBUTING.md`, `SECURITY.md`, this file, and a release workflow
  publishing to GHCR with an SBOM and a signed provenance attestation.
- Dependabot coverage for NuGet, GitHub Actions, Dockerfile **and** `docker-compose.yml` — the last
  needs its own `docker-compose` ecosystem, which `docker` does not cover.
- Test projects for the two modules that had none: `AppTemplate.Infrastructure.Email.UnitTests` (50 tests —
  the SMTP validator that stops a deployment mailing in plaintext was previously untested) and
  `AppTemplate.Infrastructure.InMemory.UnitTests` (30 tests, pinning the recorded-mail ordering every
  integration test leans on).
- CI and `tasks.ps1` discover test projects from disk instead of naming them: a hard-coded list went
  stale once and a project's tests silently did not run. The only exclusion is the architecture
  suite, for the Coverlet reason recorded in the workflow; `Identity.IntegrationTests` stays out
  of `test -NoIntegration` because its rotation race needs a real database.
- Two repository-hygiene gates, in CI and in `./tasks.ps1 hygiene`:
  `.github/scripts/check-doc-paths.py` asserts every repository path cited in the documentation
  exists, and `.github/scripts/check-workflows.py` catches a dangling `needs:`, an action pinned to
  a mutable tag, a missing `permissions:`, an undefined `$VAR` and a `run:` naming a script that is
  not on disk. Both are the kind of defect no compiler and no test can see.
- A third gate, this one an architecture rule rather than a script:
  `ConfigurationSurfaceTests` pairs every `SectionName` an options class declares against
  `docs/CONFIGURATION.md`, **in both directions**. A bound section with no table, a bound key named
  nowhere, and a documented key no class binds are each a failure. The guide opens by promising that
  every setting the application reads is listed in it, and nothing had ever checked the promise —
  it was false eleven times over when the rule was written. The converse direction is the one that
  matters most: a key documented under a name nothing binds is set by an operator, ignored by the
  binder, and leaves the default in place with no sign that it did.

### Fixed

- **Registration no longer tells a caller whether an address is taken.** `POST /auth/register`
  answered `409` `auth.register.unavailable` for a taken address. It now answers `202` with the same
  `{"status":"pending"}` body for every well-formed request, and the address learns by mail what
  happened: a confirmation link for a new account, a fresh link for an unconfirmed one, a notice with
  sign-in and password-reset hints and no token for a confirmed one. The submitted values are judged
  before the address is looked up, both branches hash the password once and send one mail, and two
  simultaneous registrations of one address are settled by the unique index. The
  `auth.register.unavailable` code is gone; a client reads `202` rather than `200`, and the
  `confirmationEmailSent` flag is gone with the rest of the old body.
- **An email change naming a taken address mails that address.** It already answered `204` like a
  free address, but sent nothing; it now sends the same "you already have an account" notice, so
  both paths send exactly one mail.
- **The first owner feature of a project generated without one passes the architecture tests once
  composed.** `new-feature` printed ten edits for it, and the container tests in
  `HostComposition.cs` then failed twelve times on an `IUserAccountDirectory` nothing registered: the
  architecture tests compose the host's graph too, and the sweep the feature brought was absent from
  it. An eleventh edit is now printed — `AddDeletedAccountSweep()` in each composition, and an
  `ArchitectureTestUserAccountDirectory` double registered in `AddHostSuppliedAdapters` and
  `AddBackgroundOnlyAdapters` — and `remove-feature` counts those lines among the registrations
  that hold the shared account-deletion files back.
- **Removing the last generated feature leaves no empty `Features/` folder.** `remove-feature --apply`
  deleted the feature's folders but not the `Features/` folders above them, so a project generated
  without a feature kept four empty ones after its only feature was removed, and
  `LayoutConventionTests.NoFolderInTheSourceTree_IsEmpty` failed on the two under `Src/`. The folders a removal leaves empty above the feature's own now go
  with it, up to the first that still holds something.
- **A project without a feature can compose the first one the generator writes.** `new-feature`
  tells the user to call `services.AddFeature(...)` in `ApplicationModule`, and to register the
  adapters of a model-mapped feature through `AddScopedTracker` in `PersistenceModule`. Both private
  helpers were generated only with an example or Files, so in a project with neither the printed
  edits did not compile. They are now generated with any authentication but `none`, where the
  generator runs at all. The printed steps also name the `using` a file may lack and say when
  `ApplicationModuleTests.cs` does not exist. `SqliteSavingHost.cs` no longer carries an unused
  `using` that failed the build of an `--auth external --examples none --files false` project.
- **Every named route has a name of its own.** `NotesController` and `TodoListsController` both named
  their read route `GetById`, and route names are global: MVC refuses two attribute routes with one
  name and different templates, so the API failed when it built its endpoints. They are now
  `GetNote` and `GetTodoList`, `NewFeature.cs` generates `Get<Feature>` instead of `GetById`, and
  `ControllerContractTests` fails on any name shared by two actions. URLs and responses are
  unchanged.
- **Confirming two-factor enrollment again on an armed account is refused.** It used to replace the
  recovery codes and then write the switch-on again; a refused write left codes nobody had been
  shown. `POST /auth/two-factor/confirm` now answers 409 `auth.twoFactor.alreadyEnabled`.
- **No file can hold the front of the inspection queue, and the orphan sweep reaches the whole
  store.** The inspection pass took the 20 oldest deposited files every time, so 20 files that got no
  verdict (bytes missing, store or scanner unreachable for them) stopped every later upload from
  becoming readable; a file with no verdict is now deferred — one minute, doubled per attempt, at
  most one hour — and queues behind those that have waited longer, and each file is committed on
  its own. The orphan sweep restarted at the first key every pass, so beyond 250,000 objects the
  tail was never visited; it now resumes from a checkpoint saved after each page
  (`files.ContentSweepCheckpoints`) and restarts from the beginning once it reaches the end. The
  `FileSystem` store's temporary files left by a crashed write are deleted once older than a day.
  The three Files passes run under `ILeaderLease`, one host at a time. `StoredFiles` gains
  `InspectionAttempts` and `NextInspectionAt`; `AddInMemoryOrphanSweepCheckpoint` substitutes an
  in-process checkpoint for a host without PostgreSQL.

- **A strict file quota holds under concurrent registrations.** `POST /api/v1/files` read the
  owner's usage and then inserted the row with no lock, so parallel registrations of one owner in
  one category could all pass the check and exceed the quota. In a category whose
  `Files:Categories:<name>:Quota:Mode` is `Strict` — now the default, and the mode of both shipped
  categories — the usage read, the insert and the commit run under a PostgreSQL advisory lock on
  (owner, category), held on a dedicated connection until the commit; a wait over 10 seconds answers
  `409` `storedFile.quotaBusy`. `Indicative` keeps the unlocked check, whose overshoot is at most
  N − 1 files for a burst of N. `AddInMemoryOwnerQuotaLock` substitutes an in-process lock for a host
  without PostgreSQL.

- **A save flushes and publishes only the work staged on the context being saved.** The flush and
  dispatch interceptors acted on every aggregate tracker in the request, whichever context was being
  saved. Committing the identity context while a business write was staged threw, because the flush
  asked that context about a business row its model does not have; and an idempotency claim, which
  commits through a second instance of the business context, published the staged write's events
  before that write was committed, or ever. A tracker now answers `IsStagedOn(context)` from the
  context's own change tracker, and the interceptors flush, refresh, collect and publish only what
  the saved context holds. The identity context attaches no interceptor at all: none of its rows is
  audited, and it has no aggregate and no event. Both cases are reproduced against real contexts and
  real commits in `Tests/Presentation/AppTemplate.Api.UnitTests/Composition/`.

- **A failed reminder commit no longer resends the whole batch, and a reminder that always fails no
  longer starves the ones behind it.** The reminder pass sent up to 200 notifications and then
  committed once, so one conflict — a reminder cancelled while its mail was in flight — rolled back
  all of them and the next pass mailed every one again. Each reminder is now committed on its own,
  and a conflict ends the pass instead of failing it. Separately, a failing notification left no
  trace, so a backlog of 200 reminders that could never be delivered stayed first in due order and
  every pass spent itself on them; the failure is now recorded (`FailedAttempts`, `NextAttemptAt`),
  retried after a wait of one minute doubling to one hour, and reminders are taken in the order they
  became eligible. Delivery stays at-least-once. The initial migration now carries the two
  columns (`FailedAttempts`, `NextAttemptAt`) on `Reminders`; a database that already applied the
  previous `InitialCreate` has to be recreated, since the template is unreleased.
- **Generating from a working clone no longer copies its build output into the new project.** The
  generator's exclude list named `bin/` and `obj/` but not the two directories a test run leaves at
  the root, so a project generated from a clone where the suite had been run arrived with 11 MB of
  coverage reports in it. Both are git-ignored, which is why nothing noticed: the generator copies
  the filesystem, not the index, and the CI job that rehearses generation works from a fresh
  checkout where neither directory exists. Measured before and after: present in the template,
  absent from the output.

- **`AppTemplate.Worker` could not commit anything, so two features were dead.**
  `AuditingSaveChangesInterceptor` read `ICurrentUser.UserId` unconditionally on every save, and that
  host's `BackgroundCurrentUser` throws by design — so every loop that had real work threw at the
  commit. No deposited file ever became readable, and a due reminder mailed its owner and then rolled
  back, mailing them again on every pass, for ever. The stamp now asks `IAuditActor`, a separate
  abstraction answering "whom do we record" rather than "who is calling": the API answers with the
  caller, the worker answers nobody, and both are true. `ICurrentUser` still throws in the worker,
  which is the guarantee that was worth keeping. Verified end to end: a file reaches `available` and
  its bytes round-trip, and a due reminder produces exactly one mail and is marked `fired`.
  Why no test saw it: the one architecture check that composes the worker substituted a benign
  `ICurrentUser` for the throwing one. It now stands in for both adapters as the host registers them.
- **Cursor paging over an offset-only field answered `500`.** `?paging=cursor&sort=lastModifiedAt:asc`
  on to-do lists, and `sort=availableAt` on files, cleared every check and then asked the read side to
  mint a cursor for a column it has no key for, whose only recourse is to throw. It is a `400`
  `cursor.invalid` now, refused where the multi-term rule already was — before a page is served
  rather than when the next one's cursor is minted. It only fired when a next page existed, which is
  why no test met it.
- **`dotnet run Tools/Tasks.cs compose-up` failed on a healthy stack.** `--wait` counts a container
  that exited as a failure, and `minio-bucket` exits 0 by design. It is now named as a
  `service_completed_successfully` dependency of the two services that need the bucket, which is
  both the honest ordering and what stops `--wait` counting it.
- **The worker logged two errors on every cold start**, running its first passes against a schema the
  API had not migrated yet. It now waits for the API's healthcheck — a compose ordering, not a
  runtime dependency, and commented as such.
- **`AppTemplate.Api.http` could not run its own Files section.** Request 39 sent `mediaType` where
  the contract is `declaredMediaType`, so it answered `400` and every request after it depended on
  its id. Its declared size did not match its checksum either, and its upload command omitted the
  `requiredHeaders` the store insists on. The confirmation-token step called the token a query
  parameter, two lines above the comment explaining why it is a fragment.
- **`api` and `worker` did not depend on the object store**, so `--wait` could report the stack ready
  before the bucket existed.

- **The coverage gate was scoring the identity module's 187 unit tests as zero.**
  `coverage.runsettings` named `GeneratedCodeAttribute` in `ExcludeByAttribute`, and coverlet 10.0.1
  does not exclude a source-generated class with that — it drops the whole assembly holding one from
  the report. `AppTemplate.Infrastructure.Auth` holds `SecurityEventLog`, a `LoggerMessage`
  partial, so its own coverage report contained no entry for it at all, and the 68.22% recorded for
  the module came entirely from the two integration suites. The exclusion is now an `ExcludeByFile`
  glob over `obj/`, which is where every source generator writes: measured to give every other
  assembly identical line counts, to the digit, and not to lose the module. Worth eight points of
  total coverage on tests that were already written and already passing. **The floor stays at 85.**
- **The Files loop's metrics and spans were produced and thrown away, and its own documentation said
  otherwise.** `FileInstruments` declared a `Meter` and an `ActivitySource`, and
  `WorkerObservabilityExtensions` named neither — so
  `apptemplate.worker.files.{iterations,registrations_purged,objects_reclaimed,deposits_inspected}`
  and every span of that source reached no collector, at full recording cost. Nothing caught it:
  `FileInstrumentsTests` listens with an in-process `MeterListener`, which sees a measurement whether
  or not anything exports it. This is the loop that decides whether a deposited file ever becomes
  readable.
  The reminder loop, meanwhile, had no diagnostics class at all — its own comments argued in prose
  for exactly the counter the other two loops have, and settled for a log line. It now has
  `apptemplate.worker.reminders.{iterations,notified}` and a span per pass, with `disabled` as one of
  the iteration outcomes so that a loop switched off by configuration reads differently from one that
  died.
  `ObservabilityRegistrationTests` is what stops this recurring: every `Meter` and `ActivitySource` a
  host declares must be named by that host's own `Common/Observability/` registration, `AddMeter` for
  one and `AddSource` for the other, and a host is discovered from the disk so a third one is covered
  the day it exists. Broken and watched to redden by removing the two calls again.
  **`SECURITY.md` accordingly stops advising an alert on the absence of
  `apptemplate.reminders.missed_cancellations` samples** — that counter fires only on a missed
  cancellation, so silence is its healthy state and it could never have been a heartbeat. The three
  iteration counters are, and are now exported.

- **An idempotency claim now carries a lease.** A process dying between claiming a key and completing
  it left the row in progress, and every retry got `409` until the 24-hour retention purge — an
  interrupted write was unretryable for a day, for an operation that may never have happened.
  `IdempotencyOptions:ClaimLease` bounds it, an expired claim is taken over by a conditional update
  whose zero-row result is the signal, and the filter no longer releases a claim whose write had
  already committed.
- **The two-step upload can complete against a real object store.** The upload grant signed
  `x-amz-sdk-checksum-algorithm: SHA256`, which names an algorithm and supplies nothing to check
  against: MinIO accepted the deposit, recorded no digest, and `IFileContentStore.DescribeAsync` then
  threw for want of one — so **every** file deposited through the two-step upload was unconfirmable and
  the Files feature could not work outside the in-memory double. The grant now carries
  `x-amz-checksum-sha256` with the digest the client declared at registration.
  **Breaking for a derived project:** `IFileContentStore.CreateUploadGrantAsync` takes the declared
  SHA-256 as a new parameter. It also closes a second hole for free — the store refuses content whose
  digest disagrees, so a grant authorises one body rather than any body of the right length and cannot
  be replayed to swap content after a file has been inspected and released.
- **Eleven configuration keys the application reads are now in the configuration guide**, which had
  promised since its first line that all of them were. Four sections had no table at all —
  `IdentityTokens`, `TwoFactor`, `ProblemTypes` and `ReminderWorker`, the last of which
  `deploy/kubernetes/configmap-worker.yaml` sets explicitly — plus `RefreshToken:RetentionInDays`,
  `Postmark:ApiBaseUrl`, `Postmark:MessageStream` and `OpenTelemetry:TracesSamplingRatio`. Two are
  worth naming on their own: `IdentityTokens:Lifespan` is email confirmation's token lifespan and
  defaults to **a day** where the two documented siblings are an hour, and `TwoFactor` holds the
  challenge lifetime and the recovery-code count that `SECURITY.md` describes in prose as though they
  were constants. The `Postmark` table also documented a `BaseAddress` key no options class has ever
  had, which is the failure mode the new rule's converse direction exists for.
- **`ConfirmEmailAsync` rotates the security stamp**, which is what makes the confirmation token
  single-use — the command documented it as such while the token stayed replayable until it expired.
- **The worker's container image builds again**, and the release workflow publishes it. Its restore
  layer was missing a project, which `dotnet restore` skips with a log line rather than an error, so
  the failure only appeared at publish time.
- **`dotnet new` regenerates every project guid.** Five were missing from the list, so two projects
  generated from this template shared them. Generated projects no longer carry a working document or a
  `.vs` cache.
- **A stale `<see cref="…"/>` or an unused `using` now fails the build.** Nine cross-references were
  wrong, one of them naming the wrong layer for a repository contract; forty-two unnecessary usings
  were in the tree while the formatting gate believed to catch them was green.

- **A failure the framework produced carried no `code`.** The API's contract is that a client
  branches on the `code` extension and never on prose, but only errors the application *authors* went
  through `ErrorResults` and got one. A body that is not JSON, a route segment failing its `:guid`
  constraint, a verb no action accepts and an unreadable media type all came back as a bare
  `ProblemDetails` — so the promise was broken on exactly the inputs a client is most likely to get
  wrong by accident. `AddApiProblemDetails` now fills the field in for those, and only for those: a
  `code` already set is never replaced.
- **Every error response from a controller action carried `Content-Type: application/json`
  instead of `application/problem+json`.** `ApiControllerBase`'s class-level
  `[Produces("application/json")]` is a result filter that unconditionally overwrites
  `ObjectResult.ContentTypes`, clobbering the media type `ErrorResults` sets on every failure. The
  attribute is removed; `System.Text.Json` is the only output formatter registered, so a success
  response still negotiates to JSON without it.
- **Rate limiting behind a proxy was ineffective.** The limiter partitions on
  `Connection.RemoteIpAddress`; with no forwarded-headers configuration every caller shared the
  proxy's single 10-request window, so the brute-force protection did not work in production.
- **A failed save destroyed pending domain events.** Catching `ConcurrencyConflictException`,
  reloading and re-saving — the documented recovery for a lost update — published nothing at all.
- **A committed transaction could be reported as failed.** An exception from a domain-event consumer
  escaped the interceptor and surfaced as a commit failure, inviting the caller to retry a write
  that had already been applied. Events after the throwing consumer were also dropped.
- **Refresh-token rotation was not single-use.** The liveness test lived on the `SELECT`, the
  `UPDATE` was keyed on the primary key alone, and the row carried no concurrency token, so two
  simultaneous presentations of one token both succeeded. Revocation is now a single conditional
  `ExecuteUpdate`, and zero affected rows routes to the replay path.
- **A stored row could produce an aggregate violating its own invariants.** `TodoList.Rehydrate`
  appended items without checking the cap, title uniqueness, ownership or nullity.
- **Deleting an aggregate absent from the identity map lost its domain events**, because marking it
  removed was a no-op when it was not already tracked.
- A child-only change rewrote every column of the root row, including its creation stamps.
- `Result<T>.Success` accepted `null`, producing a success carrying `null` under a non-nullable
  declaration — served to a client as a 200 with an empty body.
- Loading a list produced a root × items × tags cartesian product; the read is now a split query.
- The timing-equalisation decoy hash used a different hasher from the one used to verify, so a
  configuration change could silently reopen the account-enumeration timing oracle.
- CI collected coverage over the architecture tests, which fails: NetArchTest resolves types with
  `Type.GetType(name, throwOnError: true)` and that does not work against a Coverlet-instrumented
  assembly. Coverage now excludes that project, and every test still runs exactly once.

### Changed

- **The template ships no migration; `bootstrap` creates each context's first one.** The
  hand-conditioned `InitialCreate` of the business and authentication contexts is gone. The new
  `migration-initial` task, which `bootstrap` runs once the local tools are restored, runs
  `dotnet ef migrations add InitialCreate` on every context whose `Migrations` folder holds no model
  snapshot, for the project's own model and database, and the team commits the result. It leaves a
  context that has one alone; `migration-add`, `database-update`, `migration-bundle` and `verify`
  refuse, naming bootstrap, until it has run.
- **The email is the account's only identifier.** `POST /auth/register` takes `email` and
  `password`; `GET /auth/me` no longer carries `userName`; the account mails greet without a name;
  a passkey's display name and an account provisioned through an external provider use the address.
  ASP.NET Identity's `UserName` column stays and is kept equal to the email, moved with it when an
  email change is confirmed, so no migration is involved. `IdentitySeed:AdminUserName` (and the
  compose file's `SEED_ADMIN_USERNAME`) is removed: the seeded administrator signs in with
  `IdentitySeed:AdminEmail`.
- **Every container image is pinned by digest, as `name:tag@sha256:…`.** The compose services, the
  Dockerfiles' bases and `# syntax=` frontend, the Testcontainers fixtures and the images the Docker
  actions pull in the workflows (binfmt, the BuildKit daemon, the SBOM scanner, whose defaults
  floated). The Dockerfiles write their bases in `FROM` rather than through the
  `DOTNET_SDK_TAG`/`DOTNET_RUNTIME_TAG` arguments, which Dependabot could not update, and the
  runtime image drops its `org.opencontainers.image.base.name` label, which release provenance
  already records. The integration fixtures move from a floating `postgres:17-alpine` to the
  compose file's PostgreSQL 18.6 image. `ContainerImagePinningTests` and the workflow gate fail on
  an image without a digest, and on a fixture that runs anything the compose file does not.

- **The local object store is SeaweedFS, from its own project's image, and MinIO is gone.** MinIO
  stopped publishing images when it went source-only, and the `coollabsio/minio` rebuild the stack
  ran was a third party between the template and the source. `docker-compose.yml` now runs one
  `objectstore` service (`chrislusf/seaweedfs`, pinned by digest) that creates the bucket itself on
  start-up, so the `minio-bucket` one-shot service and the `9001` console are gone; the
  `Storage/` integration suite runs the same image through the core `Testcontainers` package, which
  replaces `Testcontainers.Minio`. Anonymous requests are still refused: the one S3 identity the
  service is created with is what turns them off. **Migration for a derived project:** rename
  `MINIO_ROOT_USER` and `MINIO_ROOT_PASSWORD` in `.env` to `STORAGE_ACCESS_KEY_ID` and
  `STORAGE_SECRET_ACCESS_KEY`, point `STORAGE_ENDPOINT` at `http://objectstore:9000`, and replace
  `minio minio-bucket` with `objectstore` in any `docker compose up` you script. Objects in the old
  `minio-data` volume are not migrated.

- **The background jobs' configuration speaks with one vocabulary, and `Worker` is gone from it.**
  The `MaintenanceWorker`, `ReminderWorker` and `FileWorker` sections become `Jobs:Maintenance`,
  `Jobs:Reminders` and `Jobs:Files`, and the deployment role `BackgroundJobs:Enabled` becomes
  `Jobs:Enabled` in the same `Jobs` section; the options classes follow (`JobsMaintenanceOptions`,
  `JobsRemindersOptions`, `JobsFilesOptions`, `JobsOptions`). The meters are renamed with them:
  `AppTemplate.Jobs.{Maintenance,Reminders,Files}` and the counters under `apptemplate.jobs.*`.
  Nothing is released, so no dashboard or deployment depends on the old names.
  **Migration for a derived project:** rename the keys in `appsettings.json`,
  `appsettings.Development.json`, `docker-compose.yml` and `.env`
  (`MaintenanceWorker__Interval` becomes `Jobs__Maintenance__Interval`, `BACKGROUND_JOBS_ENABLED`
  becomes `JOBS_ENABLED`, and so on for every key of the three sections).

- **`RateLimiting:AuthenticationPermitLimit` exists only with local accounts.** The authentication
  rate-limit policy is carried by the local-accounts controllers, so a project generated with
  `--auth external` or `--auth none` no longer receives the key, the validator rule, the policy
  registration or the appsettings row; its unit tests assert the global limit alone. A project with
  local accounts sees no change.

- **A public API (`--auth none`) refuses an `[Authorize]` action at start-up.** No authentication
  scheme exists in that variant, so the attribute previously surfaced as an unexplained 500 on
  every request. The host now walks the controller actions after mapping them and refuses to boot,
  naming the offenders; `[AllowAnonymous]` still overrides, and bringing a scheme back clears the
  refusal.

- **CI generates and verifies every supported option combination.** The template acceptance job is
  a six-leg matrix (the defaults, `--auth none` with its forced options, `--auth external` with `notes`,
  with `all` and with neither an example nor Files, and `--auth local` without Files, workflows or Sonar). Each leg checks that the
  template's name leaked nowhere, formats, builds, runs the Docker-free tests, compares the model of every
  context it generated and runs the generated project's own hygiene gates. A second job asserts that
  `--auth none` alone and with `--examples notes` are refused before any file is written.

- **Authentication speaks through nine intent-shaped ports instead of twenty.** `IAccountsService`,
  `IEmailTokensService`, `ISessionTokensService`, `ITwoFactorService`,
  `IAccountAdministrationService`, `IExternalIdentityVerifier`, `IExternalLoginsService`,
  `IAccountEmailFactory` and `ISecurityEventLog`, each with one adapter. Statuses a use case
  collapsed into one error are gone: email confirmation answers a `bool`, an unknown address on
  reset or email change is an invalid token, the four administrative statuses are one
  `AccountAdministrationOutcome`, and external verification returns the identity or `null`.
  `PortConventionTests` now caps a port at six operations instead of four. Routes, responses and
  error codes are unchanged.
- **The API composes local accounts behind one call, `AddAuthFeature()`.** It registers the use cases,
  the identity module, the refresh-token purge, the `auth-database` readiness check, the
  `Administrator` policy and the identity schema's development migration and seed, from
  `Features/Auth/Composition/`. The development bootstrap runs one step per module instead of naming
  the identity context. `DELETE /api/v1/maintenance/refresh-tokens/expired` moved to authentication's
  own controller with the same route, tag, policy and responses.
- **A reminder's recipient comes from a port Reminders owns, and authentication can be left out of
  the container.** `FireDueRemindersUseCase` resolves the owner's name and address through
  `IReminderRecipientDirectory` and hands them to `IReminderNotifier`; the host supplies
  `AccountReminderRecipientDirectory`, over the local accounts. The email module no longer references
  `AppTemplate.Application.Auth`, and a reminder whose owner has no account is cancelled instead of
  being marked fired without a mail. `ContainerCompositionTests.TheApiContainer_BuildsWithoutAuthentication`
  holds the result.
- **The `Identity` section is the only password policy.** The request validators no longer copy its
  floor of eight; they check presence and a 256-character ceiling, and the store judges the rest
  with the configured rules. A short password is refused on the same field with the same code, with
  the policy's own messages.
- **`AccountLockedOut` is decided by the login use case**, no longer by the account adapter. It is
  recorded on every sign-in that meets the lockout, as before; its documentation said otherwise.
- **The Files storage and scanning configuration moved under one `Files` section.** `Storage:*`
  is now `Files:Storage:S3:*` with the same keys, validated only when that provider is chosen;
  `ContentInspection` is now `Files:Scanning` with `Enabled`, `Host`, `Port` and
  `MaxScannableBytes` (`Enabled: true` requires `Host`). **Migration for a derived project:** rename
  the sections in configuration files and environment variables (`Storage__BucketName` becomes
  `Files__Storage__S3__BucketName`), and set `Files:Scanning:Enabled` where `ScannerHost` was set.
- **The Files content ports were reshaped.** `IFileContentStore` writes, reads, describes and
  deletes; signing moved to `IFileDirectTransfer`, which a store may not support;
  `IFileContentInspector` gave way to `IFileContentScanner`, with the head read and the type check
  now in the inspection use case; `IFileContentInventory.ListKeysAsync` resumes after a key
  (`startAfter`) instead of an opaque continuation token.

- **The API runs the periodic jobs; `AppTemplate.Worker` is gone.** The maintenance purges, the
  reminder pass and the three file passes start from `AppTemplate.Api` through one call,
  `AddBackgroundJobs()`, so a generated project starts with one application process and one image.
  `BackgroundJobs:Enabled` (default `true`) is the deployment role: `false` serves HTTP only and binds
  no job section, and with several instances it belongs on all but one. The `MaintenanceWorker`,
  `ReminderWorker` and `FileWorker` sections keep their names and keys, are validated when the jobs
  are enabled, and `docker-compose.yml` configures them on the `api` service. The use cases, their
  transactions and the reminder lease are untouched. A job's scope has no caller — `ICurrentUser`
  throws and the audit actor records nobody — while a request keeps its principal; the refresh-token
  purge registers itself from the authentication feature, so removing authentication removes it. The
  meters keep their `AppTemplate.Worker.*` names. **Migration for a derived project:** delete your
  worker's Compose service, Kubernetes manifests and image, move its `MaintenanceWorker`,
  `ReminderWorker` and `FileWorker` settings to the API's, and give the API the real `Jwt:Key` it
  already had — the placeholder key the worker used no longer has a process to live in.
- **Authentication owns its storage, and the module is `AppTemplate.Infrastructure.Auth`.**
  `AuthDbContext` maps the nine identity tables, the refresh-token grants and the data-protection
  key ring in the `identity` schema, with a migrations history of its own; `AppDbContext` keeps the
  business tables and the idempotency one and no longer derives from `IdentityDbContext`. One
  database and one connection string still — and therefore one connection pool, which is why
  `DatabaseOptions` moved to `AppTemplate.Infrastructure.Core` and both modules bind the same
  section into it. Adopting this in an existing project means four things: the namespace
  `AppTemplate.Infrastructure.Identity` is now `AppTemplate.Infrastructure.Auth` and
  `AddIdentityModule` is `AddAuthModule`; a module that owns a context takes
  `IContextUnitOfWork<TContext>` rather than the unnamed `IUnitOfWork`, which stays registered by
  the module owning the business context; both contexts must be migrated and health-checked; and the
  two initial migrations are regenerated rather than split, so a deployed database needs a real
  `DropTable`/`DropSchema` migration instead. The configuration sections keep their names —
  `Identity`, `IdentitySeed` and `IdentityTokens` name ASP.NET Identity's own concepts, and
  `IdentitySeed` is now bound by `AddAuthModule`.
- **Removing authentication is one coupling lighter.** The seeder belongs to the authentication
  module, so nothing in the business half is left needing what only that module supplies, and each
  half's initial migration records only its own tables. What is still to answer for is
  `IReminderNotifier`, whose only implementation resolves an authentication port to find the address
  a due reminder is rung at.
- **No infrastructure module references another.** Every module takes what it shares from the
  layer's SDK half, so the permission for a horizontal reference to the persistence module
  is withdrawn: the rule now reads "only the layer's Core horizontally", and the persistence module
  is a module like any other.

- **What a context saves through now lives in `AppTemplate.Infrastructure.Core`**, not in the
  persistence module: `EfUnitOfWork` — generic over `DbContext` rather than one named context — the
  three save interceptors, the aggregate-tracker base, and the system clock. A module registers its
  commit boundary with `AddContextUnitOfWork<TContext>()`, which is enough to commit, and attaches
  only the mechanisms its rows need where its context's options are built — `UseAggregateFlushing`,
  `UseAuditStamping` and `UseDomainEventDispatch`, in that order, after `AddSavingInterceptors()`
  has registered them. Adopting this in an existing project means two things: the
  namespaces `AppTemplate.Infrastructure.Persistence.Common.{Saving,Time}` are now
  `AppTemplate.Infrastructure.Core.Common.{Saving,Time}`, and a module that registered those types
  by name registers them by call instead — every adapter of an application port behind these calls
  is `internal`, which is what stops a second module from composing one by naming it.
  The idempotency store stays in the persistence module: it owns a table, and which context owns
  that table is not a question this move answers.

- **Tests run on Microsoft.Testing.Platform, and `dotnet test` takes different switches.**
  `global.json` names the runner, each test project builds as a console application hosting its own
  runner, and one invocation runs the whole solution in parallel — no per-project loop, and the
  architecture suite no longer needs a collector-free invocation of its own. The switches are not
  interchangeable with the VSTest ones a derived project may have copied into its own scripts:
  `--logger` and `--collect` are gone, replaced by `--report-xunit-trx` and `--coverage`, and
  `--settings` is accepted and then silently ignored, so coverage settings must arrive through
  `--coverage-settings`. `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` and
  `coverlet.collector` are gone with it; `xunit.v3` 4.0.0 requires the platform, and coverlet's own
  collector does not support it on .NET 10. Adopting this in an existing project means editing every
  place a test command is written down.
- **`coverage.runsettings` is a different file for a different engine.** Coverage is collected by the
  extension the platform ships, which takes .NET regular expressions where coverlet took globs, so
  every filter in that file is rewritten. It also counts sequence points rather than lines: the same
  code and the same tests measure 6,215 lines where coverlet measured 8,704, and score four points
  higher over them. Every figure in `coverage.minimum` before the `extension` rows is on the old
  scale and not comparable.
- **The coverage floor is 88, up from 85.** A floor is worth what its margin is, and re-basing the
  measurement left 85 protecting less than it used to. 88 is set against the lower of the two
  configurations measured, so a local Debug run cannot fail a gate that CI's Release run would pass.
- **The coverage floor is 90, up from 88**, re-measured with Docker present so both integration
  suites contribute: 94.87% in Debug and 96.09% in Release, over 3,328 tests. Same rule as the
  move before it — the margin is what is held constant and the number follows, so 88 against a
  higher measurement was the same figure protecting less. Still set against the Debug row, which
  is the lower of the two. Two of the fifteen assemblies sit under the floor and the total is what
  the gate enforces; `coverage.minimum` names them.
- **`Directory.Build.targets` is new, and carries one property.** `<OutputType>Exe</OutputType>` for
  every project with `IsTestProject`. It cannot live in `Directory.Build.props`, which is imported
  before a project's own body, where `IsTestProject` is still empty.
- **A mail's subject is no longer configured.** `EmailConfirmation:Subject`, `PasswordReset:Subject`
  and `EmailChange:Subject` are gone; the subject is the template's `<title>`. They were a second
  statement of the same fact and had already drifted from it — the registration mail was being
  delivered with an English subject over a French body.
- **The README's error-code table now covers all 49 codes**, in three tables. It documented 14, while
  telling clients to branch on `code`; `auth.forbidden`, which every refused administration call
  carries, was not among them.
- **The README described two of the four file states.** `status` reads `pending`, `deposited`,
  `available` or `quarantined`, and `confirm` answers `deposited` — the value a client is most likely
  to read, and the one the document did not mention.
- **`request.malformed` is not what a wrong-typed query value returns.** The README and two request
  records promised one vocabulary for a shape error and another for a broken rule; the response
  factory has stamped `request.validationFailed` on both since it was introduced, deliberately and
  under test. The documentation now says what the code does.
- **`GET …/items/{id}/reminders` answers `200` with an empty list for an item that is not there**,
  which is now written down as the deliberate exception it is: a reminder outlives the item it is
  about, and this is the only route that can show a cancelled one.
- **`NoResponse_CarriesALinkHeader` watched for the two spellings this repository never uses.** It
  now also watches `Headers.Link`, which is the house idiom — every response header here is written
  through the strongly-typed property — and each needle set has a test proving it detects what it
  names and leaves ordinary code alone.
- **`coverage.minimum` and `coverage.runsettings` pointed at `tasks.ps1`**, deleted when the tooling
  moved to C#, and told the reader to run it.
- **`CONTRIBUTING.md` said `compose-up` starts PostgreSQL and mailpit.** It starts the whole stack.

- **Every infrastructure module now has the same shape: `Common/<Responsibility>/` plus
  `Features/<Feature>/<Responsibility>/`.** `AppTemplate.Infrastructure.Auth` had forty files in
  ten subject folders at its root and `AppTemplate.Infrastructure.Storage` nine in three, with
  neither a `Common/` nor a `Features/`, while the other three modules had both. A folder under
  `Features/` is the plural of the nature word its files carry — a `…Service` is in `Services/` and
  `Services/` holds nothing else, as a `…Repository` has always been in `Repositories/` — so a type
  name tells you its folder and a folder tells you what is in it. Uniformity beats local logic here
  on purpose: several folders hold a single file, and reading one infrastructure module now teaches
  you how to read the next. No type was renamed and no port was touched; the two modules' public
  surface is the same set of classes at new namespaces. It also puts `BucketBudget` and
  `ScannerBudget` side by side in `Common/Budgets/` — they say the same thing about two
  dependencies the outbound HTTP policy cannot reach, and each already cited the other — and moves
  `IdentityTokenOptions` to `Common/Options/`, since it sets one lifespan for every provider
  `AddDefaultTokenProviders` registers rather than belonging to any one subject.
  **Migration for a derived project:** every namespace under
  `AppTemplate.Infrastructure.{Identity,Storage}` changed, so a `using` of one will not compile.
  Fifty-one files moved and fifty-five referenced them. There is no configuration key, database
  column or wire format involved — it is a rename, and the compiler names every site.
  `LayoutConventionTests` now also fails the build for an infrastructure module absent from its two
  vocabulary dictionaries, which is what let these two drift: the previous guard could only catch a
  project listed *without* the folder it named, never one on disk that nobody listed.
- **`AppTemplate.Worker` no longer receives the API's `Jwt:Key`.** It still needs the `Jwt` section
  — it composes the identity module, and `JwtOptionsValidator` runs at startup — but it signs and
  verifies nothing, so `docker-compose.yml` and `deploy/kubernetes/configmap-worker.yaml` now give
  it a fixed placeholder and only the API's Deployment references the real key. `Jwt:Issuer` and
  `Jwt:Audience` stay identical across both hosts.
  **Migration for a derived project:** drop the `Jwt__Key` `secretKeyRef` from your worker
  Deployment and set `Jwt__Key` to any non-blank value of at least 32 bytes in its ConfigMap. No
  configuration *key* changed, so nothing fails if you do not — you simply keep handing a signing
  key to a process that never uses it.
- **The seven migrations that accumulated while the schema was still moving are recomposed into
  exactly two: `InitialCreate` (`identity` and `platform` — the schema every derived project keeps)
  and `AddExampleFeatures` (`todo` and `reminders`, and nothing else).** Net effect only: every table,
  column and index that existed before still exists after, in the same shape. This is what makes
  `docs/REMOVING-THE-EXAMPLE-FEATURES.md`'s migration step a `rm` of one file pair instead of a
  generated `DropTable` migration — a project that deletes the example features before ever running a
  migration against a real database never has their schema to begin with.
- **One closed folder vocabulary per layer, and one public type per file**. Each
  use case owns a folder holding its command, interface, implementation and validator; each port
  owns a folder holding its interface and the messages it exchanges. Architecture tests read the
  source tree and refuse a folder outside the vocabulary, an empty folder, a file declaring two
  public types, and a use-case folder that does not name what is inside it.
- **A repository contract lives in the Domain; every other port lives in Application**. The domain's `Stores/` folder is now `Repositories/`, after the contract it has
  always held; `Store` is kept for a technical contract with no aggregate behind it.

- **BREAKING: the project prefix is `AppTemplate`, not `CA`.** Every project, namespace, `.sln`/
  `.csproj`/`.http` file name, `InternalsVisibleTo`, and `.editorconfig` path-scoped section is
  renamed — CA.Domain → `AppTemplate.Domain`, CA.Api → `AppTemplate.Api`, CA.sln →
  `AppTemplate.sln`, and so on for every module and test project. The rename exists because
  `dotnet new`'s `sourceName` replaces its token by literal substring match: a `sourceName` of `CA`
  would have rewritten the analyzer rule IDs in `.editorconfig` (`CA1000`, `CA1707`, …) into
  garbage in every generated project. `AppTemplate` cannot collide with a `CAxxxx` id now or in the
  future. **Anyone who forked this repository before this change must merge or reapply that rename
  by hand** — there is no automated migration path, because there is no way to distinguish "this
  repository's own `CA` token" from an adopter's unrelated code that happens to contain `CA` once
  the fork has diverged.
- Compose's project name and the API image tag are now `app-template`/`app-template-api` (was
  `ca-template`/`ca-api`); `POSTGRES_DB`/`POSTGRES_USER` are now the generic `appdb`/`appuser` (was
  `ca_template`/`ca_app`) — generic on purpose, so a generated project's database credentials do not
  encode its name.
- `Features/<F>/DomainEvents/` is now `Features/<F>/Consumers/` — the folder holds consumers, while
  the Domain's `Events/` holds the event types.
- Feature-level error catalogues moved to `Features/<F>/Errors/`.
- **`IAuthService` is gone.** The six-method façade port is replaced by five narrow capability ports
  (`IUserAccounts`, `IEmailConfirmationTokens`, `IAccessTokenIssuer`, `IRefreshTokenGrants`,
  `IConfirmationEmailComposer`), and the sequencing moved from the Identity adapter into the Auth use
  cases — which is what finally gives `IEmailSender` a consumer in the layer that declares it. The
  refusal reasons are now explicit enums, so collapsing them to one client-facing error is a decision
  a test can watch rather than something invisible inside `SignInManager`.
- Auth request records now live in the file of the use case that accepts them, responses in
  `Features/Auth/Dtos/`, one validator per file — the shape TodoLists already had. `Contracts/`
  is gone.
- The Identity module's folders are `Bearer/`, `Notifications/`, `Options/`, `Templates/`, `Tokens/`
  and `Users/`; `Authentication/` is gone, so composing a mail is no longer filed under
  authentication.
- The two OpenAPI endpoints are mapped `.AllowAnonymous()`. They previously answered **401** in
  Development, because the default-deny fallback policy caught them — the API-reference page has
  never been reachable.
- `ITodoListRepository.GetAsync` no longer defaults its `CancellationToken`, making a dropped token
  visible at the call site.
- `DomainException` is `sealed` and always carries a message.
- Refresh-token primary keys are UUIDv7, matching the domain and giving index locality.

### Removed

- **The reminder claim: `Reminder.TryClaim`, `ReleaseClaim`, `ClaimedAt` and the stale-claim timeout.**
  The claim was taken in memory and settled — released on a failure, kept on success — before any
  commit, so it never reached the store while a reminder was still pending: the state the timeout
  exists to recover from could not occur, and a second replica never saw it. The leader lease is the
  exclusivity, and delivery is at-least-once with or without it. **The `claimedAt` field is gone from
  the reminder response** — it was null on every pending reminder and, on a fired one, only restated
  when it fired; read `notifiedAt`. The initial migration no longer has a `ClaimedAt` column on
  `Reminders`.
- The `ValueObject` base class and its tests. Nothing derived from it: value objects in this
  template are `record`s, which is the idiom it now demonstrates without a second one alongside.
- The `Required by EF Core` parameterless constructors on the domain entities. EF maps persistence
  models, never the domain types, so they were dead code and a persistence concern in the Domain.
- Two unit tests asserting guarantees they could not verify — each configured a substitute and then
  asserted what it had just configured. The real guarantees are pinned where the behaviour lives.

### Deliberately not added

Each of these was investigated and refused, and the record says why so the next person does not
repeat the investigation. A template's value is as much in what it refuses as in what it ships.

| Capability | In one line |
|---|---|
| A filter expression language (OData `$filter`, RSQL) | Makes query cost unbounded and the whitelist unprovable; the typed surface can be read off a type. |
| RFC 8288 `Link` headers for paging | A second statement of next-page that can disagree with the envelope. |
| An outbox for domain events | At-least-once is a contract on every consumer; the effect re-derives its own precondition instead, and the divergence is counted. |
| A security-stamp cache | Invalidating at the rotation points does not propagate between instances, so the observable promise stays "within at most the TTL" and the invalidation buys nothing. |
| Rate limiting partitioned by identity | The limiter runs before authentication, so the principal is always anonymous where the partition key is computed. Moving authentication earlier would make every request the limiter is about to reject pay for a bearer validation first. |
| A paginated user search | Every other endpoint in the authentication vertical spends its effort not revealing whether an address exists; listing them all in one call would contradict that effort. |
| A caller id on `ICurrentUser` | Nothing would populate it until machine-to-machine authentication exists, and a member that is never set makes every consuming use case imply a capability the template does not have. |
| Listing and revoking active sessions | Rotation inserts a new row per refresh, so the id a client read would be dead within the access token's lifetime and `DELETE` would fail silently against a live session. It needs a session id stable across rotation first — a column, not an endpoint. |
| `PATCH` (JSON Patch or Merge Patch) | Patching a representation lets a caller assemble a state change no aggregate operation authorises. |
| Output caching | Every response is per-user, so it either serves the wrong data or has no hit rate. |
| `Deprecation`/`Sunset` headers | One version ships, so any date emitted would be invented. |
| A queryable audit trail | A table the app can `UPDATE` through its own connection has the appearance of an audit trail without the property. |
| Feature flags through OpenFeature | Every loop already has an `Enabled` key an operator can flip without a deploy, and `IOptionsMonitor` reloads them — so the kill switch exists and a vendor-neutral abstraction over one in-process provider would be an abstraction with one implementation, which this repository calls a guessed abstraction. Add it when a second provider is real. |
| A CAPTCHA on registration | It is a real anti-abuse tool, but it puts a vendor on the critical path of authentication for a template that already has per-address rate limiting and account lockout. Named as an extension point rather than shipped. |
| SMS or push for `IReminderNotifier` | The port already has two adapters; a third channel proves nothing the second did not, and adds a vendor. |
| Redis, for the rate limiter or a cache | The seam exists so an adapter can be written; the dependency does not, because this template refused output caching and the security-stamp cache and so has no other use for one. |
| Soft delete / restore | An invisible predicate on every read of every feature, where one omission leaks deleted rows silently. |

### Known gaps

Stated rather than left to be discovered:

- **Domain-event delivery is best-effort.** Consumers of one event are now isolated from each other,
  so one throwing no longer cancels its siblings — but the throwing consumer's own side effect is
  still lost, and a process that dies between the commit and the dispatch loop loses every consumer
  for that save. Closing this needs an outbox, which is refused for the reasons in
  no outbox; add one before relying on a consumer whose absence a user would notice.
- **Idempotency retention is enforced by a purge you must schedule.** `Idempotency:Retention` only
  stamps each row's `ExpiresAt`. Until `DELETE /api/v1/maintenance/idempotency-keys/expired` runs,
  a completed key stays replayable past its retention and the table grows.
- `ConfigureJwtBearerOptions` builds `ProblemDetails` and owns the `auth.required` /
  `auth.forbidden` codes, so the wire format for auth failures has an owner in the infrastructure
  layer as well as in the API.
- `UserManager` and `SignInManager` accept no `CancellationToken`, so cancellation in
  `IUserAccounts` and `IEmailConfirmationTokens` is observed on entry only and cannot be
  propagated to the I/O.

[Unreleased]: https://github.com/OWNER/REPO/compare/main...HEAD
