---
type: guide
title: Deployment
description: How to ship this project to an environment other than your machine, from its images and migrations to its secrets and instances.
---

# Deployment

## When

<!--#if (serverDatabase && !jobsWorker)-->
The API goes to an environment other than your machine. Its image serves HTTP and runs the periodic
jobs; the schema changes in a step of its own before it starts.
<!--#endif-->
<!--#if (api && jobsWorker)-->
The API goes to an environment other than your machine. Its image serves HTTP and the worker's runs
the periodic jobs; the schema changes in a step of its own before either starts.
<!--#endif-->
<!--#if (!api)-->
This project holds no API. Its hosts go to an environment other than your machine; the schema
changes in a step of its own before any of them starts.
<!--#endif-->
<!--#if (serverDatabase)-->
Each host and each web app ships as an image of its own, from one commit, built as the service
`docker-compose.yml` declares for it.
<!--#endif-->
<!--#if (serverDatabase && (githubCi || gitlabCi))-->
A release publishes one image per service Compose builds, named after the service.
<!--#endif-->
<!--#if (sqlite)-->
This project is not deployed. It runs on SQLite, a development database, and the API refuses to start
outside Development, for the reasons below, which also give the move to a server database. The rest
of this page applies once the move is made.

A file has one writer at a time, its locks live in the process that opened it, and its types are
fewer than a server's: a project that started anywhere would meet these limits in production, under
load, rather than on its first start. The host throws at composition when its environment is not
`Development`, with a message that names the way out, and no setting lifts the refusal: every
deployment would set it, and the refusal would stop saying anything. Nothing is released and no
migration bundle is generated, since there is nothing to deploy.

To deploy, generate the project again with `--database postgresql` or `sqlserver`, move the
features' code across, and let `bootstrap` create the migrations for the new provider. The domain and
the application do not change, since no provider reaches them.
<!--#endif-->

## The local stack is no model

`docker-compose.yml` and `.env.example` run the whole project on one machine, for one developer, and
each of their values trades safety for a start that needs nothing. A deployment copies none of them:

