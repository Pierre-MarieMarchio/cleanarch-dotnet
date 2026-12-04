# PresentationAppMcp

The presentation project beside the API: an MCP server whose tools call the use cases in its own
process, for the caller its credential names. [Presentation project](../../../docs/features/presentation.md)
describes it.

## Create the project

The folder holds the whole project, written in the shape `dotnet new mcpserver --transport remote`
gives an MCP server at the version scaffold.json names; no template runs. From the project root:

```bash
dotnet cleanarch add presentation --name PresentationAppMcp
```

`bootstrap` runs the same step. It needs no network: it removes scaffold.json, adds the project and
its tests to the solution and formats them. Commit the project: from then on the step leaves it
alone.

## Connect a client

The server answers on `/mcp`, at `http://localhost:5190/mcp` under `dotnet run` and at the port
`PRESENTATION_PRESENTATION_APP_MCP_HOST_PORT` sets in Compose.
<!--#if (localAuth)-->
A client sends an access key a signed-in user created with `POST /api/v1/auth/access-keys`, as an
`Authorization: Bearer` header.
<!--#endif-->
<!--#if (externalAuth)-->
A client signs its user in at the provider the protected resource metadata names, for a token whose
audience is `Mcp:Resource`.
<!--#endif-->

## Joining a project generated without one

A project generated without an MCP server takes it later, at the project root:

```bash
dotnet new cleanarch-presentation -n Mcp --framework mcp --project-name AppTemplate
```

Pass the project's `--auth`, `--examples`, `--files`, `--database`, `--code-host`, `--agent-files` and
`--has-api` too when they are not the defaults: the project's files are written for them.

It writes this folder, its tests, `docs/features/presentation.md` and its decision.
<!--#if (localAuth)-->
It also writes the access keys' own files, their tests and their decision.
<!--#endif-->
The lines `--presentation` writes in files the item template cannot edit are listed below, each placed by the
lines it goes beside. One command makes them all, leaving those in place already, or none when one of
those lines is not found exactly once:

```bash
dotnet cleanarch add presentation --name PresentationAppMcp
```

It then creates the project as above; commit it.
<!--#if (localAuth)-->
The edits bring the access keys the server's callers present, whose table changes the
identity context's model: in a project whose migrations exist already, add one:

```bash
dotnet cleanarch migrations add AddAccessKeys --context auth
```

<!--#endif-->
`dotnet cleanarch add presentation` alone also runs the `dotnet new`, reading the options from
`cleanarch.json`. The edits, to make by hand where the command stops:

<!--#if (localAuth)-->
- in `src/Application/AT.Application.Auth/Features/SecurityEvents/Ports/SecurityEventLog/SecurityEventKind.cs`, after the line:

  ```csharp
      PasskeySignInFailed,
  ```

  add:

  ```csharp

      AccessKeyCreated,

      AccessKeyRevoked,
  ```

- in `src/Application/AT.Application.Auth/Features/SecurityEvents/Ports/SecurityEventLog/SecurityEvent.cs`, after the line:

  ```csharp
          new(SecurityEventKind.PasskeySignInFailed, userId);
  ```

  add:

  ```csharp

      public static SecurityEvent AccessKeyCreated(Guid userId) =>
          new(SecurityEventKind.AccessKeyCreated, userId);

      public static SecurityEvent AccessKeyRevoked(Guid userId) =>
          new(SecurityEventKind.AccessKeyRevoked, userId);
  ```

- in `src/Infrastructure/AT.Infrastructure.Auth/Features/SecurityEvents/Adapters/Services/SecurityEventLog.cs`, after the lines:

  ```csharp
                  LogPasskeySignInFailed(logger, securityEvent.UserId);
                  break;

  ```

  add:

  ```csharp
              case SecurityEventKind.AccessKeyCreated:
                  LogAccessKeyCreated(logger, securityEvent.UserId);
                  break;

              case SecurityEventKind.AccessKeyRevoked:
                  LogAccessKeyRevoked(logger, securityEvent.UserId);
                  break;

  ```

- in `src/Infrastructure/AT.Infrastructure.Auth/Features/SecurityEvents/Adapters/Services/SecurityEventLog.cs`, after the line:

  ```csharp
      private static partial void LogPasskeySignInFailed(ILogger logger, Guid? userId);
  ```

  add:

  ```csharp

      [LoggerMessage(Level = LogLevel.Information, Message = "An access key was created for user {UserId}.")]
      private static partial void LogAccessKeyCreated(ILogger logger, Guid? userId);

      [LoggerMessage(Level = LogLevel.Information, Message = "An access key of user {UserId} was revoked.")]
      private static partial void LogAccessKeyRevoked(ILogger logger, Guid? userId);
  ```

