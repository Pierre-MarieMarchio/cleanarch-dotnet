---
type: guide
title: Running the app host
description: How to run the local stack from the Aspire app host, with every host's logs, traces and metrics in one dashboard.
---

# Running the app host

## When

You want the local stack from one command, with every host's logs, traces and metrics in one
dashboard and a debugger able to attach to each host: `src/AppHost`, an Aspire app host,
starts what `docker compose up` starts. Compose stays the reference of the deployment and the app
host follows it: it reads each
container's image from the Compose files when it starts, and `LocalStackParityTests` fails when a
service of the Compose files is missing from the app host, when the app host starts something
Compose does not, when a value Compose gives a host differs from the one the host's
`appsettings.Development.json` holds, or its options class where the file holds none, or when a web app listens on another port than its
`src/Web/apps/<App>/compose.yml` publishes.

<!--#if (githubHost)-->
Two descriptions of one stack drift unless one is the reference and a test holds the other to it.
Compose is the reference because it is the shape a deployment copies: generating Compose from the
app host would make every change to an image or a setting go through a generator the reviewers do not
read, and copying the images into the app host would fail every Dependabot pull request on a Compose
image until someone copied the reference across. `LocalStackParityTests` lists by name, with its
reason, each service, setting or variable in which the two stacks differ, and fails on an entry that
names none of them any more. The dashboard and the
orchestrator come from the Aspire CLI that the version of `Aspire.Hosting.AppHost` pins, run through `dnx`, with no workload
and no global tool installed. SQLite is refused with the app host: its file lives in a volume Compose
shares between containers, which the processes the app host starts cannot share. The app host
becomes the reference only once Aspire can import a Compose file as its model, or the deployment
moves away from Compose.
<!--#endif-->
<!--#if (!githubHost)-->
Two descriptions of one stack drift unless one is the reference and a test holds the other to it.
Compose is the reference because it is the shape a deployment copies: generating Compose from the
app host would make every change to an image or a setting go through a generator the reviewers do not
read, and copying the images into the app host would fail every update of a Compose image until
someone copied the reference across. `LocalStackParityTests` lists by name, with its reason, each
service, setting or variable in which the two stacks differ, and fails on an entry that names none of
them any more. The dashboard and the orchestrator come
from the Aspire CLI that the version of `Aspire.Hosting.AppHost` pins, run through `dnx`, with no workload and no global tool
installed. SQLite is refused with the app host: its file lives in a volume Compose shares between
containers, which the processes the app host starts cannot share. The app host becomes the reference
only once Aspire can import a Compose file as its model, or the deployment moves away from Compose.
<!--#endif-->

| Resource | Started as | Compose service |
|---|---|---|
| <!--#if (postgreSql)--> |
| `db` | a container, the PostgreSQL image `docker-compose.database.yml` pins, its data in a volume | `db` |
| <!--#endif--> |
| <!--#if (sqlServer)--> |
| `db` | a container, the SQL Server image `docker-compose.database.yml` pins, its data in a volume | `db` |
| <!--#endif--> |
| <!--#if (sendsEmail)--> |
| `mailpit` | a container, the mail catcher, with its web UI and SMTP | `mailpit` |
| <!--#endif--> |
| <!--#if (files)--> |
| `objectstore` | a container, SeaweedFS with its bucket, its data in a volume | `objectstore` |
| <!--#endif--> |
| <!--#if (localAuth)--> |
| `migrate-identity` | a container built from the `Dockerfile`'s `migrate` stage, which applies the identity schema's migrations once the database is healthy, then exits | `migrate-identity` |
| <!--#endif--> |
| `migrate` | a container built from the `Dockerfile`'s `migrate` stage, which applies the business schema's migrations, then exits | `migrate` |
| <!--#if (api)--> |
| `api` | a process, once the containers are healthy and `migrate` has completed; it runs in Development, where it applies pending migrations at start, and finds none left | `api` |
| <!--#endif--> |
| `worker` | a process, once the containers are healthy and `migrate` has completed | `worker` |
| `presentation-<name>` | a process for each portal and MCP server, on a port the dashboard shows | `presentation-<name>` |
| `web-<name>` | a container built from the app's `Dockerfile`, relaying to the API, on the port `cleanarch.json` records for the app | `web-<name>` |

The app host reads the hosts and the web apps from `cleanarch.json`, so a host or an app the project
gains later starts with the others. How a kind of host starts is a type of its own beside
`src/AppHost/Common/Hosting/HostKind.cs`, which lists the frameworks it starts: a new kind of host adds
one, and a host whose framework no type lists stops the app host with its name. A desktop app is
left to its own start. Each host runs in
Development and reads its `appsettings.Development.json`, which holds the defaults `docker-compose.yml`
gives the same settings, or else takes those of its options classes. The app host gives a host only what it decides itself: the connection string
`Default`, a reference to the database it creates; the addresses of the containers it starts and the
links mailed to people, which point at the API; the secrets it generates and the parameters below; and
`OpenTelemetry:Enabled` beside the `OTEL_*` variables Aspire gives it, so its telemetry lands in the
dashboard. A setting Compose requires, `${VARIABLE:?}` in `docker-compose.yml`, has no value in either
file: give it to the host with `dotnet user-secrets`, or the host refuses to start, as Compose does
(`EveryValueComposeGivesAHost_IsTheOneItsDevelopmentSettingsHold_UnlessTheAppHostGivesItsOwn`).

