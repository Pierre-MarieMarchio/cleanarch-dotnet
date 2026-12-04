# PresentationAppPortal

The presentation project beside the API: a Blazor Web App with server interactivity that calls the
use cases in its own process. [Presentation project](../../../docs/features/presentation.md)
describes it.

## Create the project

The folder starts with the project's own files: scaffold.json names the template package, its
version and the arguments of `dotnet new blazor`. From the project root:

```bash
dotnet cleanarch add presentation --name PresentationAppPortal
```

`bootstrap` runs the same step. It needs the network once, to fetch the template package. It keeps
the pages the template writes under `Components` and `wwwroot`, removes scaffold.json, then adds
the project and its tests to the solution. Commit the project: from then on its pages are this
project's own, and the step leaves it alone.

## Joining a project generated without one

A project generated without this presentation project takes it later, at the project root:

```bash
dotnet new cleanarch-presentation -n PresentationAppPortal --framework blazor-server --project-name AppTemplate
```

Pass the project's `--auth`, `--examples`, `--files`, `--database`, `--code-host`, `--agent-files`,
`--has-api` and `--aspire` too when they are not the defaults: the project's files are written for them.

It writes this folder, its tests and `docs/features/presentation.md`. The lines `--presentation`
writes in files the item template cannot edit are listed below, each placed by the lines it goes
beside. One command makes them all, leaving those in place already, or none when one of those lines is
not found exactly once:

```bash
dotnet cleanarch add presentation --name PresentationAppPortal
```

It then creates the project as above; commit it. `dotnet cleanarch add presentation` alone also
runs the `dotnet new`, reading the options from `cleanarch.json`. The edits, to make by hand where
the command stops:

- in `.dockerignore`, after the line:

  ```text
  **/appsettings*.json
  ```

  add:

  ```text
  !src/Presentation/AT.PresentationAppPortal/appsettings.json
  ```

<!--#if (sendsEmail)-->
- in `.env.example`, before the line:

  ```bash
  # Mailpit host ports, loopback only: the web UI is where the mails land.
  ```
<!--#endif-->
<!--#if (!sendsEmail && externalAuth)-->
- in `.env.example`, before the line:

  ```bash
  # Authentication:External section: your OpenID Connect provider's issuer URL and this API's identifier there, both required.
  ```
<!--#endif-->
<!--#if (publicApi)-->
- in `.env.example`, before the line:

  ```bash
  # The language of a mail whose reader has not said which one they read.
  ```
<!--#endif-->

  add:

  ```bash
  # The Blazor presentation project, loopback only.
  PRESENTATION_PRESENTATION_APP_PORTAL_HOST_PORT=8090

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
  | The portal | <http://localhost:8090> |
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
  | The portal | <http://localhost:8090> |
  ```

<!--#if (externalAuth)-->
- in `.env.example`, after the line:

  ```bash
  EXTERNAL_AUTH_ADMINISTRATOR_ROLE=Admin
  ```

  add:

  ```bash
  # The client at the provider that signs people in with the code flow, for the presentation project (Authentication:External:Interactive) and a server-rendered web app alike; a public client leaves the secret empty.
  EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID=
  EXTERNAL_AUTH_INTERACTIVE_CLIENT_SECRET=
  ```

- in `Directory.Packages.props`, after the line:

  ```xml
      <PackageVersion Include="Microsoft.AspNetCore.Authentication.JwtBearer" Version="10.0.15" />
  ```

  add:

  ```xml
      <PackageVersion Include="Microsoft.AspNetCore.Authentication.OpenIdConnect" Version="10.0.15" />
  ```