- in `src/Application/AT.Application.Auth/AppTemplate.Application.Auth.csproj`, after the line:

  ```xml
      <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
  ```

  add:

  ```xml
      <PackageReference Include="Microsoft.Extensions.Options.ConfigurationExtensions" />
  ```

- in `src/Application/AT.Application.Auth/ApplicationAuthModule.cs`, after the line:

  ```csharp
  using AppTemplate.Application.Auth.Common.Policies;
  ```

  add:

  ```csharp
  using AppTemplate.Application.Auth.Features.AccessKeys.Configuration.Options;
  ```

- in `src/Application/AT.Application.Auth/ApplicationAuthModule.cs`, after the line:

  ```csharp
  using Microsoft.Extensions.DependencyInjection;
  ```

  add:

  ```csharp
  using Microsoft.Extensions.DependencyInjection.Extensions;
  using Microsoft.Extensions.Options;
  ```

- in `src/Application/AT.Application.Auth/ApplicationAuthModule.cs`, after the line:

  ```csharp
          services.AddScoped<ReAuthenticationPolicy>();
  ```

  add:

  ```csharp

          services.AddOptions<AccessKeysOptions>()
              .BindConfiguration(AccessKeysOptions.SectionName)
              .ValidateOnStart();
          services.TryAddEnumerable(
              ServiceDescriptor.Singleton<IValidateOptions<AccessKeysOptions>, AccessKeysOptionsValidator>());
  ```

- in `src/Application/AT.Application.Auth/Features/Accounts/UseCases/Commands/ResetPassword/ResetPassword.cs`, before the line:

  ```csharp
  using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
  ```

  add:

  ```csharp
  using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
  ```

- in `src/Application/AT.Application.Auth/Features/Accounts/UseCases/Commands/ResetPassword/ResetPassword.cs`, after the line:

  ```csharp
      IEmailTokensService emailTokens,
  ```

  add:

  ```csharp
      IAccessKeysService accessKeys,
  ```

- in `src/Application/AT.Application.Auth/Features/Accounts/UseCases/Commands/ResetPassword/ResetPassword.cs`, before the line:

  ```csharp
          await credentialInvalidation.InvalidateAsync(userId, cancellationToken);
  ```

  add:

  ```csharp
          await accessKeys.RevokeAllAsync(userId, cancellationToken);
  ```

- in `src/Application/AT.Application.Auth/Features/Accounts/UseCases/Commands/LockAccount/LockAccount.cs`, before the line:

  ```csharp
  using AppTemplate.Application.Auth.Features.Accounts.Model.Errors;
  ```

  add:

  ```csharp
  using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
  ```

- in `src/Application/AT.Application.Auth/Features/Accounts/UseCases/Commands/LockAccount/LockAccount.cs`, after the line:

  ```csharp
      CredentialInvalidationPolicy credentialInvalidation,
  ```

  add:

  ```csharp
      IAccessKeysService accessKeys,
  ```

- in `src/Application/AT.Application.Auth/Features/Accounts/UseCases/Commands/LockAccount/LockAccount.cs`, before the line:

  ```csharp
          await credentialInvalidation.InvalidateAsync(request.UserId, cancellationToken);
  ```

  add:

  ```csharp
          await accessKeys.RevokeAllAsync(request.UserId, cancellationToken);
  ```

- in `tests/Architecture/AT.Architecture.Tests/Rules/PortConventionTests.cs`, before the line:

  ```csharp
          "Accounts: 15",
  ```

  add:

  ```csharp
          "AccessKeys: 4",
  ```

