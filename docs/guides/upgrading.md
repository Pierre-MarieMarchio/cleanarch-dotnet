---
type: guide
title: Upgrading
description: How to see what a newer version of the package that generated this project changes here before taking any of it.
---

# Upgrading

## When

A newer version of `CleanArch.WebApi.Templates`, the package that generated this project, is out, and
you want to know what it changes here before taking any of it. `upgrade-report` answers: it
generates this project twice, from the version `cleanarch.json` records and from the newer one, and
compares both generations with the files here. It writes nothing in the project; what to take stays
your decision, file by file.

## Steps

A project generated before `dotnet cleanarch` existed has no tool yet. Add it at the newer
version, which is the first to publish it: `dotnet new tool-manifest` where `.config` holds no
manifest, then `dotnet tool install CleanArch.Cli --local --version <newer version>`. Where the
project has no `cleanarch.json`, run `dotnet cleanarch adopt` first, which writes it from the
project's files; the report then reads the version it records. The task launcher the project
holds and its generators are what the report lists under **Removed**, and what replaces each task
is [the project tool](../reference/cli.md).

1. Read the report:

   ```bash
   dotnet cleanarch upgrade-report --keep <folder>                  # the latest stable version
   dotnet cleanarch upgrade-report --keep <folder> --to <version>   # a given one, a prerelease included
   ```

   It installs the package at both versions from the NuGet sources the NuGet configuration of this
   project and of the machine names, each in a template hive of its own under the system's
   temporary folder, which it deletes when it ends. Only the package's name and its versions reach
   a source: no file of the project leaves the machine. `--source <path>` reads a package file, or a
   folder of them, instead of the sources. `--keep <folder>` keeps the two generations, outside the
   project, as `<folder>/<version>`; `--json <file>` writes the report there as JSON as well.

   The report stays on the .NET this project builds, the `targetFramework` `cleanarch.json`
   records: the latest stable version is the latest that still generates it, and a `--to` version
   that no longer does is refused. A version's major is the newest .NET it generates; it generates
   an LTS, such as `net10.0`, up to the major of the next LTS, and an STS, such as `net11.0`, in its
   own major alone. Moving to another .NET is a migration rather than an upgrade: no report covers
   it, so generate a project at the newer version in a folder of its own and compare by hand, as
   [the end of this page](#what-the-report-compares) says for a project without `cleanarch.json`.
2. Read the changelog entries the report quotes, those between the version here and the newer one: a
   minor or patch version is taken file by file, and a major version changes something whose adoption
   takes work by hand, which its entry says. A major can stop generating this project's .NET, and
   the report then stays on the last version that does.
3. Take the decisions it lists first: an option one version has and the other has not, a value or a
   default that changed. A renamed option reads as one removed and one added: the report never
   assumes that two options are the same. A setting the project's version ships in an
   appsettings file, that the newer version no longer has and that the file here still sets,
   is listed with its file, and the changelog entry says what replaces it. A key the newer file
   drops while the newer configuration reference still documents it is still read, its default now
   in the options class, and is not listed. The report reads those files only: a value set in the
   environment or in a deployment is for you to look for.
4. Copy each file listed under **Take** from `<folder>/<newer version>/<path>`: the newer version
   changed it, and this project did not.
5. Merge each file listed under **Merge** by hand, from the diff the report closes with:

   ```bash
   git merge-file <path> <folder>/<project version>/<path> <folder>/<newer version>/<path>
   ```

   merges it three ways and marks each conflict. A note says why a file is there when this project
   did not change it itself: bootstrap or a scaffold edits it, or the join of a part added since.
6. Add each file listed under **Added**, and delete each one under **Removed**, unless the note says
   this project made it its own.
7. Read **Changed scaffold descriptors**: the framework's CLI now creates that part differently,
   and the part here was created already, so take what the new descriptor brings by hand. Read
   **Generated features that carry code the generator no longer writes** as well: it names, from
   `.feature-manifest/`, the files of a generated feature that can shed code, and what replaces it.
8. Set `template.version` in `cleanarch.json` to the newer version, then pin the project's tool at
   that version with `dotnet tool update CleanArch.Cli --local --version <newer version>`.
9. Run with `--dry-run` each generator whose code templates this project copied under
   `code-templates/`: a copy whose template the newer tool changed warns, starting with `warning: `,
   and still writes from the copy. Take the tool's change by copying the template again and merging
   this project's text into it with `git merge-file`, from the untouched copy committed before it
   was edited, as [changing generated code](changing-generated-code.md#when-the-tool-changes-a-template)
   shows.
10. Run `dotnet cleanarch format`, which orders the using directives as bootstrap did,
    then `dotnet cleanarch verify`.

## A project whose root folders are capitalised

The root folders are `src`, `tests` and `tools`; a project generated from a 1.x version has them
as `Src`, `Tests` and `Tools`. The report pairs a file under one of them with the same file under
its lowercase name, so it classifies each file as usual and names it as this project holds it,
each generation's diff at that generation's own path. Move the folders as a commit of their own,
each in two steps, since a file system that ignores case ignores a rename that changes case alone:

```bash
git mv Src src-tmp && git mv src-tmp src
git mv Tests tests-tmp && git mv tests-tmp tests
git mv Tools tools-tmp && git mv tools-tmp tools
```

Then rewrite each path that still names them, which `git grep -nE '(^|[^A-Za-z])(Src|Tests|Tools)/'`
lists, before 2.0.0 cased, in the solution, the project files, the Dockerfiles, `.dockerignore`, the
workflows and the pages, and check the move with `dotnet build`.

<!--#if (aspire)-->
## A project whose app host sits in its own subfolder

A project generated before the app host moved holds it in `src/AppHost/<Initials>.AppHost/`; the
app host now sits at the root of `src/AppHost/`, the one project of a folder that is no layer. Move
it as a commit of its own:

```bash
git mv src/AppHost/<Initials>.AppHost/* src/AppHost/
```

Then rewrite the paths that still name the subfolder, which `git grep -n 'AppHost/<Initials>.AppHost'` lists, in the
solution, the test projects and the pages, and check the move with `dotnet build`. The app host's
user secrets follow its project file, so its generated passwords survive the move.

<!--#endif-->
<!--#if (canAddFeature)-->
## A feature generated before the shared pagers and trackers

A feature that `add feature` wrote before the paging, the tracker's flush and the repository's
identity map were shared keeps its own copies, and they keep working as long as the project keeps
its `AggregateTracker.cs`. The report names them under **Generated features that carry code the
generator no longer writes**. It reads `.feature-manifest/`, since the generations it compares
hold none of this project's features, and lists each file a manifest records that still holds the
old tracker interface, `FlushTo`, repository `LoadOrTrack`, sort map or page methods, or the
owner-id page the account sweep read, when the target ships what replaces it. Each line says what
replaces it, and whether the change is required once a newer file is taken or only shortens the
feature, as `add feature` now writes it. The report rewrites none of them:

- `Rows/Tracking/<Feature>Tracker.cs`: pass the mapper's writer as the constructor's second
  argument, `(record => record.Version, mapper.WriteTo)`, and delete its `FlushTo` unless it writes
  something `WriteTo` does not. This change is required once the newer `AggregateTracker.cs` is in.
- `Rows/Tracking/I<Feature>Tracker.cs`: delete it, and name
  `IAggregateTracker<<Feature>, <Feature>Record>` in its place in the repository, and in
  `PersistenceModule.cs` while the module still registers the tracker by name rather than
  [by convention](#a-project-that-registers-each-feature-by-name).
- `Access/Repositories/<Feature>Repository.cs`: derive from `AggregateRepository<<Feature>,
  <Feature>Record>`, passing it the tracker, `mapper.ToAggregate` and `record => record.Id`, and
  delete its `LoadOrTrack`.
- `Access/Queries/<Feature>SortMap.cs` and `<Feature>Queries.cs`: replace the map by a `SortTable`,
  one line per sortable field, and the two page methods by `ToPageAsync`, as
  [shared mechanisms](../architecture/shared-mechanisms.md#pagination) shows.
- `Common/Queries/OwnerIdPage.cs` in the persistence project: delete it. This change is required
  once the newer `Common/Queries/Pages.cs` is in, whose `ToOwnerIdPageAsync` has the same signature
  in the same namespace, so the build would find the call ambiguous.

## An aggregate generated with a parameter per field

An aggregate that `add feature` wrote before takes one parameter per field in its constructor,
`Create`, `Rehydrate` and `Update`. From eight parameters on, the Sonar analyzer the newer
`Directory.Build.props` brings fails the build on S107, so the report names each such aggregate under
**Generated features that carry code the generator no longer writes**, as a change required once
that file is in. `add feature` now writes the fields as one record; rewrite the feature the same way:

- `Model/Entities/<Feature>Content.cs`, beside the aggregate: a positional record of the fields, in
  their order and with their types.
- `Model/Entities/<Feature>.cs`: the constructor, `Create`, `Rehydrate` and `Update` take a
  `<Feature>Content content` in place of the fields. `Create` and `Update` pass it through a private
  `Checked`, which returns a new content of each field's `Require<Field>` result, or of its value
  when it has no rule; `Rehydrate` hands it to the constructor unchecked.
- The create and update handlers build the record from the command, the mapper's `ToAggregate` from
  the row, and the aggregate's and the mapper's tests from their samples.

An aggregate with fewer fields builds as it is, but `add field` compares each member with what
`add feature` writes today and refuses, as changed by hand, each one still written the old way.

## A feature generated before the context scanned its assembly

`AppDbContext` now applies every configuration of its assembly by a scan and declares no set and no
schema of a feature. A feature that `add feature` wrote before keeps its lines in the context, and
works as long as the project keeps its `AppDbContext.cs`; the report does not name it.
<!--#if (api)-->
Taking the newer `AppDbContext.cs` asks three changes of each such feature:
<!--#endif-->
<!--#if (!api)-->
Taking the newer `AppDbContext.cs` asks two changes of each such feature:
<!--#endif-->

- `Rows/Configurations/<Feature>RecordConfiguration.cs`: declare
  `internal const string Schema = "<schema>";`, the value the context declared, and pass `Schema`
  to `ToTable`; its test in `Persistence.UnitTests` names `<Feature>RecordConfiguration.Schema`.
- `Access/Queries/<Feature>Queries.cs`, `Access/Repositories/<Feature>Repository.cs` and
  `Access/Stores/<Feature>Store.cs`, whichever it has: read `context.Set<<Feature>Record>()` where
  they read `context.<Features>`.
<!--#if (api)-->
- `TestDatabase` in the integration tests, and the feature's anonymisation or author erasure test
  if it has one: write the schema as a literal, `"<schema>"`, where they name
  `AppDbContext.<Features>Schema`.
<!--#endif-->

Its manifest stays as it is: `remove feature` undoes the context lines it records while they are
still there, and reads the feature's schema from them. The newer `add feature` refuses a context
that does not scan, since the feature it writes would never reach the model.

<!--#endif-->
## A project that registers each feature by name

A project generated before
[registration by convention](../architecture/layers-and-projects.md#registration-by-convention)
names each feature in its modules and in each host, and keeps working as long as it keeps those
files. Taking the newer `ApplicationModule.cs`, a newer infrastructure module or a host's newer
composition takes the convention with it, and these lines then go:

| File | Lines to delete | What registers them now |
|---|---|---|
| `ApplicationModule.cs` | each `Add<Feature>()` method, the `AddFeature` helper, each `AddDomainEventConsumer` line | `AddApplicationModule(configuration)`, which ends with `AddFeatureServices` and keeps the settings it binds |
| each host's `<Host>Composition.cs` | each `services.Add<Feature>()` line, `AddPurgeExpiredIdempotencyKeys`, `AddOrphanedUserDataSweep`, `AddExternalIdentity` | one `services.AddApplicationModule(configuration)` |
| each infrastructure module | each `TryAddScoped` or `AddScoped` of a class in an adapter folder, each `AddScopedTracker` line, a method they leave empty such as `AddExternalIdentityPersistence` | `return services.AddAdapters(typeof(<Capability>Module).Assembly);`, the module's last line |
| `BackgroundJobsModule.cs` | each `Add<Feature>Jobs(configuration)` call | `AddBackgroundJobs`, which finds each `IFeatureJobs` class of its host |

Each `Add<Feature>Jobs` method of a host becomes a `<Feature>Jobs.cs` file holding an
`internal sealed` class that implements `IFeatureJobs`, whose `Add` takes the method's body, as
`MaintenanceJobs.cs` shows; the extension file goes once it holds nothing else. A line left behind
costs nothing for an adapter, whose port the convention then skips, and registers a consumer or an
erasure policy twice, which `SeveralImplementationsTests` counts: delete those first. An adapter the
project keeps in a folder outside the convention's table stays registered by its own line.

<!--#if (canAddFeature)-->
A feature that `add feature` wrote before has its registrations recorded in its manifest. Delete
each recorded block whole: `remove feature` reads a block that is gone as undone, and refuses one
left in part. The newer `add feature` and `add event` refuse a module that does not register by
convention, since what they write would never be registered. A copy of
`OrphanedUserDataSweepJobsExtensions.cs.txt` under `code-templates/add-feature` names no template
any more: copy `OrphanedUserDataSweepJobs.cs.txt` again and carry the copy's changes into it.

<!--#endif-->
The code templates of `add event` and `add setting` take no `configured` flag any more, since every
test they write composes the application layer through `AddApplicationModule`: a copy that names
the flag is refused, so copy the template again and carry the copy's changes into it.

## A project that sets the old mail keys

A project generated before the SMTP keys moved under `Email:Smtp`, and the Postmark section under
`Email`, sets the old keys. Its host stops at start-up and names the key that replaces each one it
still finds. Rename each, in the appsettings files, the environment and the deployment:

| Old key | New key | Environment variable |
|---|---|---|
| `Email:Host` | `Email:Smtp:Host` | `Email__Smtp__Host` |
| `Email:Port` | `Email:Smtp:Port` | `Email__Smtp__Port` |
| `Email:Security` | `Email:Smtp:Security` | `Email__Smtp__Security` |
| `Email:UserName` | `Email:Smtp:UserName` | `Email__Smtp__UserName` |
| `Email:Password` | `Email:Smtp:Password` | `Email__Smtp__Password` |
| `Email:AllowInsecureTransport` | `Email:Smtp:AllowInsecureTransport` | `Email__Smtp__AllowInsecureTransport` |
| `Postmark:ServerToken` | `Email:Postmark:ServerToken` | `Email__Postmark__ServerToken` |
| `Postmark:ApiBaseUrl` | `Email:Postmark:ApiBaseUrl` | `Email__Postmark__ApiBaseUrl` |
| `Postmark:MessageStream` | `Email:Postmark:MessageStream` | `Email__Postmark__MessageStream` |

The report lists the old keys an appsettings file here still sets; a value set in the environment
or in a deployment is for you to look for.

<!--#if (localAuth)-->
## A project that confirms addresses by a mailed link

A project generated before the registration code creates an account when an address registers, and
confirms the address when its holder opens a mailed link. The newer version creates no account until
the address proves a code mailed to it
([registration](../features/accounts.md#registration-and-email-confirmation)). A project generated
before it should take it, and do by hand what the report cannot:

1. Write the identity context's migration for the pending registrations with
   `dotnet cleanarch migrations add <Name> --context auth`, then apply it as any other.
<!--#if (api)-->
2. Run `dotnet cleanarch openapi`: `register` answers a `registrationId`, `register/verify` and
   `register/resend` join it, and the clients written from the reference follow.
3. Delete the `EmailConfirmation` and `IdentityTokens` sections from the appsettings files, and
   their keys from the environment and the deployment, `CONFIRM_EMAIL_URL` under Compose included:
   nothing reads them any more. The new `Registration` section needs no value.
4. Replace a front end's `/confirm-email` page with a step of its registration page that asks for
   the mailed code, as [the pages contract](../features/accounts.md#the-pages-the-mailed-links-open)
   says: `register/verify` takes the code with the `registrationId` and signs the account in.
<!--#else-->
2. Delete the `EmailConfirmation` and `IdentityTokens` sections from the appsettings files, and
   their keys from the environment and the deployment, `CONFIRM_EMAIL_URL` under Compose included:
   nothing reads them any more. The new `Registration` section needs no value.
<!--#endif-->

<!--#if (api)-->
A link mailed before the upgrade opens nothing any more: `confirm-email` and
`resend-confirmation-email` answer `410` `auth.emailConfirmation.retired`, and its holder registers
again.
<!--#endif-->
An account whose address was never confirmed cannot be confirmed either. The maintenance pass
deletes every such account at its first run, whatever its age and its external sign-ins, as an
administrator's deletion does, and a verified registration or an external sign-in at its address
replaces it. `Jobs:Maintenance:PurgeUnconfirmedAccountsEnabled` set to `false` keeps them.
<!--#if (api)-->
`DELETE /api/v1/maintenance/accounts/unconfirmed` deletes them at once.
<!--#endif-->

<!--#if (api)-->
The accounts already confirmed stay as they are. Review them, and consider asking their holders to
check their sessions and sign-in methods and to reset their password through `forgot-password` if
anything there is unfamiliar.
<!--#else-->
The accounts already confirmed stay as they are. Review them.
<!--#endif-->

<!--#endif-->
## What the report compares

- **Files bootstrap or a framework's CLI writes are not compared.** The migrations, and wherever
  this project has them, an OpenAPI reference, the clients written from it, a web lockfile and the
  files a scaffold creates from its descriptor, exist in no raw generation. The report lists
  them apart, with the command that writes them. A file bootstrap edits, such as `.config/dotnet-tools.json`,
  is never offered to take as is.
- **What is not a difference.** Line endings and a leading byte order mark, which
  `.gitattributes` and the editor settle; the order of a C# file's using directives, which bootstrap
  sets; the GUIDs `dotnet new` draws for a solution's entries, read as the entries they name; and
  the ones it draws for the `guids` a template declares, such as each host's `UserSecretsId`: a GUID
  neither package holds is read as drawn, so one the template writes as is still counts.
- **A solution in the other format.** A project generated with an `.sln` reads it under Removed and
  the `.slnx` under Added, since the newer version writes the solution as an `.slnx`
  ([the project file](../reference/project-layout.md#the-project-file)). Take neither as listed: run
  `dotnet sln <Name>.sln migrate`, which writes the `.slnx` from the projects this project's
  solution holds, the scaffolded ones among them, then delete the `.sln`.
- **Parts added since.** The generation takes the hosts under the names it gives them and the first
  web app; every other app, package and host replays its item template, in the order
  `cleanarch.json` records, with the defaults of what the file does not record: an app is replayed
  on its recorded `port`, or on its framework's default when the file records none, and an app
  recorded without one is a file to complete by hand, with the number its
  `src/Web/apps/<App>/compose.yml` gives `WEB_<NAME>_HOST_PORT`, as `ProjectFileTests` asks. Their
  joins are not replayed, so a file a join edits reads under Merge, with a note.
- **Code templates are this project's own.** The files under `code-templates/` lie in neither
  generation, so the report counts them with the project's own files and compares none: the
  templates they were copied from come with the tool, which step 8 updates, and the generators
  warn about a copy whose template changed.
- **Nothing from a package runs.** A version whose templates declare a post-action beyond printing
  instructions is refused, and so is a value `cleanarch.json` records that the newer version no
  longer offers: both leave the comparison to you.

A project without `cleanarch.json` has no record to regenerate from: generate a project from the
newer version under the same name and options in a folder of its own, and compare by hand.

## Check

`dotnet cleanarch verify` passes, and `dotnet cleanarch upgrade-report` says no
stable version newer than the one `cleanarch.json` records still generates this project's .NET.

## Undo

Nothing to undo: the report writes nothing in the project. What you took from it, git takes back.