<!--#endif-->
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
    presentation-presentation-app-portal:
      # The presentation project reads the hosts' settings with its own composition, and runs neither jobs nor migrations.
      extends:
        file: docker-compose.database.yml
        service: database-client
      image: app-template-presentation-app-portal:dev
      build:
        context: .
        args:
          PROJECT: src/Presentation/AT.PresentationAppPortal
      restart: unless-stopped
      environment:
        <<: *host-environment
  <!--#if (localAuth)-->
        # Only a host that issues sessions holds the key that signs them.
        Jwt__Key: ${JWT_KEY:?set JWT_KEY in .env (min 32 bytes; openssl rand -base64 48)}
        Jwt__Issuer: ${JWT_ISSUER:?set JWT_ISSUER in .env}
        Jwt__Audience: ${JWT_AUDIENCE:?set JWT_AUDIENCE in .env}
        Jwt__AccessTokenLifetimeInMinutes: ${JWT_ACCESS_TOKEN_LIFETIME_MINUTES:-60}
  <!--#endif-->
  <!--#if (!localAuth)-->
        DataProtection__KeysDirectory: /data-protection-keys
  <!--#endif-->
  <!--#if (externalAuth)-->
        Authentication__External__Interactive__ClientId: ${EXTERNAL_AUTH_INTERACTIVE_CLIENT_ID:-}
        Authentication__External__Interactive__ClientSecret: ${EXTERNAL_AUTH_INTERACTIVE_CLIENT_SECRET:-}
  <!--#endif-->
  <!--#if (!localAuth)-->
      volumes:
        - presentation-app-portal-keys:/data-protection-keys
  <!--#endif-->
      ports:
        - "${STACK_PUBLISH_ADDRESS:-127.0.0.1}:${PRESENTATION_PRESENTATION_APP_PORTAL_HOST_PORT:-8090}:8080"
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

<!--#if (!localAuth)-->
- in `docker-compose.yml`, after the line:

  ```yaml
    db-data:
  ```

  add:

  ```yaml
    presentation-app-portal-keys:
  ```

<!--#endif-->
- in `tests/Architecture/AT.Architecture.Tests/Rules/LayoutConventionTests.cs`, after the
  line:

  ```csharp
          ["src/Infrastructure/AT.Infrastructure.Core"] = null,
  ```

  add:

  ```csharp
  <!--#if (localAuth)-->
          ["src/Presentation/AT.PresentationAppPortal"] = ["Composition"],
  <!--#endif-->
  <!--#if (externalAuth)-->
          ["src/Presentation/AT.PresentationAppPortal"] = ["Composition", "Configuration/Options"],
  <!--#endif-->
  <!--#if (publicApi)-->
          ["src/Presentation/AT.PresentationAppPortal"] = null,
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
          ["src/Presentation/AT.PresentationAppPortal"] = ["Hosting", "Security"],
  ```

- in `tests/Architecture/AT.Architecture.Tests/Rules/LayoutConventionTests.cs`, after the
  lines:

  ```csharp
      private static readonly Dictionary<string, string[]> _generatorRootFolders = new(StringComparer.Ordinal)
      {
  ```

  add:

  ```csharp
          ["AppTemplate.PresentationAppPortal"] = ["Components", "wwwroot"],
  ```

- in `tests/Architecture/AT.Architecture.Tests/AppTemplate.Architecture.Tests.csproj`, after the line:

  ```xml
      <ProjectReference Include="..\..\..\src\Presentation\AT.Presentation.Core\AppTemplate.Presentation.Core.csproj" />
  ```

  add:

  ```xml
      <ProjectReference Include="..\..\..\src\Presentation\AT.PresentationAppPortal\AppTemplate.PresentationAppPortal.csproj" />
  ```

<!--#if (externalAuth)-->
- in `tests/Architecture/AT.Architecture.Tests/Composition/HostComposition.cs`, after the line:

  ```csharp
              ["Localization:DefaultCulture"] = "en",
  ```

  add:

  ```csharp
              ["Authentication:External:Interactive:ClientId"] = "app-template-portal",
  ```