- in `tests/Architecture/AT.Architecture.Tests/Rules/LayoutConventionTests.cs`, before the line:

  ```csharp
                  "Model/Errors", "Model/Policies", "Ports", "UseCases",
  ```

  add:

  ```csharp
                  "Configuration/Options",
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/AppTemplate.Application.Auth.UnitTests.csproj`, before the line:

  ```xml
      <PackageReference Include="Microsoft.Extensions.DependencyInjection" />
  ```

  add:

  ```xml
      <PackageReference Include="Microsoft.Extensions.Configuration" />
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/ResetPassword/ResetPasswordTests.cs`, before the line:

  ```csharp
  using AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;
  ```

  add:

  ```csharp
  using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/ResetPassword/ResetPasswordTests.cs`, after the line:

  ```csharp
      private readonly ISecurityStampService _securityStamps = Substitute.For<ISecurityStampService>();
  ```

  add:

  ```csharp
      private readonly IAccessKeysService _accessKeys = Substitute.For<IAccessKeysService>();
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/ResetPassword/ResetPasswordTests.cs`, after the line:

  ```csharp
                  _emailTokens,
  ```

  add:

  ```csharp
                  _accessKeys,
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/ResetPassword/ResetPasswordTests.cs`, before the line:

  ```csharp
      private static ResetPasswordCommand ARequest() => new("someone@example.com", "a-token", "correct horse battery");
  ```

  add:

  ```csharp
      [Fact]
      public async Task AStampThatCannotTurn_StillLeavesTheAccessKeysRevoked()
      {
          var userId = Guid.CreateVersion7();
          GivenTheOutcomeIs(PasswordResetOutcome.Succeeded(userId));
          _securityStamps.RotateAsync(userId, Arg.Any<CancellationToken>())
              .Returns(Task.FromException<bool>(new InvalidOperationException("lost the race twice")));

          await Should.ThrowAsync<InvalidOperationException>(() => _useCase.Handle(ARequest(), TestToken).AsTask());

          await _accessKeys.Received(1).RevokeAllAsync(userId, Arg.Any<CancellationToken>());
      }

  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/LockAccount/LockAccountTests.cs`, before the line:

  ```csharp
  using AppTemplate.Application.Auth.Features.Accounts.Ports.AccountAdministration;
  ```

  add:

  ```csharp
  using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/LockAccount/LockAccountTests.cs`, after the line:

  ```csharp
      private readonly ISecurityStampService _securityStamps = Substitute.For<ISecurityStampService>();
  ```

  add:

  ```csharp
      private readonly IAccessKeysService _accessKeys = Substitute.For<IAccessKeysService>();
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/LockAccount/LockAccountTests.cs`, after the line:

  ```csharp
                  TheCredentialInvalidationPolicy.Over(_sessionTokens, _securityEventLog, _securityStamps),
  ```

  add:

  ```csharp
                  _accessKeys,
  ```

- in `tests/Application/AT.Application.Auth.UnitTests/Features/Accounts/UseCases/Commands/LockAccount/LockAccountTests.cs`, before the line:

  ```csharp
      private void GivenTheOutcomeIs(AccountAdministrationOutcome outcome) =>
  ```

  add:

  ```csharp
      [Fact]
      public async Task AStampThatCannotTurn_StillLeavesTheAccessKeysRevoked()
      {
          GivenTheOutcomeIs(AccountAdministrationOutcome.Applied);
          _securityStamps.RotateAsync(_targetId, Arg.Any<CancellationToken>())
              .Returns(Task.FromException<bool>(new InvalidOperationException("lost the race twice")));

          await Should.ThrowAsync<InvalidOperationException>(
              () => UseCase().Handle(new LockAccountCommand(_targetId), TestToken).AsTask());

          await _accessKeys.Received(1).RevokeAllAsync(_targetId, Arg.Any<CancellationToken>());
      }

  ```

- in `docs/reference/api.md`, after the line:

  ```markdown
  | POST | `/passkeys/{credentialId}/remove` † | 204 | Re-authenticates; removes one, ends every other session. |
  ```

  add:

  ```markdown
  | POST | `/access-keys` † | 201 | A name, `read` and/or `write` scopes and an `expiresAt` within `AccessKeys:MaximumLifetimeInDays`, that maximum when absent and `request.validationFailed` on `expiresAt` beyond it; re-authenticates; the only response that carries the key. |
  | GET | `/access-keys` | 200 | The caller's live access keys, newest first, without their secrets. |
  | DELETE | `/access-keys/{accessKeyId}` | 204 | Revokes one of the caller's access keys. |
  ```

- in `docs/reference/api.md`, after the line:

  ```markdown
  | `auth.passkey.registrationRejected` | 400 | The ceremony verified, but the store refused the credential |
  ```

  add:

  ```markdown
  | `auth.accessKey.notFound` | 404 | An access key that is not the caller's, or is already revoked or expired |
  | `auth.accessKey.limitReached` | 409 | Creating an access key while the account holds 25 live ones |
  | `auth.accessKey.invalid` | 401 | Answered by a host that accepts access keys, never by this API: a malformed, unknown, revoked or expired key, or one whose account may not sign in |
  ```

- in `docs/features/authentication.md`, replace the lines:

  ```markdown
  The policy guards deleting the account, changing its email address, disarming the second factor, and
  registering or removing a passkey.
  ```

  with:

  ```markdown
  The policy guards deleting the account, changing its email address, disarming the second factor,
  registering or removing a passkey, and creating an access key.
  ```

