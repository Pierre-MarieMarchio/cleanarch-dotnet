---
type: feature
title: Files
description: How this project stores the files its users upload, checks them before anyone reads them, and serves them back.
---

# Files

How this project stores the files its users upload, checks them before anyone reads them, and
serves them back.

## What you get

A signed-in caller registers a file under a category, deposits its bytes, and reads it back once
the file has been inspected. The bytes live in an S3-compatible bucket or a directory; the rows
that describe them live in the `files` schema. Every file has an owner, and another caller's file
answers `404` exactly as a missing one does. A feature that needs a file stores its `id`.

A file moves through four states, and a client must handle all four:

| `status` | Meaning |
|---|---|
| `pending` | registered, an object key reserved, no bytes yet |
| `deposited` | the bytes arrived and match the declaration; not inspected, not readable |
| `available` | inspected and cleared: the only state whose content can be read |
| `quarantined` | inspected and refused; terminal |

## Categories and visibility

A category, declared under `Files:Categories`, decides everything about a file: the media types
allowed, the largest size, the upload modes, whether the content is scanned and whether its
leading bytes must match the declared type, who may read it, and the quota. A file keeps the
category it was registered under. This project declares two:

| Category | Types | Largest | Visibility |
|---|---|---|---|
| `document` | PDF, CSV, plain text | 50 MiB | `Private` |
| `image` | PNG, JPEG, WebP | 10 MiB | `Authenticated` |

`Private` lets only the owner read the content. `Authenticated` lets any signed-in caller read an
available file's content by its id, the shape of an avatar: the id then works as a capability, so
keep confidential files out of such a category. Metadata, tags and deletion stay the owner's
either way. A file whose category was removed from configuration stays readable by its owner and
is treated as `Private`.

## Uploading: directly or through the API

A category's `UploadModes` allows one way or both.

**Directly on the store** (`Direct`, S3 only), so no byte passes through the API:

1. `POST /api/v1/files` with the metadata: `category`, `name`, `declaredMediaType`,
   `sizeInBytes` and `checksum` (SHA-256 in hexadecimal). The answer carries the file's `id` and an
   upload grant: a signed `url`, its `method`, the `requiredHeaders` to send back unchanged, and
   `expiresAt`, `Files:UploadWindow` (30 minutes) after the request. Send an `Idempotency-Key`: a
   retry without one creates a second file.
2. Send the bytes to the grant's URL. The signature covers the type, the length and the digest, so
   the store refuses any other content.
3. `POST /api/v1/files/{fileId}/confirm`. The API asks the store what it holds and moves the file
   to `deposited` only if that matches the declaration.

**Through the API** (`Api`): one `multipart/form-data` request to `POST /api/v1/files/uploads`
with `category`, exactly one part named `file` and an optional `name`, up to `Files:ApiUploadMaxBytes` (10 MiB
by default). The API computes the digest, registers, stores and confirms, and answers `201` with
the file `deposited`. A request with no part named `file`, or with two, answers `400` on the field
`file`; a file part sent under another name is ignored, so it counts as none. This route is not
idempotent: a retried upload creates a second file.

A name is a label, never a path: separators, control and format characters (such as the
right-to-left override that disguises an extension, or the tag characters beyond the basic plane),
lone surrogates and reserved device names are refused, and so is a name that starts with a space
or ends with a space or a dot. The object key is generated apart from it. Names, keys and media
types are refused on the character, never sanitised: a sanitised value is one the caller still
chose, rewritten by a rule they can study. These rules guard what comes in, not what is stored: a
file registered before a rule tightened still loads under its name and with its tags, even more than
today's cap of `StoredFile.MaxTags`, which a change of its tags still enforces.

## Downloading

`GET /api/v1/files/{fileId}/content` answers `302` to a signed URL that lasts `Files:DownloadWindow`
(5 minutes), so an `<img>` or `curl -L` follows it with no client code. That URL is a bearer
right: the response is
`Cache-Control: no-store`, and the URL must not be logged or shared. With the `FileSystem` store
the same request answers `200` with the bytes as an attachment. Content without a verdict yet is
`409` `storedFile.notAvailable`; refused content is `409` `storedFile.quarantined`.

## Storage

| `Files:Storage:Provider` | Direct uploads | Download | For |
|---|---|---|---|
| `S3` (default) | signed grants | `302` to a signed URL | AWS S3, SeaweedFS, another store that meets the condition below |
| `FileSystem` | refused (`409` `storedFile.directUploadUnavailable`) | `200`, streamed by the API | one host, a mounted disk |

An S3-compatible store serves this module only if it checks the `x-amz-checksum-sha256` a presigned
PUT carries against the bytes, and returns that checksum on a HEAD that asks for it; otherwise
confirmation cannot read the store's digest and refuses every upload. AWS S3 defines that behaviour,
and SeaweedFS is tested on it (`SignedGrantTests`, `StoredObjectTests`). Another store, MinIO or R2
among them, is compatible once those two suites pass against it.