<!--#endif-->
- in `tests/Architecture/AT.Architecture.Tests/Rules/OutboundHttpTests.cs`, after the
  lines:

  ```csharp
          string[] hosts =
          [
  ```

  add:

  ```csharp
              "AppTemplate.PresentationAppPortal",
  ```

<!--#if (aspire && !localAuth)-->
- in `tests/Architecture/AT.Architecture.Tests/Rules/LocalStackParityTests.cs`, after the lines:

  ```csharp
      private static readonly Dictionary<string, string> _containerOnlySettings = new(StringComparer.Ordinal)
      {
  ```

  add:

  ```csharp
          ["DataProtection__KeysDirectory"] = "a path in the container's volume; a host the app host runs in Development keeps its key ring in the user profile",
  ```

<!--#endif-->
<!--#if (api)-->
- in `tests/Architecture/AT.Architecture.Tests/Rules/HttpSurfaceTests.cs`, replace the line:

  ```csharp
      private const int _fluentlyAnonymousEndpoints = 4;
  ```

  with:

  ```csharp
  <!--#if (externalAuth)-->
      private const int _fluentlyAnonymousEndpoints = 8;
  <!--#endif-->
  <!--#if (!externalAuth)-->
      private const int _fluentlyAnonymousEndpoints = 7;
  <!--#endif-->
  ```