- in `docs/features/authentication.md`, before the line:

  ```markdown
  ### Signing in with Google, Microsoft or Apple
  ```

  add:

  ```markdown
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

  ```

- in `docs/reference/configuration.md`, after the line:

  ```markdown
  | `RetentionInDays` | int | `7` | 1–90. How long an expired grant's row is kept, so a late replay is still recognised, before the maintenance job purges it. |
  ```

  add:

  ```markdown

  ### `AccessKeys`

  | Key | Type | Default | Notes |
  |---|---|---|---|
  | `MaximumLifetimeInDays` | int | `90` | 1–365. The longest an access key lives: a request without an expiry gets it, one beyond it is refused, and a key stored without an expiry expires at its creation plus it. |
  ```

<!--#endif-->
- in `.dockerignore`, after the line:

  ```text
  **/appsettings*.json
  ```

  add:

  ```text
  !src/Presentation/AT.PresentationAppMcp/appsettings.json
  ```

<!--#if (sendsEmail)-->
- in `.env.example`, before the line:

  ```bash
  # Mailpit host ports, loopback only: the web UI is where the mails land.
  ```
<!--#endif-->
<!--#if (!sendsEmail)-->
- in `.env.example`, before the line:

  ```bash
  # Authentication:External section: your OpenID Connect provider's issuer URL and this API's identifier there, both required.
  ```
<!--#endif-->

  add:

  ```bash
  # The MCP server, loopback only.
  PRESENTATION_PRESENTATION_APP_MCP_HOST_PORT=8091

  ```

<!--#if (sendsEmail)-->
- in `docs/getting-started/first-run.md`, before the line:

  ```markdown
  | Mailpit, where mails land | <http://localhost:8025> |
  ```
<!--#endif-->
<!--#if (!sendsEmail && postgreSql)-->
- in `docs/getting-started/first-run.md`, before the line:

  ```markdown
  | PostgreSQL | `127.0.0.1:5432` |
  ```
<!--#endif-->
<!--#if (!sendsEmail && sqlServer)-->
- in `docs/getting-started/first-run.md`, before the line:

  ```markdown
  | SQL Server | `127.0.0.1:1433` |
  ```
<!--#endif-->
<!--#if (!sendsEmail && sqlite && files)-->
- in `docs/getting-started/first-run.md`, before the line:

  ```markdown
  | Object store (SeaweedFS, S3 API) | <http://localhost:9000> |
  ```
<!--#endif-->
<!--#if (!sendsEmail && sqlite && !files)-->
- in `docs/getting-started/first-run.md`, after the line:

  ```markdown
  | Scalar, the OpenAPI UI (Development only) | <http://localhost:8080/scalar/v1> |
  ```
<!--#endif-->

  add:

  ```markdown
  | The MCP server | <http://localhost:8091/mcp> |
  ```

<!--#if (sendsEmail)-->
- in `README.md`, before the line:

  ```markdown
  | Mailpit | <http://localhost:8025> |
  ```
<!--#endif-->
<!--#if (!sendsEmail && api)-->
- in `README.md`, after the line:

  ```markdown
  | Scalar, the OpenAPI UI | <http://localhost:8080/scalar/v1> |
  ```
<!--#endif-->
<!--#if (!sendsEmail && !api)-->
- in `README.md`, after the lines:

  ```markdown
  | Service | Address |
  |---|---|
  ```
<!--#endif-->

  add:

  ```markdown
  | The MCP server | <http://localhost:8091/mcp> |
  ```

<!--#if (externalAuth)-->
- in `.env.example`, after the line:

  ```bash
  EXTERNAL_AUTH_ADMINISTRATOR_ROLE=Admin
  ```

  add:

  ```bash
  # Mcp section: the address MCP clients connect to, the audience of the tokens the provider issues for the MCP server.
  MCP_RESOURCE=http://localhost:8091/mcp
  ```

<!--#endif-->
- in `Directory.Packages.props`, before the line:

  ```xml
    <!-- Every OpenTelemetry package moves together. -->
  ```

  add:

  ```xml
    <ItemGroup Label="MCP server">
      <PackageVersion Include="ModelContextProtocol.AspNetCore" Version="2.4.0" />
    </ItemGroup>

  ```

<!--#if (sendsEmail)-->
- in `docker-compose.yml`, after the mailpit service's last lines:

  ```yaml
        - "${STACK_PUBLISH_ADDRESS:-127.0.0.1}:${MAILPIT_SMTP_PORT:-1025}:1025"
      networks: [backend]

  ```