A provider registers itself in one method beside its adapters, `AddS3FileStore` or
`AddFileSystemFileStore` in `src/Infrastructure/AT.Infrastructure.Storage/Features/Files/Adapters/Providers/`,
and `StorageModule` maps `Files:Storage:Provider` to it; another name stops the app at startup. Each
method also registers what its store can do: a store that cannot sign makes the app refuse to start
on a category that allows only direct uploads, whatever the store's name
(`FilesCategoriesValidatorTests`).

Locally, Compose runs SeaweedFS as `objectstore`, reached by the API at `objectstore:9000` and by a
browser at `localhost:9000`; `Files:Storage:S3:PublicEndpoint` is the name signed into every URL.
The bucket, or the root directory, belongs to this feature alone: the orphan sweep deletes
whatever no row references. Leave the S3 key pair empty in production so the SDK resolves an
instance role, and never allow anonymous reads on the bucket.

An object key is `t0/<yyyyMM>/<128 random bits in hex>`, minted once and stored on the row, never a
formula over the file's id, which is ordered and guessable. The month slice keeps the orphan sweep's
walk ordered, and `t0` is a reserved partition. An upload carries its declared SHA-256 and length,
and the store keeps the whole object or nothing; the file-system store hashes as it writes and
publishes only a match. A grant is a narrow bearer right: signed for the host the client uses
(`Files:Storage:S3:PublicEndpoint`), for exactly the declared bytes, with every header signed, and
for no longer than `Files:Storage:S3:MaxGrantLifetime`; the app refuses to start when either window
exceeds it, since every grant would be cut short of what the window promises
(`FilesGrantWindowsValidatorTests`). Files served through the API itself, or a
tenant partition in place of `t0`, would reopen these choices. `ObjectKeyTests`,
`SignedGrantTests` and `PublicEndpointTests` hold them, and `StoredFileMapperObjectKeyTests` keeps
the key from being altered between the row and the aggregate.

## Inspection and scanning

A deposited file becomes readable only after the inspection pass. It refuses, by quarantine:
markup in any category, whatever was declared, since nothing here sanitises it; leading bytes that
disagree with the declared type, or a declared type with no signature to check, when the category
verifies signatures; and content a `clamd` daemon flags, when the category scans. Scanning is off
by default (`Files:Scanning:Enabled`), and a category may scan only once it is on. The daemon reads
at most `Files:Scanning:MaxScannableBytes` (25 MiB), and a larger file cannot be inspected, so is
quarantined: a category that scans must not accept more, and the app refuses to start when its
`MaxSizeInBytes` exceeds that ceiling, naming both keys. The shipped `document` category takes
50 MiB: scanning it means raising the ceiling, with the daemon's `StreamMaxLength`, or lowering the
category's size. A file whose category left the configuration is scanned and verified all the same;
with scanning off, nothing vouches for it and it is quarantined. A scanner that cannot be reached
leaves the file `deposited` and retries later: no verdict is never a pass, and an answer the scanner
sends that cannot be parsed is no verdict either. A deposited file with nothing under its key, its
deposit confirmed against bytes that have since gone, is quarantined on its first pass, with an
error log naming the key; its row stays for the investigation. Nothing under its key means S3
answers `NoSuchKey`, or the file is absent under a `RootPath` that exists; a bucket the store does
not know or a root that is not mounted is no verdict, so the file waits, and a deletion there fails
rather than passing for done (`UnmountedRootInspectionTests`, `FileSystemFileContentStoreTests`,
`StoredObjectTests`). Like any quarantined file, it counts against the owner's quota, a file and its
size, until the owner deletes it. The refusal does not say which check tripped; the log does. The
verdict is taken once, at inspection: a file already available stays so when these rules tighten.

The type comes from the file's leading bytes, never from its extension or the declared type, which
the caller controls. `StoredFileContentPolicy` decides from a table of signatures: a signature is
one or more runs of bytes, each at its offset, that must all match, and a type may have several.
WebP is `RIFF` at offset 0 with `WEBP` at offset 8; GIF is `GIF87a` or `GIF89a`; BMP is `BM` with
four zero bytes at offset 6, so a CSV that starts with `BM` is not taken for a bitmap. A `text/*`
type has no signature and is exempt, whichever a category lists; markup in it is refused all the
same. When the category verifies signatures, any other declared type the table does not know is
quarantined, and the categories' validator refuses it at start, naming it: add its signature to the
table, or set `VerifySignature` to `false` for that category. A project that must accept XML or SVG
changes the tests that refuse markup, and owes a sanitiser first. A refused file keeps its bytes for
an investigation: deleting it is the one path that reclaims them, so the orphan sweep can trust that
a key no row names is garbage. Turning scanning on is a deployment's duty.
`StoredFileNameTests`, `StoredFileContentPolicyTests`, `FilesOptionsValidatorTests`,
`FilesCategoriesValidatorTests` and `ClamAvScannerTests` hold these rules.

