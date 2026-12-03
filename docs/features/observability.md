---
type: feature
title: Observability
description: How to see what this project is doing through its logs, metrics, traces and health probes.
---

# Observability

How to see what the API is doing: its logs, its metrics and traces, and its health probes.

## Logs

The API logs structured JSON to the console (`AddJsonConsole`, scopes included); the level of each
category is `Logging:LogLevel:*`. Every request but those the two health endpoints serve writes one entry, from
ASP.NET Core's HTTP logging under the `Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware`
category; its message reads:

```
Request and Response:
Method: POST
PathBase:
Path: /api/v1/notes
StatusCode: 201
Duration: 12
```

and its scopes carry `RequestId`, the request's trace identifier, and `TraceId`. The entry is a
fixed list of fields. It never reads headers, cookies, the query string or the body, so a credential
cannot reach the log through it; logging you add yourself carries no such guarantee. Only the API
writes it. A use case that fails writes one more entry, under the `AppTemplate.UseCases` category at
`Information`: its message's name, its error code and its duration, never the message itself. A refusal's problem document carries the same `traceId` as the entry's `RequestId`, so a
client's report joins the log entry, and the entry joins the trace.

With `OpenTelemetry:Enabled`, the same records also leave over OTLP, to the endpoint and with the
protocol the metrics and traces use, and the console keeps writing. Each exported record carries its
level, category, trace and span identifiers, its formatted message, its scopes and the values the
message names as attributes: what the console line carries, no more. The collector receives
those values in protobuf fields, so a line break in a value stays inside its field; that is why the
rule that every host writes JSON to the console needs no counterpart here. The export applies the
same `Logging:LogLevel:*` thresholds as the console. It adds no request header, cookie or body
to a record: the request line above reads none of them, and anything you log yourself is exported as you wrote it, so keep
a credential or a personal value out of a message, a scope and a structured value, as for the
console.

### What never reaches a log

No secret and no user content. A record's generated `ToString` prints every member, so a record of
the application or presentation layers that carries a password, a token, a code, a key or a nonce
overrides `PrintMembers`: the member keeps its name and prints `RedactedMembers.Mark` in place of its value
(`src/Application/AT.Application.Core/Common/Redaction/RedactedMembers.cs`), and the record keeps
its value equality and `with`. `SecretPrintingTests` holds it. A member whose type is not a value
type and whose name matches one of the patterns the rule lists in one place (`*Password`, `*Token`,
`*Code`, `*Codes`, `Key`, `SharedKey`, `IdToken`, `*Nonce`) fails its record until the record writes its own
`PrintMembers`; `Value` counts too in a record whose own name matches, such as an issued token.
The rule then prints each such record with a sentinel in every secret member, and fails it if the
sentinel shows or the mark does not. The rule has one exception, `Error.Code`: a stable error code
from the error-code table, never a value the caller supplied.

A domain event consumer logs identifiers and times, never what a user wrote: a title written to a
log outlives the account it belonged to.

## Metrics

With `OpenTelemetry:Enabled`, the API exports over OTLP the meters of ASP.NET Core, `HttpClient`,
<!--#if (postgreSql)-->
the .NET runtime, the Npgsql connection pool and the rate limiter.
<!--#endif-->
<!--#if (!postgreSql)-->
the .NET runtime and the rate limiter.
<!--#endif-->

<!--#if (files && reminders)-->
On an instance that runs jobs, the loops add `AppTemplate.Jobs.Files`, `AppTemplate.Jobs.Maintenance`
and `AppTemplate.Jobs.Reminders`, and the reminder store adds `AppTemplate.Reminders`.
<!--#endif-->
<!--#if (files && !reminders)-->
On an instance that runs jobs, the loops add `AppTemplate.Jobs.Files` and
`AppTemplate.Jobs.Maintenance`.
<!--#endif-->
<!--#if (!files && reminders)-->
On an instance that runs jobs, the loops add `AppTemplate.Jobs.Maintenance` and
`AppTemplate.Jobs.Reminders`, and the reminder store adds `AppTemplate.Reminders`.
<!--#endif-->
<!--#if (!files && !reminders)-->
On an instance that runs jobs, the maintenance loop adds `AppTemplate.Jobs.Maintenance`.
<!--#endif-->
Every use case, in every host, records its duration on the `AppTemplate.UseCases` meter, in the
`apptemplate.use_cases.duration` histogram tagged with its `use_case`, the message's name, and its
`outcome` (`success`, `failure` or `exception`). A domain event consumer records on the same
histogram, tagged with its `consumer`, the consumer's type name, and its `outcome` (`success` or
`exception`, the dispatcher skipping a consumer that threw).

Each pass adds one to an
`apptemplate.jobs.<loop>.iterations` counter tagged with its `task` and its `outcome`
(`success`, `failure` or `exception`), whether or not it found work. A pass switched off counts
nothing. Alert on a flat series: that is a loop that stopped.

## Traces