<!--#endif-->
<!--#if (!sendsEmail && serverDatabase)-->
- in `docker-compose.yml`, after the database service's last lines:

  ```yaml
        service: db
      networks: [backend]

  ```
<!--#endif-->
<!--#if (!sendsEmail && sqlite)-->
- in `docker-compose.yml`, after the line:

  ```yaml
  services:
  ```
<!--#endif-->

  add:

  ```yaml
    presentation-presentation-app-mcp:
      # The MCP server reads the hosts' settings with its own composition, and runs neither jobs nor migrations.
      extends:
        file: docker-compose.database.yml
        service: database-client
      image: app-template-presentation-app-mcp:dev
      build:
        context: .
        args:
          PROJECT: src/Presentation/AT.PresentationAppMcp
      restart: unless-stopped
      environment:
        <<: *host-environment
  <!--#if (externalAuth)-->
        Mcp__Resource: ${MCP_RESOURCE:-http://localhost:8091/mcp}
  <!--#endif-->
      ports:
        - "${STACK_PUBLISH_ADDRESS:-127.0.0.1}:${PRESENTATION_PRESENTATION_APP_MCP_HOST_PORT:-8091}:8080"
      depends_on:
        migrate:
          condition: service_completed_successfully
  <!--#if (api)-->
        api:
          condition: service_started
  <!--#endif-->
  <!--#if (!api && serverDatabase)-->
        db:
          condition: service_healthy
  <!--#endif-->
  <!--#if (!api && sendsEmail)-->
        mailpit:
          condition: service_started
  <!--#endif-->
  <!--#if (!api && files)-->
        objectstore:
          condition: service_healthy
  <!--#endif-->
      networks: [backend]

  ```

- in `tests/Architecture/AT.Architecture.Tests/Rules/LayoutConventionTests.cs`, after the
  line:

  ```csharp
          ["src/Infrastructure/AT.Infrastructure.Core"] = null,
  ```

  add:

  ```csharp
  <!--#if (localAuth)-->
          ["src/Presentation/AT.PresentationAppMcp"] = ["Composition", "Tools"],
  <!--#endif-->
  <!--#if (externalAuth)-->
          ["src/Presentation/AT.PresentationAppMcp"] = ["Composition", "Configuration/Options", "Tools"],
  <!--#endif-->
  ```

- in `tests/Architecture/AT.Architecture.Tests/Rules/LayoutConventionTests.cs`, after the
  lines:

  ```csharp
                  "Jobs", "Localization", "Observability", "Outbound", "Security",
              ],
  ```

  add:

  ```csharp
          ["src/Presentation/AT.PresentationAppMcp"] = ["Hosting", "Security", "Tools"],
  ```

- in `tests/Architecture/AT.Architecture.Tests/Rules/FeatureFolderVocabularyTests.cs`, after
  the line:

  ```csharp
          ["Templates"] = [],
  ```

  add:

  ```csharp
          ["Tools"] = ["Tools"],
  ```

- in `tests/Architecture/AT.Architecture.Tests/AppTemplate.Architecture.Tests.csproj`, after the line:

  ```xml
      <ProjectReference Include="..\..\..\src\Presentation\AT.Presentation.Core\AppTemplate.Presentation.Core.csproj" />
  ```

  add:

  ```xml
      <ProjectReference Include="..\..\..\src\Presentation\AT.PresentationAppMcp\AppTemplate.PresentationAppMcp.csproj" />
  ```

- in `tests/Architecture/AT.Architecture.Tests/Composition/HostComposition.cs`, after the line:

  ```csharp
              ["Localization:DefaultCulture"] = "en",
  ```

  add:

  ```csharp
              ["Mcp:Resource"] = "https://localhost/mcp",
  ```

- in `tests/Architecture/AT.Architecture.Tests/Rules/OutboundHttpTests.cs`, after the
  lines:

  ```csharp
          string[] hosts =
          [
  ```

  add:

  ```csharp
              "AppTemplate.PresentationAppMcp",
  ```

<!--#if (api)-->
- in `docs/architecture/layers-and-projects.md`, replace the line:

  ```markdown
  `AppTemplate.Api` is the one project on the Web SDK. It holds the controllers, the background jobs,
  ```

  with:

  ```markdown
  `AppTemplate.Api` is the host of the HTTP contract. It holds the controllers, the background jobs,
  ```