The inspection interval (`Jobs:Files:InspectDepositedFilesInterval`, one minute) is a latency
users feel: `availableAt` stays `null` until then. A pass decides at most
`Jobs:Files:InspectDepositedFilesBatchSize` files (20, up to 500), so the two together set the
throughput: 600 uploads take 30 minutes to become readable at the defaults. For a category that
does not scan, the pass reads only the leading bytes the signature table needs, by a ranged `GET`
on S3 and a bounded read on disk; the whole object is read only to stream it to the daemon. The
pass takes the files longest due first, those never inspected and those whose backoff has run out
alike, in two reads of one index on the deposited files. `BackgroundPassStorageTests` holds that
order, `InspectDepositedFilesTests` the head read.

## Quotas

Each category bounds, per owner, the files kept (1 000), the bytes held (10 GiB) and the uploads
waiting for their bytes (20); going over any is `409` `storedFile.quotaExceeded`. A file counts as
kept from its deposit on, `deposited`, `available` and `quarantined` alike, so a quarantined file
frees its place only when it is deleted. In `Strict` mode,
the default, the check and the insert run under a lock on (owner, category); a registration that waits
more than 10 seconds for it is `409` `storedFile.quotaBusy`.
<!--#if (postgreSql)-->
The lock is a PostgreSQL advisory lock held by the registration's transaction, so the bound holds
across every instance.
<!--#endif-->
<!--#if (sqlServer)-->
The lock is a SQL Server application lock held by the registration's transaction, so the bound
holds across every instance.
<!--#endif-->
<!--#if (sqlite)-->
The lock is held in the process, so the bound holds inside the one instance this project runs.
<!--#endif-->
 `Indicative` takes no lock, and N concurrent registrations may
overshoot by N − 1 files.

## Background passes

Three passes run in the jobs process ([Background jobs](background-jobs.md)), each under the leader
lease, each with its own interval and switch under `Jobs:Files`:

| Pass | Does | On failure |
|---|---|---|
| Inspection | moves `deposited` files to `available` or `quarantined` | commits each file alone; a file without a verdict, because the store or the scanner cannot be reached, waits one minute, doubling up to one hour (`RetryBackoff`), behind those that waited longer; a file whose bytes are gone is quarantined at once |
| Abandoned registrations | removes `pending` rows whose bytes never came | idempotent: the next pass selects the same rows |
| Orphaned content | deletes objects no row references, walking up to 250 000 keys per pass from a saved checkpoint | every object present when a walk starts is visited within a bounded number of passes, across restarts |

Deleting a file removes its row at once and its bytes on the event that follows; the orphan sweep
is the guarantee behind that event, so never switch it off. Deleting an account raises that event
for each of its files too, marked `OwnerDeleted`, and reclaims their bytes in one call once the rows
are gone: S3 sends one `DeleteObjects` per 1,000 keys, every one of them even when an earlier one is
refused (`S3FileContentStoreTests`, `DeleteStoredFilesOnAccountDeletedConsumerTests`). A failure is
logged and left to the orphan sweep. Switching inspection off stops the feature: nothing becomes
readable.

## Configure

| Section | What it sets |
|---|---|
| [`Files`](../reference/configuration.md#files) | the categories and the API upload ceiling |
| [`Files:Storage`](../reference/configuration.md#filesstorage) | the provider |
| [`Files:Storage:S3`](../reference/configuration.md#filesstorages3) | bucket, endpoints, credentials, grant lifetime |
| [`Files:Storage:FileSystem`](../reference/configuration.md#filesstoragefilesystem) | the root directory |
| [`Files:Scanning`](../reference/configuration.md#filesscanning) | the `clamd` daemon |
| [`Jobs:Files`](../reference/configuration.md#jobsfiles) | the three passes |

## Tests

<!--#if (api)-->
The domain and use-case rules are unit-tested under `Features/Files` in each test project. The
integration suite runs against the project's database and SeaweedFS: the API flows, ownership, quotas under
concurrency and the passes in `tests/Integration/AT.Api.IntegrationTests/Files/`, and the
store itself (signed grants, the public endpoint, the inventory) in
`tests/Integration/AT.Api.IntegrationTests/Storage/`.
<!--#endif-->
<!--#if (!api)-->
The domain and use-case rules are unit-tested under `Features/Files` in each test project.
<!--#endif-->

## Decisions

- [0002 Events after commit, without an outbox](../decisions/0002-events-after-commit-without-an-outbox.md): why every pass states its guarantee.
