---
type: feature
title: Email
description: How this project sends mail, and how it picks the language a mail is written in.
---

# Email

How this project sends mail, and how it picks the language a mail is written in.

## Sending

Every mail goes through one port, `IEmailSender`
(`src/Application/AT.Application.Core/Common/Ports/IEmailSender.cs`), and one adapter
chosen by `Email:Transport` at start-up:

| `Email:Transport` | Adapter | Settings it reads |
|---|---|---|
| `Smtp` (default) | MailKit over SMTP | `Email:Smtp`: host, port, security, credentials |
| `Postmark` | Postmark's HTTP API | `Email:Postmark`: server token, stream |
| `None` | none | nothing |

Pick `Postmark` where the host blocks outbound SMTP, as most do. `Email:FromAddress` and
`Email:FromName` apply to both transports that send. `None` is for a host that sends no mail:
start-up asks for neither a relay nor a sender, and the first mail anything sends throws, naming
`Email:Transport` (`NoTransportEmailSenderTests`); `EmailTransportTests` refuses it in a host's
`appsettings.json` while a type that takes an `IEmailSender` or an `IBackgroundEmailSender` ships.
Each transport is one entry of `EmailTransports`
(`src/Infrastructure/AT.Infrastructure.Email/Common/Options/EmailTransports.cs`), which registers its
adapter and its settings: a new transport is a new entry, and an unknown name stops start-up with
one message naming the transports there are (`EmailModuleTests`). SMTP refuses, against any host
other than loopback, a mode that could send in clear, unless `Email:Smtp:AllowInsecureTransport`
says so explicitly, which only Development accepts. Each SMTP operation (connecting,
authenticating, sending) gets ten seconds, not MailKit's default two minutes, so a stalled relay
fails the send instead of holding whoever waits for it; `MailKitEmailSenderTests` holds the bound.
<!--#if (sendsEmail)-->

This project sends mail, so every host's `appsettings.json` sets `Email:Transport` to `Smtp`, and
Compose runs Mailpit to catch it.
<!--#endif-->
<!--#if (!sendsEmail)-->

This project sends no mail yet, so every host's `appsettings.json` sets `Email:Transport` to
`None`, and Compose runs no Mailpit.
<!--#endif-->

The SMTP sender keeps one connection for the scope it lives in: it connects on the first mail,
reuses the connection for the next ones and says `QUIT` when the scope ends, so whatever sends
several mails in one scope pays for one connection. Closing never fails the scope: MailKit drops a
connection whose relay no longer answers `QUIT`, and the sender closes as well from a scope
disposed synchronously, which refuses a service that is only `IAsyncDisposable`.
<!--#if (reminders)-->
A reminders pass runs in one scope, so it opens one connection however many reminders fall due.
<!--#endif-->
<!--#if (localAuth)-->
Each batch the account-mail queue drains shares one scope too, and one connection.
<!--#endif-->

A relay may close an idle connection. Before reusing one, the sender asks with `NOOP` and
reconnects once if the relay has gone; the mail is not yet written, so it cannot leave twice. A
reconnection that fails, like any failed send, fails as it would on a fresh connection, and the next
mail starts on a new one. `MailKitEmailSenderTests` holds each of these against a relay double.

There is one transport and no fallback, and a failed send is not retried: sending is a `POST`, and
the outbound policy retries safe verbs only.
<!--#if (localAuth)-->

## Account mails leave after the answer

`register`, `register/resend` and `forgot-password` mail only some addresses, so a mail sent
during the request would make the answer slower for an address that has an account. Their
handler writes the mail in the request, in the request's language, `register/resend` in that of
the `register` it resends, whatever the resend asks for, and hands it to
`IBackgroundEmailSender`
(`src/Application/AT.Application.Core/Common/Ports/IBackgroundEmailSender.cs`); the answer leaves
at once, and `EmailDelivery` sends the mail through `IEmailSender` from a background scope.
`AccountMailDeliveryTests` holds both: the answer comes while the relay still holds the mail, and
a resent mail is in the language its registration asked for, not in the background's.

The queue is in memory and holds 1,000 mails. A full queue drops the new mail and logs a warning
rather than make the request wait, which would bring the timing back
(`BackgroundEmailSenderTests`). When the host stops, the queue closes and drains within the host's
shutdown timeout; what is still queued when that timeout elapses, the mail the relay holds
included, is lost and counted in a warning, and what is queued when the process crashes is lost.
A mail that fails while the host runs, a send cancelled by its own timeout included, is logged and
the next one still leaves (`EmailDeliveryTests`). There is no outbox: a caller who missed an
account mail asks for it again with `register/resend` or `forgot-password`, and registration
answers the same whether or not the mail left.

Every host that composes local accounts (the API, and the portal, the MCP server and the worker
where they exist) registers the queue and drains its own: a mail queued in one process cannot leave
from another. The drain is no job. It lives under `Common/Email`, not a `Jobs` folder, so it stays
in its host when the jobs move to the worker, and it takes no lease, since no other process holds
the mails it sends. The host tests that keep jobs out of the portal and the MCP server count the
hosted services under a `Jobs` folder, which leaves it out.
<!--#endif-->

## Templates and languages