<!--#endif-->
- in `docs/architecture/layers-and-projects.md`, before the line:

  ```markdown
  ## Composition
  ```

  add:

  ```markdown
  ## The MCP server

  `src/Presentation/<Initials>.Mcp` is a host: an MCP server whose tools call the use cases
  in its own process, one use case each. It references the application projects and the modules it
  composes, and never another host (`NoHost_ReferencesAnotherHost`); under `Common/`
  and `Features/` it keeps its own caller, its authentication, its tools and the adapters a host
  supplies. [Presentation projects](../features/presentation.md) describes it.

  ```

- in `docs/architecture/README.md`, before the lines:

  ```markdown

  A row's reason stops holding when the platform moves, when its cost shows up in an incident or a
  ```

  add:

  ```markdown
  | An MCP server in the shape of `dotnet new mcpserver --transport remote`, stateless on Streamable HTTP, each tool one use case called in process | An agent's client reaches the use cases as tools, acting for the caller its credential names | [Presentation projects](../features/presentation.md) | — |
  ```

- in `docs/features/authentication.md`, before the line:

  ```markdown
  ## Roles and policies
  ```

  add:

  ```markdown
  ## The MCP server

  The MCP server authenticates its callers itself and acts for the owner its
  credential names: [presentation projects](presentation.md#calling-it) describes the credential a
  client sends and which tools it reaches
  ([ADR 0005](../decisions/0005-an-mcp-server-acts-for-the-caller-its-credential-names.md)).

  ```