<!--#endif-->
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
  ## The portal

  `src/Presentation/<Initials>.Portal` is a host: a Blazor Web App that calls the use cases in
  its own process. It references the application projects and the modules it composes, and never another
  host (`NoHost_ReferencesAnotherHost`); under `Common/` and `Features/` it keeps
  its own caller, its sign-in and the adapters a host supplies. [Presentation projects](../features/presentation.md)
  describes it.

  ```

- in `docs/architecture/README.md`, before the lines:

  ```markdown

  A row's reason stops holding when the platform moves, when its cost shows up in an incident or a
  ```

  add:

  ```markdown
  | A Blazor Web App with server interactivity, its pages from `dotnet new blazor` at bootstrap, composing the use cases in process | A server-rendered site needs no client of the API and no token per user | [Presentation projects](../features/presentation.md) | — |
  ```

<!--#if (accounts)-->
- in `docs/features/authentication.md`, before the line:

  ```markdown
  ## Roles and policies
  ```

  add:

  ```markdown
  ## The portal

  The portal signs people in to itself, with a cookie, over the same accounts: the
  [presentation projects](presentation.md#portal-sign-in) page describes its sign-in and its session.

  ```

<!--#endif-->
- in `docs/getting-started/first-run.md`, after the line:

  ```markdown
  Commit what it changes before anything else.
  ```

  add:

  ```markdown
  It creates the portal's pages with `dotnet new blazor` and adds the project to the solution
  ([Presentation projects](../features/presentation.md#creating-the-project)).
  ```

- in `docs/getting-started/overview.md`, before the lines:

  ```markdown

  It is a starting point. The modules and mechanisms it carries are meant to stay; the product's own
  ```

  add:

  ```markdown
  A Blazor Web App beside it calls the same use cases in its own process.
  ```

- in `docs/getting-started/overview.md`, before the lines:

  ```markdown

  To change a value, remove the part by hand or add it:
  ```

  add:

  ```markdown
  | `--presentation` | `blazor-server` | a Blazor Web App with server interactivity in `src/Presentation`, its pages created by `dotnet new blazor` at bootstrap ([Presentation projects](../features/presentation.md)) |
  ```

- in `docs/guides/adding-a-feature.md`, after the line:

  ```markdown
  make by hand and names the one that failed. An edit already in place counts as made, never repeated.
  ```

  add:

  ```markdown
  Each host composes itself, so the call goes in the composition of the portal or the MCP server too
  ([composition](../architecture/layers-and-projects.md#composition)). The account directory a first
  owner feature brings goes into the module that owns the accounts, once, and every host that composes
  it gets it.
  ```

<!--#if (todoLists || notes)-->
- in `docs/guides/removing-features.md`, after the line:

  ```markdown
  | `src/Infrastructure/AT.Infrastructure.Persistence/Common/Contexts/AppDbContext.cs` | the set, the schema constant, the `ApplyConfiguration` calls |
  ```

  add:

  ```markdown
  | the portal's `<Host>Composition.cs` | the `Add<Features>()` line |
  ```

<!--#endif-->
- in `SECURITY.md`, after the line:

  ```markdown
  | An unprivileged image exposing 8080 only | [Deployment › The image](docs/guides/deployment.md#the-image) |
  ```

  add:

  ```markdown
  | The portal sends the API's security headers and a policy that allows no script but its own and forbids framing; where the project authenticates, every page asks for a signed-in user unless it opts out | [Presentation projects › Portal security headers](docs/features/presentation.md#portal-security-headers) |
  ```

- in `docs/reference/configuration.md`, replace the line:

  ```markdown
  | `ContentSecurityPolicy` | string | `default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` | Sent on every API response. |
  ```

  with:

  ```markdown
  | `ContentSecurityPolicy` | string | `default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` | Sent on every API response, and on every portal response, which starts from a default of its own ([portal security headers](../features/presentation.md#portal-security-headers)). A blank value, or one without `frame-ancestors`, stops the host. |
  ```

<!--#if (externalAuth)-->
- in `docs/reference/configuration.md`, after the lines:

  ```markdown
  | `Roles:AdministratorRole` | string | `Admin` | The role the `Administrator` policy requires. |

  ```

  add:

  ```markdown
  The portal reads this section too, as the provider it signs people in with.

  ### `Authentication:External:Interactive`

  The portal's client at the provider, for the OpenID Connect code flow; the API never reads it.

  | Key | Type | Default | Notes |
  |---|---|---|---|
  | `ClientId` | string | `""` | **Required.** The client the provider registered for the portal. |
  | `ClientSecret` | string | — | Its secret, for a confidential client; a public client sends none and relies on PKCE. |

  ```

<!--#endif-->
<!--#if (!localAuth && files)-->
- in `docs/reference/configuration.md`, before the line:

  ```markdown
  ## Files
  ```

<!--#endif-->
<!--#if (!localAuth && !files)-->
- in `docs/reference/configuration.md`, before the line:

  ```markdown
  ## Mail
  ```

<!--#endif-->
<!--#if (!localAuth)-->
  add:

  ```markdown
  ## Portal

  ### `DataProtection`

  Read by the portal alone, for the keys that protect its session cookie and its forms.

  | Key | Type | Default | Notes |
  |---|---|---|---|
  | `KeysDirectory` | string | — | **Required outside Development.** An absolute folder every instance shares and that outlives a restart; Compose mounts a volume at `/data-protection-keys`. |

  ```

<!--#endif-->
- in `docs/reference/project-layout.md`, after the line:

  ```markdown
  `…Module.cs`) and the folders `Common/`, `Features/`, `Migrations/` and `Properties/`.
  ```

  add:

  ```markdown
  The portal's root also holds `Components/` and `wwwroot/`, which its framework's
  template writes and which are its own from then on.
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
    <Initials>.Portal                     Common/{Hosting,Security}
                                          Features/<F>/Composition
                                          Components/, wwwroot/: dotnet new blazor's, at bootstrap
  <!--#endif-->
  <!--#if (externalAuth)-->
    <Initials>.Portal                     Common/{Hosting,Security}
                                          Features/<F>/{Composition,Configuration/Options}
                                          Components/, wwwroot/: dotnet new blazor's, at bootstrap
  <!--#endif-->
  <!--#if (publicApi)-->
    <Initials>.Portal                     Common/{Hosting,Security}
                                          no Features/
                                          Components/, wwwroot/: dotnet new blazor's, at bootstrap
  <!--#endif-->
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
