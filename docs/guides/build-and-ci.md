---
type: guide
title: Build and CI
description: Which command builds, checks and tests this project, what the gate holds, and what each workflow runs.
---

# Build and CI

## The project tool

`dotnet cleanarch`, the tool this project pins in `.config/dotnet-tools.json`, wraps the `dotnet` and
`docker` commands of this project and prints each one before running it, so the printed line gives
the same result without the tool. No command hides a flag that changes the meaning of a build.
`dotnet cleanarch help` lists the commands with their options, and `dotnet cleanarch <command> --help`
shows one.
[The project tool](../reference/cli.md) says what each command does and when it is refused;
`check` and `verify`, the two this page builds on, are below.

`build`, `test`, `check`, `coverage`, `migrations bundle` and `verify` build in Debug unless
`--configuration Release` asks otherwise.

A file-based C# app under `tools/` is a command of this project's own, as
[the project tool](../reference/cli.md#this-projects-own-commands) says: the SDK `global.json`
requires is all it needs. The first run of a file compiles it, which takes a moment, under the same
`Directory.Build.props` and `.editorconfig` as the solution.

## Check

While you work, `dotnet cleanarch check` runs the part of the gate a change of a few files can
break, on the files `git diff` touches: the working tree, the files not yet tracked and the commits of
the branch since its merge-base with `origin/develop`, or with the first of `origin/HEAD`,
`origin/main`, `origin/master`, `develop`, `main` and `master` that exists, or with `HEAD` when none
does. With nothing touched it says so and passes. In this order it:

1. verifies the format of the C# files touched, as `format --check` does for the whole tree;
2. builds the projects touched and every project that references them, found through the
   `ProjectReference` graph of the solution, or the whole solution when the change touches a file that
   sets the build for all of them: a project or solution file, `Directory.Build.props`,
   `Directory.Build.targets`, `Directory.Packages.props`, `.editorconfig`, `global.json` or
   `nuget.config`;
3. builds every test project that needs Docker, touched or not, so that a compile error there fails
   the command, and names each one as built and not run;
4. runs the architecture tests, whatever was touched, and the unit tests of the projects built, which
   are the projects that need no Docker and, off Windows, not
   [the ones that run on Windows alone](#tests-that-run-on-windows-alone).

The build fails on an `IDE1006` naming rule like any warning. `check` stands in for `verify` on a
small change and for nothing else: it builds the test projects that need Docker and runs none of
them, and leaves out `coverage`, the migration drift check, the vulnerability listing, the `verify` gates and, where the
project has them, the comparison of the generated clients with the OpenAPI reference. Run
`verify` and `coverage` before calling a change done.
<!--#if (templateMaintenance)-->
It also leaves out the template's own gates.
<!--#endif-->

## Tests that run on Windows alone

A test project whose own project file sets a Windows target framework, such as
`<TargetFramework>net10.0-windows</TargetFramework>`, runs on Windows alone. Off Windows, `test`,
`check`, `coverage` and `verify` build it with the rest and leave its tests out, through a solution
filter written under the ignored artifacts folder, and name it before the run and again after it:

```text
Skipped tests/Presentation/<Folder>: it targets net10.0-windows and runs on Windows alone.
```

The run then passes or fails on the other projects; on Windows nothing is left out. The commands read
the target framework in the test project's own file alone, so `WindowsTestProjectTests` fails when a
test project that targets Windows, or references a project that does, does not set it there, names
several target frameworks, or takes a Windows one from a `.props` or `.targets` file.

## The gate

A change is done when this passes, without overrides:

```bash
dotnet cleanarch verify
```

It refuses to start while a context has no migration, then runs the documentation index check, restore, `format --check`, the
build, the tests, the migration drift check for every context, and the vulnerability listing. The
coverage floor is a separate command, `coverage`.
<!--#if (templateMaintenance)-->
In this repository the acceptance matrix also runs `coverage` in a generated project unlike this
checkout, against the same `coverage.minimum`, as
[maintaining the template](../template/maintaining-the-template.md#the-acceptance-matrix) says.
<!--#endif-->
When the project holds the .NET client, it runs `openapi --check` after `verify`, so a contract
change without its regenerated client fails: the check regenerates the client into a temporary folder
with the Kiota the tool manifest pins and fails on any difference from the committed `Generated/`.
<!--#if (anyWeb)-->
With a web workspace it then runs `pnpm install --frozen-lockfile` and compares
`src/Web/packages/api-client/src/generated/schema.ts` with what `openapi-typescript` writes from the
OpenAPI reference, so a contract change without `pnpm api` fails and the message names that command,
then `pnpm audit`, and, once `cleanarch.json` records the workspace, `pnpm lint`, `pnpm test` and
`pnpm build`. Those steps need Node.js and pnpm: without pnpm, `verify` stops before them and says
how to install it, and no option skips them.
<!--#endif-->

On a machine short of memory, `-m:<N>` caps `restore`, `build`, `test`, `coverage` and `verify` at
N MSBuild nodes and N test projects running at once, as in `dotnet cleanarch verify -m:4`.

`verify` fails when a folder's index under `docs/` no longer lists its pages as their frontmatter
says. A gate refuses to pass on nothing: a test run that executed no test and a coverage total over no
assembly both fail. A rule added to a gate comes with the fixture that fails without it.

`TreatWarningsAsErrors`, set in `Directory.Build.props`, fails the build on a compiler's warning, and
`MSBuildTreatWarningsAsErrors`, set in `Directory.Build.targets`, on a warning a build task logs, such
as the Avalonia XAML compiler's. The second is left out of SonarScanner's analysis build, which turns
the first off itself: Sonar reports its findings as warnings for its quality gate to judge, and the
targets file is read after the scanner's own, which define `SonarQubeTempPath`. A diagnostic is
silenced only by a row of the table below, whatever the form: a `#pragma warning disable`, a
`[SuppressMessage]`, a `#nullable disable`, a `<NoWarn>` or a `<WarningsNotAsErrors>`, a severity
lowered to `none`, `silent` or `suggestion`, a `generated_code` section, a test's `Skip` or its
`Assert.Skip`, or a build told not to fail on its warnings. Anything else is fixed in the code. A
diagnostic wrong for one file gets a section of `.editorconfig` naming that file, and its row here.
`SilencedDiagnosticTests` finds each one in the tree and fails on one without its row, on a row that
silences nothing, and on a section that names a file the tree does not hold. Inside a
`generated_code` section, the code is the tool's and keeps the directives the tool writes.

| Diagnostic | Where | Why |
|---|---|---|
| <!--#if (api)--> |
| `CS1591`, `CS1573` | `Directory.Build.props` | The documentation file is generated for the build to report IDE0005 and for the OpenAPI document to read its summaries, not to make every public member of an application carry a comment, which the comment rule would then have restate a name. |
| <!--#endif--> |
| <!--#if (!api)--> |
| `CS1591`, `CS1573` | `Directory.Build.props` | The documentation file is generated for the build to report IDE0005, not to make every public member of an application carry a comment, which the comment rule would then have restate a name. |
| <!--#endif--> |
| `CA1848` | `.editorconfig` `*.cs` | A log call stays one sentence at the line it describes; the `[LoggerMessage]` generator would declare each one apart, as a partial method, to save an allocation no path here has measured as worth it. |
| <!--#if (api)--> |
| `AV0029`, `AV0030` | `src/Presentation/AT.Api/AppTemplate.Api.csproj` | Both ask for `Asp.Versioning.OpenApi`, whose transformer renders a `<see cref>` in a schema description as an empty string and titles the document after the entry assembly; `OpenApiDocumentTests` asserts on both. Project-wide, since AV0029 also fires in the source the OpenAPI generator writes into the build. |
| <!--#endif--> |
| `CA1716` | `.editorconfig` `src/Application/AT.Application.Core/Common/Results/Error.cs` | A C#-only API, and `Error` is the Result pattern's name for the concept; the rule guards a Visual Basic keyword. |
| `CA1000` | `.editorconfig` `src/Application/AT.Application.Core/Common/Results/Result.cs` | `Result<TValue>.Failure` implements the static abstract `IFailable<TSelf>.Failure` the pipeline behaviours call, and the type-inferring `Result.Success` and `Result.Failure` serve every other caller. |
| <!--#if (reminders)--> |
| `S107` | `.editorconfig` `src/Application/AT.Application/Features/Reminders/UseCases/Commands/FireDueReminders/FireDueReminders.cs` | Nine distinct collaborators, each needed once; a parameter object would only rename the constructor. |
| <!--#endif--> |
| `S4035` | `.editorconfig` `src/Domain/AT.Domain.Core/Common/Primitives/Entity.cs` | The abstract base of every aggregate, whose `Equals` compares the runtime type first. |
| <!--#if (localAuth)--> |
| `S6672` | `.editorconfig` `src/Infrastructure/AT.Infrastructure.Auth/Features/Accounts/Adapters/Providers/EmailChangeTokenProvider.cs` | The logger's type argument is fixed by `DataProtectorTokenProvider<AppUser>`, the base class. |
| `S6672` | `.editorconfig` `src/Infrastructure/AT.Infrastructure.Auth/Features/Accounts/Adapters/Providers/PasswordResetTokenProvider.cs` | The logger's type argument is fixed by `DataProtectorTokenProvider<AppUser>`, the base class. |
| <!--#endif--> |
| `S2068` | `.editorconfig` `src/Infrastructure/AT.Infrastructure.Core/Common/Contexts/DefaultConnectionString.cs` | The local Compose database's design-time fallback, not a secret. |
| `S2326` | `.editorconfig` `src/Infrastructure/AT.Infrastructure.Core/Common/Saving/IContextUnitOfWork.cs` | `TContext` is a marker that makes one closed generic per context. |
| <!--#if (files)--> |
| `S3267` | `.editorconfig` `src/Infrastructure/AT.Infrastructure.Persistence/Features/Files/Rows/Mapping/StoredFileMapper.cs` | A reconciliation with two side effects, not a filter. |
| <!--#endif--> |
| <!--#if (todoLists)--> |
| `S3267` | `.editorconfig` `src/Infrastructure/AT.Infrastructure.Persistence/Features/TodoLists/Rows/Mapping/TodoListMapper.cs` | A reconciliation with two side effects, not a filter. |
| <!--#endif--> |
| <!--#if (api)--> |
| `S2139` | `.editorconfig` `src/Presentation/AT.Api/Common/Hosting/DevelopmentDatabaseExtensions.cs` | The development database bootstrap logs critically once, then fails the start. |
| <!--#endif--> |
| <!--#if (webHost)--> |
| `S1075` | `.editorconfig` `src/Presentation/AT.Presentation.Core/Http/Errors/ProblemTypes.cs` | The default problem-type base, on the reserved `.example` domain; `ProblemTypesOptions.BaseUri` replaces it. |
| <!--#endif--> |
| `generated_code`, `IDE0005` | `.editorconfig` `**/Migrations/*.cs` | `dotnet ef` writes the migrations, and one a database has applied is never rewritten. |
| `generated_code` | `.editorconfig` `**/Generated/**.cs` | Kiota writes the .NET client's `Generated/` folder, and `openapi` rewrites it whole. |
| `CA1707` | `.editorconfig` `tests/**/*.cs` | A test's name reads as its claim, its parts separated by underscores. |
| `S1144`, `S2094` | `.editorconfig` `tests/**/*.cs` | A test's reflection probe is an empty type, or carries members only reflection reads: the rule under test sees them, no code calls them. The code under `src/` keeps both rules. |
| <!--#if (templateMaintenance)--> |
| `CA1707` | `launcher/.editorconfig` `CleanArch.Create.Tests/**.cs` | A test's name reads as its claim, its parts separated by underscores. |
| `CA1707` | `launcher/.editorconfig` `CleanArch.Tooling.Tests/**.cs` | A test's name reads as its claim, its parts separated by underscores. |
| `CA1707` | `launcher/.editorconfig` `CleanArch.Cli.Tests/**.cs` | A test's name reads as its claim, its parts separated by underscores. |
| `S125` | `.editorconfig` `*.cs` | The template keeps the branch an option removes inside a `/*#if … #endif*/` comment, which generation unwraps or drops: the commented code is the template's own, and a generated project holds none. |
<!--#endif-->

The build holds the code style: `EnforceCodeStyleInBuild` runs the `.editorconfig` rules during
compilation, so a formatting defect (IDE0055), a private field without its underscore (IDE1006) or an
unused `using` (IDE0005) fails `dotnet build` like any warning. IDE0055 and IDE1006 need their
`dotnet_diagnostic` severity in `.editorconfig`, and IDE0005 needs the documentation file every
project generates; `CodeStyleEnforcementTests` fails when either is missing. What the build cannot
see is left to `format --check`: the order of using directives, the encoding and line endings, and IDE0003
and IDE0049, whose analyzers the SDK's build does not carry. `verify` runs it before the build.

`.cs` files are UTF-8 with BOM: one created without it fails `format --check`, and `format` adds it.
`.md` files are UTF-8 without BOM, with LF line endings: `MarkdownEncodingTests` fails on a BOM or a
CR, and `format` removes both.
<!--#if (githubCi)-->

## Workflows

| Workflow | When | Does |
|---|---|---|
| <!--#endif--> |
| <!--#if (githubCi && api)--> |
| `.github/workflows/ci.yml` | push and pull request to `main` or `develop`, and a manual run | restore, formatting, build, every test project in the solution, tests with coverage and the floor, and the Sonar analysis around them when it is set up; the documentation index check `verify` runs first; the Compose manifest; every image Compose builds, each host's unprivileged and exposing 8080 only, then the stack, the end-to-end suite against it and the browser smoke with a web app |
| `.github/workflows/load.yml` | weekly, and a manual run | the load smoke against the stack started from `.env.example` |
| <!--#endif--> |
| <!--#if (githubCi && !api)--> |
| `.github/workflows/ci.yml` | push and pull request to `main` or `develop`, and a manual run | restore, formatting, build, every test project in the solution, tests with coverage and the floor, and the Sonar analysis around them when it is set up; the documentation index check `verify` runs first; the Compose manifest; every image Compose builds, each host's unprivileged and exposing 8080 only, then the stack, each host that serves HTTP answering `/health` |
| <!--#endif--> |
| <!--#if (githubCi && serverDatabase)--> |
| `.github/workflows/release.yml` | a `v*.*.*` tag | the formatting check, the build and the tests again, the migration bundles, and one image per service Compose builds, each host's and each web app's, pushed to GHCR |
| <!--#endif--> |
| <!--#if (githubCi && !anyWeb)--> |
| `.github/workflows/codeql.yml` | push and pull request to `main` or `develop`, and weekly | CodeQL code scanning of the C# sources, read without a build; alerts land in the repository's Security tab |
| <!--#endif--> |
| <!--#if (githubCi && anyWeb)--> |
| `.github/workflows/codeql.yml` | push and pull request to `main` or `develop`, and weekly | CodeQL code scanning of the C# sources, read without a build, and of the TypeScript in `src/Web`; alerts land in the repository's Security tab |
| <!--#endif--> |
| <!--#if (githubCi && anyWeb)--> |
| `.github/workflows/web.yml` | push and pull request to `main` or `develop`, and a manual run | in `src/Web`: frozen install, lint, test, build, and a failure when the API client differs from the API's document; one image per app |
<!--#endif-->
<!--#if (githubCi)-->

CodeQL reads the C# without building it, so it neither repeats the build `ci.yml` runs nor sees what
a build generates: the output of a source generator is not analysed, the committed Kiota client and
the migrations are.

<!--#endif-->
<!--#if (githubCi && api)-->
The load smoke runs weekly and on demand, never on a change: a hosted runner's timings say nothing
about this code, and its thresholds describe a broken system, so a red run is a broken stack and
fails. [The load smoke](testing.md#the-load-smoke) says what it reads and how to run it against your
own stack.

<!--#endif-->
<!--#if (githubCi)-->
Every action is pinned to a commit SHA and every image to a digest, `permissions` is
`contents: read` unless a job needs more, and a newer run of `ci.yml` or `codeql.yml` on a branch other
than `main` and `develop` cancels the older one.
<!--#endif-->
<!--#if (githubCi && anyWeb)-->
A newer run of `web.yml` cancels the older one on every branch but `main` and `develop`.
<!--#endif-->
<!--#if (githubCi)-->
`WorkflowPinningTests` reads every file under `.github/workflows` and fails on an action named by
anything but its 40-character commit SHA, a local `./` action excepted, and on an image a workflow
runs, as a `container:`, a service, a `docker://` step or the BuildKit driver, without its digest.
<!--#endif-->
<!--#if (gitlabCi)-->

## Pipeline

`.gitlab-ci.yml` runs on a merge request to `main`, `develop` or the default branch, on a push to one
of them, and on a manual run. A newer pipeline cancels the older one, except on those three branches.
<!--#if (api)-->
A pipeline schedule runs the [load smoke](#the-load-smoke) and GitLab's SAST and Secret Detection
jobs, whose rules come from GitLab's templates, and none of the other jobs below.
<!--#endif-->
<!--#if (serverDatabase)-->
A `v*.*.*` tag, or a manual run on a tag, runs the [release](#release) instead, and none of the jobs
below.
<!--#endif-->

| Job | Does |
|---|---|
| <!--#if (sonarPipeline)--> |
| `build-test` | restore, the .NET client against the OpenAPI reference when the project holds it, formatting, the documentation indexes, build, every test project in the solution, tests with coverage and the floor, and the Sonar analysis around them when it is set up; the test results and the coverage kept for 7 days, and the coverage shown on the merge request's diff |
| <!--#endif--> |
| <!--#if (!sonar)--> |
| `build-test` | restore, the .NET client against the OpenAPI reference when the project holds it, formatting, the documentation indexes, build, every test project in the solution, tests with coverage and the floor; the test results and the coverage kept for 7 days, and the coverage shown on the merge request's diff |
| <!--#endif--> |
| <!--#if (api)--> |
| `load` | in a scheduled pipeline only, the load smoke against the stack started from `.env.example` |
| <!--#endif--> |
| <!--#if (api)--> |
| `end-to-end` | the Compose manifest against `.env.example`, every image Compose builds, each host's unprivileged and exposing 8080 only, then the end-to-end suite against the stack, then the browser smoke with a web app |
| <!--#endif--> |
| <!--#if (!api)--> |
| `end-to-end` | the Compose manifest against `.env.example`, every image Compose builds, each host's unprivileged and exposing 8080 only, then the stack, each host that serves HTTP answering `/health` |
| <!--#endif--> |
| <!--#if (anyWeb)--> |
| `web` | in `src/Web`: frozen install, audit, lint, test, build, and a failure when the API client differs from the API's document |
| `web-image` | one image per app under `src/Web/apps`, unprivileged and exposing 8080 only |
| <!--#endif--> |
| GitLab's SAST and Secret Detection jobs | the scanners of GitLab's own templates; their reports are the jobs' artifacts |

The test summary and the coverage floor run whatever the tests answered, and any of the three
failing fails `build-test`. GitLab's SAST runs on every tier, but the merge request widget that lists
its findings is Ultimate's.

Every job that runs containers runs them on a Docker-in-Docker service over TLS, which needs a runner
that allows a privileged service, as GitLab.com's do, and reaches their ports through the service's
host name, `docker`: `build-test` sets `TESTCONTAINERS_HOST_OVERRIDE` for the integration tests.
<!--#if (api)-->
`load` and `end-to-end` set `STACK_PUBLISH_ADDRESS` to `0.0.0.0`, so that the stack publishes its
ports on every address of the service, and `STACK_HOST` to `docker`, the host the end-to-end suite
and k6 reach them on, and the browser smoke with a web app.
<!--#endif-->
<!--#if (!api)-->
`end-to-end` sets `STACK_PUBLISH_ADDRESS` to `0.0.0.0`, so that the stack publishes its ports on
every address of the service, and `STACK_HOST` to `docker`, the host it probes each `/health` on.
<!--#endif-->
<!--#if (files)-->
`end-to-end` also sets `STORAGE_PUBLIC_ENDPOINT`, since the object store's signed URLs name the host
they are reached on.
<!--#endif-->
<!--#if (anyWeb)-->

`.gitlab/ci/web.yml` holds the `web` and `web-image` jobs, and the browser `end-to-end` drives:
`.gitlab-ci.yml` includes it while it exists, so the file a web app brings edits nothing else. A
pipeline cannot fan a job out over the folders it finds, so `web-image` builds the apps one after
the other on a Docker-in-Docker service, and judges each even when another fails.
<!--#endif-->

Every image is pinned to a digest, and the .NET jobs run the SDK image every Dockerfile builds with.
<!--#if (api)-->
Docker's command-line client with its Compose and Buildx plugins, and k6, are pinned to a version
and its checksum.
<!--#endif-->
<!--#if (!api)-->
Docker's command-line client with its Compose and Buildx plugins is pinned to a version and its
checksum.
<!--#endif-->
<!--#if (anyWeb)-->
Node.js is pinned the same way, and pnpm comes from corepack, at the version and checksum
`packageManager` names in `src/Web/package.json`.
<!--#endif-->
GitLab's SAST and Secret Detection templates are the only includes not in this repository: they follow
the instance's version, and nothing pins them on every instance. `GitLabPipelinePinningTests` reads
`.gitlab-ci.yml` and the files it includes, and fails on an image or a service without its digest,
an image a script runs among them, on an include that is neither a local file nor one of those two
templates, on a local include of a missing file that no `rules: exists` guards, on a pipeline file
nothing includes, and on an SDK image other than the Dockerfiles'.
<!--#if (api)-->

### The load smoke

`.gitlab/ci/load.yml` holds `load`, which only a scheduled pipeline runs, with GitLab's SAST and
Secret Detection jobs beside it. GitLab keeps a schedule in the project's settings, not in a file:
create one under **Build > Pipeline schedules**, on the default branch, weekly, such as
`41 5 * * 1`; its **Run** button runs it on demand. A shared runner's
timings say nothing about this code, and the thresholds describe a broken system, so a red run is a
broken stack and fails the pipeline. [The load smoke](testing.md#the-load-smoke) says what it reads
and how to run it against your own stack.
<!--#endif-->
<!--#endif-->
<!--#if (sonar)-->

## Sonar

The build references the Sonar analyzer, `SonarAnalyzer.CSharp`, versioned in `Directory.Packages.props`,
so its rules fail `dotnet build` like any other warning and the gate above runs them.
It covers the projects of the solution, as the scanner CI runs does: a file-based program, which `dotnet run <file>.cs`
builds on its own, is not one. Locally every rule runs on the tests too; CI applies to a test project only the rules written for tests, so the local run is
the stricter one. `.editorconfig` raises nine rules the default profile leaves off to warnings: S107 (seven
parameters at most), S110, S1192, S1479, S2342, S2436, S3776 (a cognitive complexity of 15 at most), S6664 and
S6669. A rule that is wrong for one file is silenced where [the gate](#the-gate) lists it, never by a
`#pragma` or a lowered severity.
<!--#if (templateMaintenance)-->
In this repository the template's own tools name the analyzer in their header, so `dotnet run` builds
each of them under the same rules and fails on any of its warnings: `tools/CheckComments.cs` and
`tools/CheckDocPaths.cs` take its version from `Directory.Packages.props`, and the three that opt out
of central versions write it, which `TemplatePackagingTests` holds equal to the central one.
<!--#endif-->

In CI the scanner replaces the analyzers of the build with the ones the server's quality profile holds, so
the version of the NuGet package and the version of the server's plugin can differ; an `.editorconfig`
severity applies to both, the compiler reading it before either analyzer.

SonarCloud's quality gate is the one part that stays outside the gate: it needs a server and a token, which a
clone does not have.
<!--#endif-->
<!--#if (sonarWorkflow)-->
In CI it can still fail a pull request: the quality gate judges new code only, so the code already
there blocks nobody. It runs inside the `Build & test` job of `.github/workflows/ci.yml`, around the
build and the tests that job already runs, so the code is not built a second time. The job waits on
the quality gate and fails when it is red or when SonarCloud cannot be reached, which makes the gate
a required check wherever `Build & test` is one. The steps are skipped until the repository variables
`SONAR_ORGANIZATION` and `SONAR_PROJECT_KEY` are set, and for a fork's or Dependabot's pull request;
they read the secret `SONAR_TOKEN`. The first analysis of the default branch can come back red,
since everything is new code until a baseline exists.
<!--#endif-->
<!--#if (sonarPipeline)-->
In CI it can still fail a merge request: the quality gate judges new code only, so the code already
there blocks nobody. It runs inside the `build-test` job of `.gitlab-ci.yml`, around the build and the
tests that job already runs, so the code is not built a second time. The job waits on the quality
gate and fails when it is red or when SonarCloud cannot be reached. The steps are skipped until the
CI/CD variables `SONAR_ORGANIZATION` and `SONAR_PROJECT_KEY` are set, for a fork's or Renovate's merge
request, and for a push to a branch other than the default one; they read the masked variable
`SONAR_TOKEN`. The first analysis of the default branch can come back red, since everything is new
code until a baseline exists.
<!--#endif-->
<!--#if (sonar)-->

Locally:

```bash
docker compose --profile sonar up -d --wait sonarqube   # http://localhost:9111, admin/admin
dotnet cleanarch sonar                         # after setting SONAR_TOKEN in .env
```

The scanner needs a JRE, which `tools/sonar-scanner.Dockerfile` supplies, so your machine needs none.
It builds into `artifacts/sonar`, leaving your `bin/` and `obj/` alone. It runs the Docker-free tests
only, so it reports less coverage than CI, and, the scanner running on Linux, names and leaves out
[the ones that run on Windows alone](#tests-that-run-on-windows-alone).
<!--#endif-->
<!--#if ((githubCi || gitlabCi) && serverDatabase)-->

## Release

<!--#endif-->
<!--#if (githubCi && serverDatabase)-->
Push a tag such as `v1.2.3`. The release re-runs the formatting check, the build and the tests on a
fresh restore, which reads the advisories again, then publishes to GHCR one image per
service Compose builds, each host's and each web app's, named after the service, each as `1.2.3`,
`1.2`, `1` and `latest` (a prerelease tag never moves `latest`), multi-arch, with an SBOM and a signed
provenance attestation, and uploads the migration bundles built from the same commit. It needs no
secret beyond `GITHUB_TOKEN`. Applying the bundles is yours:
[deployment](deployment.md#migrations-at-release).
<!--#endif-->
<!--#if (gitlabCi && serverDatabase)-->
Push a tag such as `v1.2.3`, or run the pipeline on an existing tag. `.gitlab/ci/release.yml`, which
`.gitlab-ci.yml` includes, re-runs the formatting check, the build and the tests in `verify` on a
fresh restore, which reads the advisories again, then `container-image` publishes to the
project's container registry one image per service Compose builds, each host's and each web app's,
named after the service, one after the other, each as `1.2.3`, `1.2`, `1` and `latest` (a prerelease
tag never moves `latest`), multi-arch, with BuildKit's SBOM and provenance, signed by cosign with the
pipeline's identity, keyless, through Sigstore; and `migration-bundle` keeps the bundles built from the
same commit as its artifacts for 90 days. It needs no variable beyond those GitLab gives every job.
Applying the bundles is yours: [deployment](deployment.md#migrations-at-release), which also says how
to verify an image.
<!--#endif-->
<!--#if ((githubCi || gitlabCi) && serverDatabase)-->

The release lists the images from `docker compose config` and builds each with `docker buildx bake`,
from the context, Dockerfile and arguments its service names, so a host or a web app added to the
stack is released with no change to the pipeline. `ReleaseImageTests` holds that Compose builds an
image for every host under `src/Presentation` and every web app, and for nothing else but the
migration runners.
<!--#endif-->
<!--#if ((githubCi || gitlabCi) && serverDatabase)-->
The release leaves out `migrate` and every `migrate-<context>` service, which run the migrations for
the local stack: it ships the bundles themselves. `MigrationRunnerTests` holds that only those
services bear such a name.
<!--#endif-->
<!--#if (gitlabCi && serverDatabase)-->

The release's binfmt, BuildKit and SBOM scanner images are pinned by digest, and cosign to a version
and its checksum.
Sigstore's public instance trusts the pipelines of GitLab.com alone: on a self-managed instance the
signing fails until cosign is pointed at a Sigstore instance that trusts it, as
[verifying an image](deployment.md#verifying-an-image) says.
<!--#endif-->

## Supply chain

<!--#if (githubHost)-->
Every dependency but the SDK is at an exact version, and `.github/dependabot.yml` proposes updates
weekly, in bands. It ignores the majors of what follows .NET's own: the runtime packages
whose major is the target framework's, `dotnet-ef`, `CleanArch.Cli` and the .NET images. A project
stays on its .NET line, and moving to another is a migration, not a bot's pull request. It also
ignores every update of `Microsoft.CodeAnalysis.CSharp`, which `Microsoft.EntityFrameworkCore.Design`
pins exactly: alone it fails to restore, so it moves by hand with that package. The SDK is a floor, and every band of its major version is
supported: `global.json` names `<major>.0.100` and lets any later feature band run, so a machine on its
distribution's package builds the project (Ubuntu ships the 1xx band alone). Each Dockerfile pins the
SDK image it builds with, and Dependabot's `docker` ecosystem moves that pin. `SdkBandTests` holds the floor.
The toolchain, the pinning and Dependabot are rows of [the stack](../architecture/README.md#the-stack).
<!--#endif-->
<!--#if (gitlabHost)-->
Every dependency but the SDK is at an exact version, and Renovate proposes updates weekly from
`.gitlab/renovate.jsonc`, in the bands Dependabot uses on GitHub. It ignores the majors of
what follows .NET's own: the runtime packages whose major is the target framework's, `dotnet-ef`,
`CleanArch.Cli` and the .NET images of the Dockerfiles and the pipeline. A project stays on its .NET
line, and moving to another is a migration, not a bot's merge request. It also disables every update
of `Microsoft.CodeAnalysis.CSharp`, which `Microsoft.EntityFrameworkCore.Design` pins exactly: alone
it fails to restore, so it moves by hand with that package. The SDK is a
floor, and every band of its major version is supported: `global.json` names `<major>.0.100` and lets
any later feature band run, so a machine on its distribution's package builds the project (Ubuntu
ships the 1xx band alone). Each Dockerfile and the pipeline pin the SDK image they build with, and
Renovate moves that pin. `SdkBandTests` holds the floor.
The toolchain, the pinning and Renovate are rows of [the stack](../architecture/README.md#the-stack).
<!--#endif-->
<!--#if (!githubHost && !gitlabHost)-->
Every dependency but the SDK is at an exact version. The SDK is a floor: `global.json` names
`<major>.0.100` and lets any later feature band run, so every band of the major version is supported,
a distribution's package included, and each Dockerfile pins the SDK image it builds with.
`SdkBandTests` holds the floor.
No dependency update is proposed: this project was generated without a code host's files, so its CI
and its updates are its team's to add.
The toolchain and the pinning are rows of [the stack](../architecture/README.md#the-stack).
<!--#endif-->

| Dependency | Pinned in |
|---|---|
| NuGet packages | `Directory.Packages.props` |
| The SDK, as a floor | `global.json` |
| The .NET tools | `.config/dotnet-tools.json` |
| <!--#if (githubHost)--> |
| Container images and actions | their digest or commit SHA, beside the tag |
| <!--#endif--> |
| <!--#if (gitlabCi)--> |
| Container images, and a tool a pipeline job downloads | their digest, beside the tag; the tool's version and its SHA-256 |
| <!--#endif--> |
| <!--#if (!githubHost && !gitlabCi)--> |
| Container images | their digest, beside the tag |
| <!--#endif--> |
| <!--#if (anyWeb)--> |
| Node, pnpm and the web packages | `src/Web/.node-version`, `src/Web/package.json`, `src/Web/pnpm-lock.yaml` |
<!--#endif-->
<!--#if (anyWeb)-->

`NodeVersionTests` holds Node.js to one version: the `node` image of every web app's Dockerfile
runs exactly the version in `src/Web/.node-version`, which CI and developers run, and `engines.node`
in `src/Web/package.json` and every `@types/node` of the workspace name its major.
`src/Web/packages/api-client/test/pnpm-overrides.test.ts` reads the installed packages and fails,
naming the line of `src/Web/pnpm-workspace.yaml` to remove, once an override matches no installed
dependency or the `@redocly/openapi-core` patch serves nothing any more.
<!--#endif-->
<!--#if (anyWeb && githubHost)-->
A patch or a minor arrives in Dependabot's pull request on the images; write its version to
`src/Web/.node-version` in that pull request, which `NodeVersionTests` fails on until then.
A new major arrives from Dependabot too, and stays red, held by `NodeVersionTests`, until it is done
by hand: `src/Web/.node-version`, `engines.node`, `@types/node` and every `FROM node:` move together.
<!--#endif-->
<!--#if (templateMaintenance)-->
In this repository a Dependabot pull request on the images or the actions receives, as a commit of
its own, the copies of the versions it moves that no ecosystem reads, `src/Web/.node-version` among
them: [pinned copies](../template/maintaining-the-template.md#pinned-copies).
<!--#endif-->
<!--#if (anyWeb && gitlabHost)-->
Renovate's `node` group moves the web images' `node`, `src/Web/.node-version` and `@types/node` in
one merge request within the major, and in another across it, which stays red, held by
`NodeVersionTests`, until `engines.node` follows by hand. pnpm's own version, in `packageManager`,
and the `overrides` of `src/Web/pnpm-workspace.yaml` are moved by hand.
<!--#endif-->
<!--#if (anyWeb && gitlabCi)-->
`GitLabPipelinePinningTests` holds that merge request red too until `.gitlab/ci/web.yml` installs the
same Node.js: set `node` and `node_sha256` there from the release's `SHASUMS256.txt`, since no bot
computes a checksum.
<!--#endif-->
<!--#if (anyWeb && !githubHost && !gitlabHost)-->
No bot proposes a newer Node.js: a patch, a minor or a major is taken by hand, and
`src/Web/.node-version`, `engines.node`, `@types/node` and every `FROM node:` move together, or
`NodeVersionTests` fails.
<!--#endif-->
<!--#if (githubHost)-->

Dependabot updates the base images of every Dockerfile the project holds: the `docker` ecosystem
of `.github/dependabot.yml` names the folder of each, the root for the one every .NET host builds
from, and no folder without one, which `DockerfileUpdateTests` holds, so a Dockerfile added in another
folder fails the gate until its folder joins the list.
<!--#endif-->
<!--#if (gitlabHost)-->

Renovate updates the base images of every Dockerfile the project holds: the `dockerfile` rule of
`.gitlab/renovate.jsonc` enables each, the root `Dockerfile` every .NET host builds from among them,
which `RenovateConfigurationTests` holds, so a Dockerfile added in another folder fails the gate until
the rule names it.
<!--#endif-->
<!--#if (gitlabHost)-->

### Turning Renovate on

Renovate runs outside the project and reads `.gitlab/renovate.jsonc` from the default branch; until
it runs, nothing is proposed. On GitLab.com, install the Mend-hosted Renovate app from the Mend
Developer Platform and give it this project: Mend holds the token and keeps Renovate current. On a
self-managed instance, a project of its own includes the template of Renovate's runner project on
GitLab.com and runs it on a pipeline schedule, with a bot's access token holding the `api`,
`read_user` and `write_repository` scopes in its `RENOVATE_TOKEN` variable and this project's path in
`RENOVATE_EXTRA_FLAGS`, as that template's README says; pin the template's `ref`, and its
`CI_RENOVATE_IMAGE` by digest. This project's pipeline runs no Renovate job, so the bot's token
reaches no job of its own.

Renovate opens merge requests on Monday from 06:00 to 10:00, Paris time, a window wide enough for a
run that starts late, within Dependabot's limits added up, since it counts every open merge request
against one limit. It keeps a digest written beside a tag and moves the two together, groups what
Dependabot groups, shows no dashboard and merges nothing by itself. `global.json` stays on its first
band, as on GitHub.
<!--#endif-->
<!--#if (gitlabCi)-->
The .NET SDK image moves in every Dockerfile and the pipeline in one merge request, which
`RenovateConfigurationTests` holds, since one SDK runs the gate and builds the images. An image or a
tool that a pipeline script names is bumped by hand, beside the comment that says so.
<!--#endif-->
<!--#if (gitlabHost)-->
Renovate proposes no fix for an advisory on GitLab, since its vulnerability alerts read GitHub's:
`NuGetAudit` fails the build on one, as the next section says.
<!--#endif-->

### An advisory fails the build

`NuGetAudit` fails the build on any known advisory, `low` included, on a direct package as on a
transitive one: `Directory.Build.props` sets `NuGetAuditMode` to `all` and `NuGetAuditLevel` to
`low`, under `TreatWarningsAsErrors`. A project that is born vulnerable does not build in silence,
so a build can fail the day an
advisory is published, with no change to the code.

The level is `low` rather than `moderate` or `high`: a low advisory still reaches every instance of
the project, and the line between low and moderate is the advisory author's judgement, not this
project's. The audit fails rather than warns, because nobody reads a warning that has stood in the
output for weeks, and a project generated on a vulnerable dependency would say so where no one looks.
The mode is `all` because most advisories arrive through a package nobody references. Every failure
ends in a decision recorded in `Directory.Packages.props` or in a dated `NuGetAuditSuppress`, so the
list of what the project accepts is the list of those two. The rule is revisited when NuGet can tell
advisories on a package's reachable code from the rest, or when a failing build the day an advisory
is published costs more than a project born vulnerable.

When the build stops on an `NU1901`, `NU1902`, `NU1903` or `NU1904`:

1. Read the warning: it names the package, its version and the advisory's address.
2. Raise the package in `Directory.Packages.props`. Most advisories arrive through a package nobody
   references directly; the answer is then a transitive pin there, with a guidance line saying
   when it can go. Stay on the major the referencing package was built against.
3. When no fixed version exists or can be taken yet, add `<NuGetAuditSuppress Include="<advisory URL>" />`
   to `Directory.Build.props` for that one advisory, with a guidance line giving the date and the
   reason, and remove it when a fixed version ships.

Never lower the level, switch the audit to `direct`, or put the code in a `<NoWarn>`:
`NuGetAuditPolicyTests` fails on each. `dotnet list package --vulnerable --include-transitive` exits
zero whatever it finds, so `verify` reads what it prints. CI runs no listing: its restore starts from
an empty cache and reads the advisories again, so the build already fails on one, where a restore on
a developer's machine that changes nothing does not read them.
<!--#if (anyWeb)-->

<!--#if (githubCi)-->
`pnpm audit` holds the web packages to the same rule: `verify` and the web workflow run it, and any
advisory fails, whatever its severity.
<!--#endif-->
<!--#if (gitlabCi)-->
`pnpm audit` holds the web packages to the same rule: `verify` and the pipeline's `web` job run it,
and any advisory fails, whatever its severity.
<!--#endif-->
<!--#if (!githubCi && !gitlabCi)-->
`pnpm audit` holds the web packages to the same rule: `verify` runs it, and any advisory fails,
whatever its severity.
<!--#endif-->
The answer is the same too: raise the dependency, or pin a
patched release under `overrides` in `src/Web/pnpm-workspace.yaml` with a comment saying when it can go;
a package that cannot take the pinned release as it is gets a pnpm patch in `src/Web/patches/`.
An app its CLI creates brings its own dependencies into the workspace: one that asks again for a
release an override no longer pins fails `pnpm audit` in that project, and the answer is the same
override, put back.
<!--#endif-->
<!--#if (templateMaintenance)-->

The template builds what nuget.org serves each week, so an advisory published since the last release
shows before a user meets it:
[the weekly build of the published package](../template/maintaining-the-template.md#the-published-package-each-week).
<!--#endif-->