<!--#if (externalAuth)-->
- in `docs/features/authentication.md`, after the lines:

  ```markdown
  client sends and which tools it reaches
  ([ADR 0005](../decisions/0005-an-mcp-server-acts-for-the-caller-its-credential-names.md)).
  ```

  add:

  ```markdown

  Any token your provider issues for the server's audience authenticates, but only its scopes reach a
  tool, `Mcp:ReadScope` for the tools that read and `Mcp:WriteScope` for those that write. Most
  providers write the granted scopes in the `scope` claim and Entra ID in `scp`, each as a list
  separated by spaces: the server reads both, so a token holding the two scopes reaches every tool.
  Entra ID publishes a scope under its application ID URI, `api://<app>/<name>`, but writes only
  `<name>` in `scp`: set the scope as Entra ID publishes it, and the server matches `scp` against its
  last segment.
  Your provider defines the two scopes on the resource it registers for the server, and grants them
  to the clients that may use them.
  ```

<!--#endif-->
- in `docs/getting-started/first-run.md`, after the line:

  ```markdown
  Commit what it changes before anything else.
  ```

  add:

  ```markdown
  It adds the MCP server, which comes written whole, and its tests to the solution
  ([Presentation projects](../features/presentation.md#creating-the-project)).
  ```

- in `docs/getting-started/overview.md`, before the lines:

  ```markdown

  It is a starting point. The modules and mechanisms it carries are meant to stay; the product's own
  ```

  add:

  ```markdown
  An MCP server beside it offers the same use cases to an agent's client, as tools.
  ```

- in `docs/getting-started/overview.md`, before the lines:

  ```markdown

  To change a value, remove the part by hand or add it:
  ```

  add:

  ```markdown
  | `--presentation` | `mcp` | an MCP server in `src/Presentation`, written in the shape of `dotnet new mcpserver`, whose tools call the use cases in process ([Presentation projects](../features/presentation.md)) |
  ```

- in `docs/guides/adding-a-feature.md`, after the line:

  ```markdown
  make by hand and names the one that failed. An edit already in place counts as made, never repeated.
  ```

  add:

  ```markdown
  Each host composes the application layer and the modules itself, so the portal or the MCP server
  gets the feature too, without an edit ([composition](../architecture/layers-and-projects.md#composition)).
  The account directory a first owner feature brings goes into the module that owns the accounts, once,
  and every host that composes it gets it.
  The feature brings no tool: the MCP server offers a use case only once its tool is declared by hand,
  as the [presentation projects](../features/presentation.md#declaring-a-tool) shows.
  ```

<!--#if (todoLists || notes)-->
- in `docs/guides/removing-features.md`, after the lines:

  ```markdown
  | File | Change |
  |---|---|
  ```

  add:

  ```markdown
  | the MCP server's `<Host>Composition.cs`, `Features/<Features>/Tools` and its tests, and `TestSupport/ToolCatalogue.cs` | the feature's `WithTools` line, its tools, their tests and their names |
  ```

<!--#endif-->
<!--#if (externalAuth)-->
- in `docs/reference/configuration.md`, after the lines:

  ```markdown
  | `Roles:AdministratorRole` | string | `Admin` | The role the `Administrator` policy requires. |

  ```

  add:

  ```markdown
  The MCP server reads this section too, for the provider whose tokens it accepts; it validates them
  for its own audience, `Mcp:Resource`, never `Audience`.

  ### `Mcp`

  Read by the MCP server alone; the API never reads it.

  | Key | Type | Default | Notes |
  |---|---|---|---|
  | `Resource` | string | `""` | **Required.** The absolute address MCP clients connect to, ending in `/mcp`: the audience of the tokens the provider issues for the server, and the resource its metadata names. |
  | `ReadScope` | string | `read` | The scope a token needs for the tools that only read, found in its `scope` claim or in Entra ID's `scp`; one scope, other than `WriteScope`. For Entra ID, `api://<app>/<name>`, whose last segment `scp` carries. The server's metadata publishes it as set. |
  | `WriteScope` | string | `write` | The scope a token needs for the tools that create or change, written as `ReadScope` is. The server's metadata publishes it as set. |

  ```

<!--#endif-->
- in `docs/reference/project-layout.md`, after the line:

  ```markdown
  `…Module.cs`) and the folders `Common/`, `Features/`, `Migrations/` and `Properties/`.
  ```

  add:

  ```markdown
  The MCP server keeps each feature's tools under `Features/<F>/Tools`, one class named
  `<F>Tools`, and what every tool shares under `Common/Tools`.
  ```

<!--#if (api)-->
- in `docs/reference/project-layout.md`, after the line:

  ```text
                                                        Controllers,Jobs}
  ```
<!--#else-->
- in `docs/reference/project-layout.md`, before the line:

  ```text
    <Initials>.Worker                     Common/{Jobs,Security}
  ```
<!--#endif-->

  add:

  ```text
  <!--#if (localAuth)-->
    <Initials>.Mcp                        Common/{Hosting,Security,Tools}
                                          Features/<F>/{Composition,Tools}
  <!--#endif-->
  <!--#if (externalAuth)-->
    <Initials>.Mcp                        Common/{Hosting,Security,Tools}
                                          Features/<F>/{Composition,Configuration/Options,Tools}
  <!--#endif-->
  ```

- in `docs/reference/project-layout.md`, after the line:

  ```markdown
  | `…Composition`, a host-supplied `…Directory`, `…Provider` or `…Session` | `Composition/` |
  ```

  add:

  ```markdown
  | `…Tools`, the MCP server's tools of one feature | `Tools/` |
  ```

- in `src/Presentation/AT.Presentation.Core/AppTemplate.Presentation.Core.csproj`, after the lines:

  ```xml
      <IsSdkProject>true</IsSdkProject>
    </PropertyGroup>
  ```

  add:

  ```xml

    <ItemGroup>
      <FrameworkReference Include="Microsoft.AspNetCore.App" />
    </ItemGroup>
  ```

- in `src/Presentation/AT.Presentation.Core/AppTemplate.Presentation.Core.csproj`, remove the lines:

  ```xml
      <PackageReference Include="Microsoft.Extensions.Configuration.Abstractions" />
      <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
  ```

- in `docs/architecture/layers-and-projects.md`, replace the lines:

  ```markdown
  It has no `FrameworkReference`, no ASP.NET Core package and no database driver, so a CLI, a desktop
  client or a second API host composes the same use cases without inheriting ASP.NET or a database provider.
  `PortabilityTests` reads the project files and their reference closure and fails if the domain, the
  application, the infrastructure or this project reaches the ASP.NET Core shared framework.
  ```

  with:

  ```markdown
  Its `Http/` folder holds the mechanisms the hosts serving HTTP share, which no other host needs:

  | Subject | Type |
  |---|---|
  | The forwarded headers, believed only from the proxies `ReverseProxy` names, applied first | `ReverseProxyOptions`, `AddTrustedForwardedHeaders`, `UseTrustedForwardedHeaders` |
  | Problem documents: one writer, one funnel that gives each its `code`, `traceId` and `type`, the exception handler and what each exception answers | `AddProblemDocuments`, `ProblemResponse`, `ExceptionProblems` |
  | The global limit per client address and its `429`, which a host's own policies join | `RateLimitingOptions`, `AddPerAddressRateLimiting` |
  | The security headers every response carries, from a default policy each host chooses | `SecurityHeaderOptions`, `AddSecurityHeaderOptions`, `UseSecurityHeaders` |

  `Http/` is why the project declares a `FrameworkReference` to `Microsoft.AspNetCore.App`: the folder
  and the reference come with the first host that serves HTTP, and a project without one has neither.
  Outside `Http/` it names no ASP.NET Core type and holds no database driver, so a CLI, a desktop client
  or a second host composes the same use cases on the same toolkit. `PortabilityTests` reads the
  project files and their reference closure and fails if the domain, the application, the
  infrastructure or this project reaches the ASP.NET Core shared framework; it admits this project's
  reference while `Http/` exists (`PresentationCore_DeclaresTheSharedFramework_ExactlyWhenItHoldsItsHttpHalf`),
  and `OnlyTheHttpHalfOfPresentationCore_NamesAspNet` refuses an ASP.NET Core type anywhere else in it.
  A framework reference is transitive: every host that references this project runs on the ASP.NET Core
  shared framework, the worker among them, whose image is the API's.
  ```

- in `docs/architecture/README.md`, replace the line:

  ```markdown
  | `Presentation.Core` is host-agnostic: no ASP.NET Core framework reference, no database driver | A CLI, desktop or second API host composes the same use cases; `PortabilityTests` hold it | [Layers and projects](layers-and-projects.md#presentationcore-host-agnostic) | — |
  ```

  with:

  ```markdown
  | `Presentation.Core` is host-agnostic but for its `Http/` folder, what the hosts serving HTTP share and the one place it names ASP.NET Core; no database driver | A CLI, desktop or second host composes the same use cases, and the HTTP hosts share one problem format, rate limit, set of security headers and reading of forwarded headers; `PortabilityTests` hold it | [Layers and projects](layers-and-projects.md#presentationcore-host-agnostic) | — |
  ```

- in `docs/reference/project-layout.md`, before the lines:

  ```markdown

  Each layer's folder under `src/` holds its projects in a folder per project.
  ```

  add:

  ```markdown
  `Presentation.Core`'s root also holds `Http/`, what only the hosts serving HTTP take from it.
  ```

<!--#if (localAuth)-->
- in `docs/reference/project-layout.md`, after the lines:

  ```text
    AT.Presentation.Core                  Common/{Email,Jobs,Localization,Observability,Outbound,
                                                  Security}
  ```

<!--#else-->
- in `docs/reference/project-layout.md`, after the line:

  ```text
    AT.Presentation.Core                  Common/{Jobs,Localization,Observability,Outbound,Security}
  ```

<!--#endif-->
  add:

  ```text
                                          Http/{Errors,Security}: what the hosts serving HTTP share
  ```

<!--#if (api)-->
- in `tests/Architecture/AT.Architecture.Tests/Rules/HttpSurfaceTests.cs`, replace the line:

  ```csharp
      private const int _mcpFluentlyAnonymousEndpoints = 0;
  ```

  with:

  ```csharp
      private const int _mcpFluentlyAnonymousEndpoints = 2;
  ```

<!--#endif-->
- in `.editorconfig`, before the line:

  ```ini
  [**/Migrations/*.cs]
  ```

  add:

  ```ini
  [src/Presentation/AT.Presentation.Core/Http/Errors/ProblemTypes.cs]
  dotnet_diagnostic.S1075.severity = none

  ```

- in `docs/guides/build-and-ci.md`, before the line:

  ```markdown
  | `generated_code`, `IDE0005` | `.editorconfig` `**/Migrations/*.cs` | `dotnet ef` writes the migrations, and one a database has applied is never rewritten. |
  ```

  add:

  ```markdown
  | `S1075` | `.editorconfig` `src/Presentation/AT.Presentation.Core/Http/Errors/ProblemTypes.cs` | The default problem-type base, on the reserved `.example` domain; `ProblemTypeOptions.BaseUri` replaces it. |
  ```

- in `docs/reference/configuration.md`, after the lines:

  ```markdown
  ### `SecurityHeaders`

  ```

  add:

  ```markdown
  The MCP server reads this section too, and sends the policy on every response.

  ```

- in `docs/reference/configuration.md`, after the lines:

  ```markdown
  ### `RateLimiting`

  ```

  add:

  ```markdown
  The MCP server reads this section too, for its global limit, applied before it authenticates a request.

  ```

- in `docs/reference/configuration.md`, after the lines:

  ```markdown
  ### `ProblemTypes`

  ```

  add:

  ```markdown
  The MCP server reads this section too, for the problems it answers over HTTP.

  ```

- in `SECURITY.md`, after the line:

  ```markdown
  | An unprivileged image exposing 8080 only | [Deployment › The image](docs/guides/deployment.md#the-image) |
  ```

  add:

  ```markdown
  | The MCP server keeps the guards of an HTTP host: a fallback policy, problem documents, the rate limit ahead of authentication and the security headers; a credential reaches only the tools its scopes grant | [Presentation projects › The guards of an HTTP host](docs/features/presentation.md#the-guards-of-an-http-host) |
  ```