<!--#if (postgreSql)-->
The API's traces cover incoming requests (health probes excluded) and outgoing `HttpClient` calls.
The persistence module registers the Npgsql instrumentation itself, so every host that composes it
traces its SQL commands and exports the Npgsql connection pool's meter, the worker and the other
starters as much as the API, with nothing to add to their `AddServices`.
<!--#endif-->
<!--#if (sqlServer)-->
The API's traces cover incoming requests (health probes excluded) and outgoing `HttpClient` calls.
The persistence module registers the SqlClient instrumentation itself, so every host that composes
it traces its SQL commands and exports SqlClient's `db.client.operation.duration` meter, the worker
and the other starters as much as the API, with nothing to add to their `AddServices`.
<!--#endif-->
<!--#if (sqlite)-->
The API's traces cover incoming requests (health probes excluded) and outgoing `HttpClient` calls.
SQLite has no instrumentation package: its commands are traced in no host.
<!--#endif-->
Every use case adds a span named after its message, from the `AppTemplate.UseCases` source, tagged
with its `outcome` and, on a failure, its `error_code`.
Every domain event consumer adds a span named after its type, from the same source, tagged with its
`consumer`, the `domain_event` it handles and its `outcome`; it opens inside the consumer's own scope.
A simple-shape service is called outside the use-case pipeline and has neither span nor metric
unless you add one: [the shapes](../architecture/feature-shapes.md#side-by-side) say so.
Every trace is sampled, a child following its parent's decision, unless `OTEL_TRACES_SAMPLER` names
another sampler. The service name and version are read from the `AppTemplate.Api` assembly and the
instance from the machine name; `OTEL_SERVICE_NAME` and `OTEL_RESOURCE_ATTRIBUTES` override them,
when several deployments share a collector for instance.

## Export

`OpenTelemetry:Enabled` is the only switch. On, the host exports its logs, traces and metrics to one
OTLP endpoint, read from the variables every OpenTelemetry SDK reads: an operator, a collector's
sidecar or a platform sets them without translating anything.

| Variable | What it sets | Unset |
|---|---|---|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | the collector, such as `http://collector:4317` | `http://localhost:4317`, a collector on the same machine or in the same pod |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `grpc` or `http/protobuf` | `grpc` |
| `OTEL_EXPORTER_OTLP_HEADERS` | headers each export sends, such as a collector's key | none |
| `OTEL_SERVICE_NAME` | the service name | the host's assembly name |
| `OTEL_RESOURCE_ATTRIBUTES` | more resource attributes, such as `deployment.environment.name=prod` | the instance is the machine name |
| `OTEL_TRACES_SAMPLER`, `OTEL_TRACES_SAMPLER_ARG` | the sampler, such as `parentbased_traceidratio` and `0.1` | every trace, a child following its parent |

Off, nothing is registered, whatever these variables say: no exporter for logs, traces or metrics.
An endpoint in the environment alone never turns the export on, so a platform that sets it for
every process does not make a host export what its team did not decide to.

Never set `OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION` nor
`OTEL_DOTNET_EXPERIMENTAL_HTTPCLIENT_DISABLE_URL_QUERY_REDACTION`: either exports the query strings of
the requests the host receives or sends, with whatever token or personal value they carry.

The exported scopes are the framework's: the request's identifier and path (never its query
string), the connection's identifier, the trace and span identifiers. The project opens none of its
own, and neither does the MCP SDK.

An unreachable collector is harmless: start-up succeeds, and failed exports are reported on the
exporter's own event source, not in the log.

## Health checks

| Route | Checks | Use it for |
|---|---|---|
| `/health` | nothing: the process answers | liveness, probed from outside the container by whatever runs it, and by `dotnet cleanarch end-to-end` |
| `/health/ready` | the database, and whether shutdown has started | readiness, routing traffic |

Both are anonymous. Liveness is outside the rate limiter: it runs no check, and a `429` on it would
make an orchestrator restart a healthy process. Readiness has a per-address limit of its own,
`RateLimiting:ReadinessPermitLimit`, since each call queries the database and an open endpoint would
let anyone multiply that load; it answers `429` past the limit, which a probe reads as not ready.
The global limit never counts it: behind a NAT, a Kubernetes Service with
`externalTrafficPolicy: Cluster` or a load balancer the API does not know as a proxy, the probes
arrive from the users' address, and the users' traffic must not take every instance out of rotation.
An orchestrator's probes come a few a minute, far under the default limit; a probe that polls faster
than the limit per window must slow down.

Readiness turns unhealthy the moment shutdown starts, so an orchestrator stops sending traffic while
`Shutdown:Timeout` drains what arrived. Liveness touches no dependency, so a brief database outage
never restarts a healthy process.
Neither says whether the jobs run: the `iterations` counters do.
<!--#if (jobsWorker)-->
The worker serves neither: its process is its liveness, since a background service that fails stops
it, as [the image](../guides/deployment.md#the-image) says.
<!--#endif-->
<!--#if (aspire)-->

## In the Aspire dashboard

The app host turns `OpenTelemetry:Enabled` on for every host it starts and leaves the `OTEL_*`
variables Aspire gives each resource as they are: its dashboard's endpoint, protocol and key, and the
resource's name. The logs, traces and metrics of a local run land in the dashboard with no setting of
yours, and Compose keeps exporting nothing.
[Running the app host](../guides/running-the-app-host.md) says how to start it.
<!--#endif-->

## Configure

| Section | What it sets |
|---|---|
| [`OpenTelemetry`](../reference/configuration.md#opentelemetry) | the switch for the logs, traces and metrics; [the `OTEL_*` variables](#export) set the rest |
| [`Shutdown`](../reference/configuration.md#shutdown) | how long in-flight requests drain |
| [Standard ASP.NET Core keys](../reference/configuration.md#standard-aspnet-core-keys) | `Logging:LogLevel:*` |