| The local stack | A deployment |
|---|---|
| <!--#if (api)--> |
| `ASPNETCORE_ENVIRONMENT=Development`, under which the API applies pending migrations at start, none once the `migrate` services ran, and serves its OpenAPI document and reference to anyone | `Production`, the default when the variable is unset |
| <!--#endif--> |
| <!--#if (!api)--> |
| `ASPNETCORE_ENVIRONMENT=Development`, under which the hosts relax what they refuse elsewhere | `Production`, the default when the variable is unset |
| <!--#endif--> |
| <!--#if (serverDatabase)--> |
| a database in a container, its password in `.env.example` for anyone to read, one principal for everything | a database you operate or rent, its password from a secret store, and a migration principal apart from the runtime one, as [migrations at release](#migrations-at-release) says |
| <!--#endif--> |
| <!--#if (sqlite)--> |
| SQLite, in a file the containers share | a server database, as [when](#when) says |
| <!--#endif--> |
| <!--#if (sendsEmail)--> |
| Mailpit, which catches every mail, reached without TLS (`EMAIL_SECURITY=None`, `EMAIL_ALLOW_INSECURE_TRANSPORT=true`, which the hosts refuse outside Development) | a relay over `StartTls` or `SslOnConnect`, with `Email:Smtp:AllowInsecureTransport` false |
| <!--#endif--> |
| plain HTTP on ports bound to `127.0.0.1` | TLS at the proxy in front, as [behind a proxy](#behind-a-proxy) says |
| <!--#if (api)--> |
| `Cors:AllowedOrigins` empty, `AllowedHosts` at `*` | an origin only for a browser that calls the API from another origin, and your own host names |
| <!--#endif--> |
| <!--#if (!api)--> |
| `AllowedHosts` at `*` | your own host names |
| <!--#endif--> |
| <!--#if (localAuth)--> |
| the public development signing key, which the hosts refuse outside Development | a key of your own from the secret store; [rotating the signing key](rotating-the-signing-key.md) replaces it later |
| passwords of 8 characters with no class required, a lockout of 1 minute after 10 failures, access tokens of 60 minutes | the defaults of [the configuration reference](../reference/configuration.md#identity-and-tokens), which `.env.example` overrides |
| mailed links that open `http://localhost:8080`; the hosts refuse an `http` link outside Development | the `https` pages of your own front end |
| a Data Protection key ring stored in clear in the database | keys encrypted with a certificate of your own, as [the key ring at rest](#the-key-ring-at-rest) says |
| <!--#endif--> |
| <!--#if (files)--> |
| an object store with a fixed access key, reached without TLS (`STORAGE_ALLOW_INSECURE_TRANSPORT=true`, which the hosts refuse outside Development) | a bucket reached over TLS, with an instance role and no key in the configuration |
<!--#endif-->

## The image

Every .NET host builds from the `Dockerfile` at the repository root, which takes the host's folder as
`PROJECT`:

<!--#if (api)-->
```bash
docker build --build-arg PROJECT=src/Presentation/AT.Api -t app-template-api:local .
```
<!--#else-->
```bash
docker build --build-arg PROJECT=src/Presentation/<Initials>.Worker -t app-template-worker:local .
```
<!--#endif-->

The build context is the repository root. The restore step copies `global.json`, the tool manifest
and every project file, `Directory.Build.props`, `Directory.Build.targets` and
`Directory.Packages.props` with `COPY --parents`, so a project a host references later needs no line
of its own there. The SDK stage restores and publishes the host for the target's architecture on the
builder's platform, and names its executable `host`, which the image starts.
<!--#if (sqlServer)-->
The runtime is ASP.NET Core's chiseled image in its `-extra` variant, which carries the ICU SqlClient
needs, with neither a shell nor a package manager.
<!--#else-->
The runtime is ASP.NET Core's chiseled image, with neither a shell nor a package manager.
<!--#endif-->
Both images are pinned by digest, and every host runs on the same runtime: one without HTTP declares
port 8080 all the same. The image runs as the non-root user the chiseled image sets, `$APP_UID`, and
speaks HTTP on 8080 only. It carries no `HEALTHCHECK`, which would need a shell and a client, and
which a host without HTTP could not answer: whatever runs the containers probes `/health`.
<!--#if (sqlite)-->
The SDK stage makes `App_Data`, which the database volume mounts, and the image copies it owned by
that user.
<!--#endif-->
<!--#if (!localAuth)-->
The SDK stage makes `/data-protection-keys`, where a host that keeps its key ring on disk mounts a
volume, and the image copies it owned by that user.
<!--#endif-->
`.dockerignore` keeps `appsettings.Development.json`, `.git`, `tests/` and keys out of the layers.

<!--#if (anyWeb)-->
Each web app has its own image, built from `src/Web`: nginx serves a single-page app, and a
server-rendered app runs on its own Node server, as one instance; [the web front end](../features/web-frontend.md#images-and-headers)
describes them.

<!--#endif-->
<!--#if (api && jobsWorker)-->
The worker's image comes from the same `Dockerfile`, given `PROJECT=src/Presentation/<Initials>.Worker`.
It serves no port: its log and its loops' `iterations` counter say it runs
([Background jobs](../features/background-jobs.md#several-instances)). Release both images together,
so a pass and the route that shares its lease spell the lease's name the same.

<!--#endif-->
<!--#if (jobsWorker)-->
The worker serves no HTTP, so nothing probes it: its process is its liveness. A pass that fails is
logged and runs again at its next interval, but an exception that escapes a background service stops
the host, as .NET's default `BackgroundServiceExceptionBehavior.StopHost` has it: the process exits,
and whatever runs the container starts it again, as `restart: unless-stopped` does under Compose.
Give the worker such a restart policy wherever it runs. `WorkerCompositionTests` holds the default.

<!--#endif-->
The schema is ready before any host starts: the `Dockerfile`'s `migrate` stage builds an image that
applies it, given a persistence context's project as `PROJECT`, by bundling that context's migrations
with `dotnet ef migrations bundle` and running the bundle on the hosts' runtime, as the same user,
with the `ConnectionStrings__Default` the hosts read.
<!--#if (localAuth)-->
Compose runs `migrate-identity`, for the identity schema, then `migrate`, for the business one, each
once, and starts every host once `migrate` has completed.
<!--#else-->
Compose runs `migrate` once and starts every host once it has completed.
<!--#endif-->
<!--#if (serverDatabase && (githubCi || gitlabCi))-->
A release publishes no image of them: it ships the bundles themselves, which a deployment runs before
the hosts, as [migrations at release](#migrations-at-release) says.
<!--#endif-->
<!--#if (api)-->
The API, in Development, still applies pending migrations at start, for `dotnet run`; after the
`migrate` services it finds none.
<!--#endif-->
`MigrationRunnerTests` holds that every host, the API included, waits for them, and that the release
leaves out each service so named.

<!--#if (serverDatabase)-->
## Migrations at release

<!--#if (api)-->
Outside Development the API never touches its schema. Apply migrations before starting a version that
expects them, with a database principal that holds DDL rights; the API's runtime user holds none.
<!--#endif-->
<!--#if (!api)-->
No host of this project touches its schema: under Compose the `migrate` services apply it, as
[the image](#the-image) says. Elsewhere, apply migrations before starting a version that expects
them, with a database principal that holds DDL rights; the hosts' runtime users hold none.
<!--#endif-->

```bash
dotnet cleanarch migrations bundle
```

<!--#if (localAuth)-->
It writes two self-contained bundles under `artifacts/migrate`: `efbundle-identity` for the
`identity` schema and `efbundle` for the business one. Run both, authentication first; applying one
alone leaves half the schema absent.
<!--#endif-->
<!--#if (!localAuth)-->
It writes one self-contained bundle, `artifacts/migrate/efbundle`.
<!--#endif-->
A bundle holds the migrations the commit carries, from the initial one bootstrap created onwards.
Each carries no connection string and needs no SDK on the target, and runs on the platform it was
built on unless `--target-runtime` names another, as `--target-runtime linux-x64` does:

<!--#if (postgreSql)-->
```bash
./efbundle --connection "Host=…;Database=…;Username=<migration user>;Password=…"
```
<!--#endif-->
<!--#if (sqlServer)-->
```bash
./efbundle --connection "Server=…;Database=…;User Id=<migration user>;Password=…;TrustServerCertificate=True"
```
<!--#endif-->
<!--#if (githubCi)-->

The release workflow builds the bundles from the tagged commit with
`dotnet cleanarch migrations bundle --configuration Release --target-runtime linux-x64` and uploads
them as artifacts; running them is the deployment's step.
<!--#endif-->
<!--#if (gitlabCi)-->

The release pipeline's `migration-bundle` job builds the bundles from the tagged commit with
`dotnet cleanarch migrations bundle --configuration Release --target-runtime linux-x64` and keeps them
as its artifacts for 90 days; running them is the deployment's step.
<!--#endif-->

Running migrations at release is a row of [the stack](../architecture/README.md#the-stack).
Moving them into the process would give the runtime user DDL rights and race every replica on the
history table.

<!--#endif-->
## Configuration and secrets

Configuration loads `appsettings.json`, then `appsettings.Development.json` in Development only, then
user secrets, then environment variables.
<!--#if (api)-->
A deployment supplies every blank of `appsettings.json` as an environment variable, sections joined by
`__`: `ConnectionStrings__Default`, `Cors__AllowedOrigins__0`.
<!--#endif-->
<!--#if (!api)-->
A deployment supplies every blank of `appsettings.json` as an environment variable, sections joined by
`__`: `ConnectionStrings__Default`.
<!--#endif-->
<!--#if (localAuth)-->
`Jwt__Key` is one of them, on the hosts that issue sessions alone: leave it out of the deployment of
a host that only checks a credential it did not issue or only runs the jobs
([the hosts that hold the signing key](../features/authentication.md#the-hosts-that-hold-the-signing-key)).
<!--#endif-->
<!--#if (externalAuth)-->
`Authentication__External__Authority` and `Authentication__External__Audience` are two of them.
<!--#endif-->

<!--#if (api)-->
Every section is validated at start: a missing or out-of-range value stops the host before it binds a
port, naming each key that failed. Take secrets from a secret manager, never from a tracked file.
Narrow `AllowedHosts` from `*` to the hosts you serve, and set `Cors:AllowedOrigins` only when a browser calls the API from another origin.
[The configuration reference](../reference/configuration.md) lists every key.
<!--#endif-->
<!--#if (!api)-->
Every section is validated at start: a missing or out-of-range value stops the host before it runs,
naming each key that failed. Take secrets from a secret manager, never from a tracked file. Narrow
`AllowedHosts` from `*` to the hosts you serve, in each `appsettings.json` that holds it.
[The configuration reference](../reference/configuration.md) lists every key.
<!--#endif-->
<!--#if (localAuth)-->
[Rotating the signing key](rotating-the-signing-key.md) replaces `Jwt:Key` without signing anyone
out.
<!--#endif-->

### A secrets vault

A vault that the platform does not turn into environment variables joins as one more configuration
source, an `IConfigurationSource` from its vendor's package: Azure Key Vault's, AWS Systems Manager's
or a HashiCorp Vault provider, for instance. This project ships none.

1. Pin the package in `Directory.Packages.props` and reference it from each host that reads a secret
   the vault holds; the advisory gate covers it as any other package.
2. In each of those hosts' `Program.cs`, add the source right after the builder is created, before
   the first `builder.Services` call: a module reads some values as it registers, the connection
   string among them, and a source added after it is too late for that value.
3. Mind the order: a source added there comes after the environment variables and the command line,
   so the vault's value wins. Call `builder.Configuration.AddEnvironmentVariables()` again after it
   when an environment variable must still override the vault.
4. Store each secret under the key the configuration reference names: the provider maps its own
   separator to `:`, which its documentation gives.
5. Give the process the vault's address and its identity from the platform, a managed identity or an
   instance role, never a credential in a file; the address is the one value the vault cannot hold.

The validators then judge the merged configuration at start, so a required secret the vault alone
holds passes, and one it lacks stops the host and names its key. A provider that cannot reach its
vault throws as the configuration loads, before any validator runs, unless it is marked optional.
Each options class is read once, at start: a secret changed in the vault reaches a host when it
restarts. No value is logged: never log an options object or a dump of the configuration.

## Behind a proxy

<!--#if (!api)-->
TLS terminates upstream, at the ingress or the load balancer. A portal or an MCP server, when the
project holds one, speaks plain HTTP on 8080, has no HTTPS redirection and sends no HSTS: both belong
to the component that owns the domain, and a redirect would answer the orchestrator's health probe
with `307`. Enforce HTTPS and send HSTS there. The worker serves no HTTP.
<!--#endif-->
<!--#if (api)-->
TLS terminates upstream, at the ingress or the load balancer. The API has no HTTPS redirection and
sends no HSTS: both belong to the component that owns the domain, and a redirect would answer the
orchestrator's health probe with `307`. Enforce HTTPS and send HSTS there.
<!--#endif-->
<!--#if (webHost)-->

Forwarded headers are believed only from proxies you name, by every host that serves HTTP: each
reads the `ReverseProxy` section and applies it before any other middleware. Until the section is
configured, a host reads the proxy's address as the client's and the proxy's scheme as the
request's: a rate limit counts every caller as one, the security log records the proxy, and a
sign-in with a provider names an `http` address for the provider to send the browser back to. Set
`ReverseProxy:Enabled`, list the hops in `KnownProxies` or `KnownNetworks`, and set `ForwardLimit`
to their number, on each host behind them. The trust set ships empty, and the validator refuses
`Enabled` with nothing trusted, which ASP.NET Core would read as trusting everyone.
<!--#endif-->
<!--#if (api)-->

The local stack sets it for the API alone, the host the web apps relay to: Compose gives its
`backend` network the fixed subnet `STACK_BACKEND_SUBNET` names, `172.30.0.0/24` unless `.env`
changes it, and the API trusts that block. Docker's user-space proxy carries a call to a published
port from the network's gateway, which sits in that block, so a caller on this machine that calls the
API's port directly can write the forwarded headers too; the stack publishes on `127.0.0.1`, and no
one else reaches it. In production, list the proxy's own address in `KnownProxies`, or a block that
holds the proxies alone, never a network that other callers share.
<!--#endif-->

## Several instances

| Concern | What to do |
|---|---|
| Background jobs | `Jobs:Enabled` is `true` on one instance and `false` on the others; a pass that must not run twice also takes a lease |
| <!--#if (api)--> |
| Rate limiting | each instance counts its own window, so the effective limit is the limit times the instances |
| <!--#endif--> |
| Cache | `HybridCache` is in process; a shared level is an `IDistributedCache` registration |
| <!--#if (anyWeb && accounts)--> |
| Web instances | run one of a server-rendered app: its sessions live in its memory; several would need a `store` they share and each browser kept on one instance, since each refreshes a session on its own ([the web front end](../features/web-frontend.md#signing-in)) |
| <!--#elseif (anyWeb)--> |
| Web instances | a web app keeps no session, and a server-rendered app is run as one instance |
| <!--#endif--> |
| <!--#if (postgreSql)--> |
| Connection pool | keep instances × `Database:MaxPoolSize` under the server's `max_connections` |
| <!--#endif--> |
| <!--#if (sqlServer)--> |
| Connection pool | keep instances × `Database:MaxPoolSize` under the server's connection limit |
| <!--#endif--> |
| <!--#if (sqlite)--> |
| Instances | run one: the leases are in process and the file has one writer |
| <!--#endif--> |
| <!--#if (localAuth)--> |
| Mailed tokens | the Data Protection key ring is persisted with the identity tables, so every instance reads the same keys; each carries the same certificate, as [the key ring at rest](#the-key-ring-at-rest) says |
<!--#endif-->

[Background jobs](../features/background-jobs.md#several-instances) covers the leases.
<!--#if (localAuth)-->

## The key ring at rest

The Data Protection key ring signs the password-reset, email-confirmation and email-change tokens
and the passkey ceremony states. It lives in the `DataProtectionKeys` table, and every host that
composes the identity module reads and writes it. Without `DataProtection:CertificatePath`, each key
is stored in clear, and ASP.NET Core logs `No XML encryptor configured` as it creates one: whoever
reads that table, from a backup or a read-only account, forges those tokens for any account until
the key expires, 90 days after its creation.

With it, every new key is encrypted with the certificate's RSA key, and the table holds only an
`encryptedSecret`. Every host that composes the module, the worker among them, carries the same
`DataProtection` values: a host without the certificate writes its keys in clear and cannot read
the others'.

1. Make a certificate for this use alone, self-signed is enough, as a PKCS#12 file with its private
   RSA key. From a PEM pair:
   `openssl pkcs12 -export -in <certificate>.pem -inkey <key>.pem -out <file>.pfx`.
2. Mount the file in each container from the platform's secret store, never in the image, and set
   `DataProtection__CertificatePath` to its absolute path and `DataProtection__CertificatePassword`
   from the secret store.
3. Start the hosts. A file that is absent, does not open with its password or holds no RSA private
   key stops each of them at start, naming the key.

The keys written in clear before stay readable, and stay in clear until they expire. Deleting their
rows, then restarting the hosts, makes them create an encrypted one, at the price of the mailed
tokens and passkey ceremonies still in flight.

The certificate's expiry date does not weaken the encryption: past it, the hosts still start and log
a warning that names the key and the date. To replace the certificate, set the new one in
`CertificatePath` and the one it replaces in `PreviousCertificatePath` and
`PreviousCertificatePassword`, which only decrypts. A change of certificate creates no key: the key
in use stays the default until it expires, so keep the previous certificate for 90 days, until
every key it protected has expired. Remove it then.

### A cloud key service

A key held in Azure Key Vault or AWS KMS replaces the certificate file; this project ships neither.
In `AddDataProtection` of the identity module, replace `ProtectKeysWithCertificate` with the
vendor's call: `ProtectKeysWithAzureKeyVault` from `Azure.Extensions.AspNetCore.DataProtection.Keys`,
or, for AWS KMS, an `IXmlEncryptor` of your own or from a community package, set as
`KeyManagementOptions.XmlEncryptor` through `AddKeyManagementOptions`. Pin the package as
[a secrets vault](#a-secrets-vault) says, give the hosts the key's address in the configuration and
their identity from the platform, and keep decrypting with the certificate,
`UnprotectKeysWithAnyCertificate`, until the keys it protected have expired.
<!--#endif-->

## Shutting down

<!--#if (!api)-->
On `SIGTERM` a host stops its loops and requests through the generic host's shutdown, which waits up to
its timeout, 30 seconds by default, for them to finish. Give the orchestrator a grace period longer
than that timeout.
<!--#endif-->
<!--#if (api)-->
On `SIGTERM`, `/health/ready` turns unhealthy at once, so the orchestrator stops routing, and the host
waits up to `Shutdown:Timeout` (30 seconds by default) for in-flight requests. `/health`, the liveness
probe, stays healthy while the process drains. Give the orchestrator a grace period longer than that
timeout.
<!--#endif-->

<!--#if (githubCi && serverDatabase)-->
## Verifying an image

The release workflow attests the provenance of each image it pushes to GHCR, signed with the
identity of the workflow run that built it, and attaches BuildKit's SBOM and provenance to the image
itself. Before deploying an image, check that this repository's release built it:

```bash
gh attestation verify oci://ghcr.io/<owner>/<repository>/<service>@<digest> --repo <owner>/<repository>
```

`<service>` is the service of `docker-compose.yml` that builds the image, and
`<digest>` the digest the release's summary prints, with the exact command. The check answers with
the workflow and the commit that built the image, and fails for an image this repository's workflow
did not attest. A private package needs `docker login ghcr.io` first. Deploy by digest, which a tag
moved later cannot change.

<!--#endif-->
<!--#if (gitlabCi && serverDatabase)-->
## Verifying an image

The release pipeline signs each image it pushes to the project's container registry with cosign,
keyless, through Sigstore and the identity of the pipeline that built it, and attaches BuildKit's SBOM
and provenance to the image itself, under the signed digest. Before deploying an image, check that
this project's release built it:

```bash
cosign verify <registry>/<group>/<project>/<service>@<digest> \
  --certificate-identity "https://<gitlab host>/<group>/<project>//.gitlab-ci.yml@refs/tags/<tag>" \
  --certificate-oidc-issuer https://<gitlab host>
```

`<service>` is the service of `docker-compose.yml` that builds the image, and
`<digest>` the digest the job's log prints, with the exact command. The check answers with the
pipeline and the commit that built the image, and fails for an image this project's pipeline did not
sign. A private registry needs `docker login <registry>` first. Deploy by digest, which a tag moved
later cannot change. Sigstore's public instance trusts the identities of GitLab.com; on a
self-managed instance the signing fails until cosign is pointed at a Sigstore instance that trusts its
issuer.

<!--#endif-->
## Before you go live

[`SECURITY.md`](../../SECURITY.md) lists what a deployment must still do, and what this project does not
protect.