It differs from Compose in two ways. The hosts run on this machine in `Development`, not in their
images. Every container and host but a web app listens on a port the machine chooses at each run,
which the dashboard shows, so the app host runs beside the Compose stack; a web app keeps the port
`cleanarch.json` records, which its sign-in redirects name
(`EveryEndpointTheAppHostOpens_SaveTheWebApps_TakesAPortTheMachineChooses`). The links mailed to
people point at the API's address of the run. The database keeps its data in a volume between runs,
as under Compose.
<!--#if (files)-->
So does the object store, since a file's row in the database names its object there
(`EveryContainerWhoseComposeServiceKeepsItsDataInAVolume_KeepsItInAVolumeUnderTheAppHost`).
<!--#endif-->
<!--#if (api)-->
The API also believes forwarded headers from the loopback rather than from Compose's backend
network: the app host's own proxy listens on the API's port and reaches the API from the loopback,
the web apps' relays through it, so a caller on this machine that calls the port directly can write
them too (`TheAppHost_TrustsTheLoopback_ThroughWhichItsOwnProxyReachesTheApi`).
<!--#endif-->

The secrets are Aspire parameters, never values in the code:

| Parameter | Holds | Its value |
|---|---|---|
| `db-password` | the database password | generated on the first run |
| <!--#if (localAuth)--> |
| `jwt-key` | the key that signs the access tokens | generated on the first run |
| `seed-enabled`, `seed-admin-password` | the development administrator, off by default | `false`, and a generated password |
| <!--#endif--> |
| <!--#if (files)--> |
| `storage-secret-access-key` | the object store's secret key | generated on the first run |
| <!--#endif--> |
| <!--#if (sendsEmail)--> |
| `email-password` | the SMTP password, which Mailpit does not ask for | empty |
| <!--#endif--> |
| <!--#if (externalAuth)--> |
| `external-auth-authority`, `external-auth-audience` | your OpenID Connect provider and this API's identifier there | asked for by the dashboard |
| `external-auth-interactive-client-id`, `external-auth-interactive-client-secret` | the client a portal or a server-rendered web app signs people in with | empty until you set them |
| `external-auth-browser-client-id` | the public client a Blazor WebAssembly app signs people in with, served to it as `SIGN_IN_CLIENT_ID` beside the provider as `SIGN_IN_AUTHORITY` | empty until you set it |
<!--#endif-->

Aspire keeps a generated value outside the project, so it survives a restart: in
`~/.aspire/secrets/<UserSecretsId>/`, or `%USERPROFILE%\.aspire\secrets\<UserSecretsId>\` on Windows,
where `<UserSecretsId>` is the one the app host's project file declares. `dotnet user-secrets` does
not hold it, although the app host reads a parameter set there.
A parameter whose value may stay empty is declared with `AsOptional()`: Aspire counts an empty
string as no value, and stops the stack on a required parameter that has none.

## Steps

1. Start Docker, then run the app host:

   ```bash
   dotnet run --project src/AppHost
   ```

   Its first build fetches, through `dnx`, the Aspire CLI at the SDK's version, which `global.json`
   pins, with the dashboard and the orchestrator; it needs the network once per version.
2. Open the dashboard at the address the run prints, `http://localhost:15180` with its sign-in token.
<!--#if (externalAuth)-->
3. Give the provider's parameters a value, in the dashboard when it asks, or once for all runs:

   ```bash
   dotnet user-secrets set "Parameters:external-auth-authority" "<your issuer URL>" --project src/AppHost
   dotnet user-secrets set "Parameters:external-auth-audience" "<this API's identifier>" --project src/AppHost
   ```
<!--#endif-->

## Check

The dashboard lists every resource as running, healthy where it has a health check.
<!--#if (!api)-->
The migration containers alone show as finished, with exit code 0.
<!--#endif-->
<!--#if (api)-->
The API's `/health`, at the address the dashboard shows for it, answers `200`.
<!--#endif-->
`LocalStackTests`, in
`tests/Integration/AT.AppHost.IntegrationTests`, proves the same against Docker on every run of the
integration suites:

```bash
dotnet test --project tests/Integration/AT.AppHost.IntegrationTests
```
<!--#if (gitlabCi)-->

The GitLab pipeline leaves this project out of `build-test`: its Docker daemon is a Docker-in-Docker
service, whose loopback the app host cannot reach, so run it where Docker is local.
<!--#endif-->

## Undo

<!--#if (files)-->
Stop the run with Ctrl+C: the hosts stop, and the containers and their network are removed; the
volumes of the database and of the object store stay. To start again from an empty stack, delete the
folder of the generated secrets and remove both volumes together, since the database they hold was
created with the generated password, and its rows name the objects the other holds. The app host's
volumes are the ones whose names end in `-db-data` and `-objectstore-data`; Compose's end in
`_db-data` and `_objectstore-data`:

```bash
grep -o '<UserSecretsId>[^<]*' src/AppHost/*.csproj
rm -r ~/.aspire/secrets/<that UserSecretsId>
docker volume ls --filter name=-data
docker volume rm <the volume ending in -db-data> <the volume ending in -objectstore-data>
```
<!--#else-->
Stop the run with Ctrl+C: the hosts stop, and the containers and their network are removed; the
database's volume stays. To start again from an empty database, delete the folder of the generated
secrets and remove that volume together, since the database it holds was created with the generated
password. The app host's volume is the one whose name ends in `-db-data`; Compose's ends in
`_db-data`:

```bash
grep -o '<UserSecretsId>[^<]*' src/AppHost/*.csproj
rm -r ~/.aspire/secrets/<that UserSecretsId>
docker volume ls --filter name=db-data
docker volume rm <the volume ending in -db-data>
```
<!--#endif-->