A mail is one HTML template per language, `<Mail>EmailTemplate.<tag>.html`, embedded in the
module that sends it. Its subject is the template's `<title>`, so a subject and its body are
always in the same language. English and French ship, and English is required for every mail.

A placeholder is written `{{Key}}`, in the body or in the `<title>`. `EmailTemplate`
(`src/Infrastructure/AT.Infrastructure.Core/Common/Templating/EmailTemplate.cs`) fills them in one
pass: each value is read once, HTML-encoded in the body, kept on one line in the subject, and never
read again, so a value that looks like a placeholder stays as typed. A placeholder given no value,
a misspelled one among them, stops the render with an exception naming the mail and the key rather
than send `{{Key}}`. The same render derives the text part from the filled HTML: the words without
the markup, each link as `text (url)`. A mail travels as one `EmailMessage` that holds both parts,
and every transport sends both, for a reader without HTML and for the spam filters that mark down
a mail with no text part. `EmailTemplateTests` holds the rendering, and each transport's tests the
two parts.

| The language comes from | |
|---|---|
| <!--#if (api)--> |
| A request to the API | its `Accept-Language`: the well-formed tag with the highest `q` |
| A request to the API naming none | `Localization:DefaultCulture` |
| <!--#endif--> |
| <!--#if (reminders)--> |
| A reminder, from the reminder job | the language its owner's account keeps, that of its latest request |
| Another mail from a background job, in any host | `Localization:DefaultCulture` |
| <!--#endif--> |
| <!--#if (!reminders)--> |
| A background job, in any host | `Localization:DefaultCulture`, always |
| <!--#endif--> |
| A language with no template | its parent (`fr-CA` reaches `fr`), then English |

<!--#if (sqlServer)-->
A mail asks `ICurrentLanguage` for its language, a BCP-47 tag rather than a `CultureInfo`: this
code is analysed as invariant and runs with ICU only because SqlClient needs it, and no host sets a
culture from the tag, so the tag chooses the text and nothing else.
<!--#else-->
A mail asks `ICurrentLanguage` for its language, a BCP-47 tag rather than a `CultureInfo`: this
project builds with invariant globalization, so the tag chooses the text and nothing else.
<!--#endif-->
Outside a request, every host answers with `Localization:DefaultCulture`.
<!--#if (reminders)-->
A reminder asks it only when its owner's account keeps no language, as
[reminders](reminders.md#the-pass-that-sends-them) says.
<!--#endif-->
<!--#if (api)-->
The API answers from the request's header while it serves one, as
[the request pipeline](../architecture/request-pipeline.md#language-of-the-answer) says.
<!--#endif-->

Adding a language is adding one template per mail, in the folders below; there is no list to
update. An embedded `*.fr.html` needs `WithCulture="false"` in its `.csproj`, already set for these
folders, or MSBuild compiles it into a satellite assembly.
<!--#if (localAuth || reminders)-->
`EmailTemplateCoverageTests` refuses a language that one mail has and another lacks, two
languages of one mail sharing a subject, and markup a mail client would drop: a row or a cell no
`<table>` holds, or a tag left open. It finds the mails by walking `src` for
`*EmailTemplate.*.html`, so a new mail or a new folder of mails is checked with no list to update.
<!--#endif-->

## The mails
<!--#if (localAuth)-->

| Mail | Sent when | Template folder |
|---|---|---|
| `RegistrationCode` | an address no account holds registers, or asks for a fresh code | `src/Infrastructure/AT.Infrastructure.Auth/Features/Accounts/Resources/Templates/` |
| `AlreadyRegistered` | an address an account holds registers, is named by an address change, or is taken once its code was mailed | same |
| `PasswordReset` | `forgot-password` names an account | same |
| `EmailChange` | `change-email` names a free address | same |
| `AddressChanged` | an address change is confirmed, to the previous address | same |
<!--#endif-->
<!--#if (reminders)-->

| Mail | Sent when | Template folder |
|---|---|---|
| `Reminder` | a reminder falls due, from the reminder job | `src/Infrastructure/AT.Infrastructure.Email/Features/Reminders/` |
<!--#endif-->
<!--#if (externalAuth)-->

The identity provider writes its own account mails.
<!--#endif-->
<!--#if (!sendsEmail)-->

No mail ships with this project yet: a feature that sends one embeds its templates, calls
`IEmailSender`, and sets `Email:Transport` in each host to a transport that sends, with its
settings.
<!--#endif-->
<!--#if (sendsEmail)-->

## Mailpit locally

Compose runs Mailpit as `mailpit`: every mail the API sends lands at <http://localhost:8025>,
none leaves the machine. The API reaches it at `mailpit:1025` with `Email:Smtp:Security` = `None`
and `Email:Smtp:AllowInsecureTransport` = `true`; on the host, `appsettings.Development.json` points at
`localhost:1025`, where loopback needs no opt-in.
<!--#endif-->

## Configure

| Section | What it sets |
|---|---|
| [`Email`](../reference/configuration.md#email) | the transport and the sender |
| [`Email:Smtp`](../reference/configuration.md#emailsmtp) | the SMTP server |
| [`Email:Postmark`](../reference/configuration.md#emailpostmark) | the Postmark token, base URL and stream |
| [`Localization`](../reference/configuration.md#localization) | the default language |
