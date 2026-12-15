---
type: feature
title: Web front end
description: How the web apps run beside the API, call it, and sign their users in.
---

# Web front end

How web apps run beside the API in this project, call it, and sign their users in.

## What you get

`src/Web` is one pnpm workspace with one lockfile. Node comes from `src/Web/.node-version`, pnpm
from the `packageManager` field of `src/Web/package.json`, which Corepack reads; run pnpm from
`src/Web`. Nothing in the .NET build needs Node. Each app's image runs the same Node.js version, and
a new major is done by hand, as [supply chain](../guides/build-and-ci.md#supply-chain) says.

| Path | What it is |
|---|---|
| `src/Web/apps/<Name>` | one app: its sources, `Dockerfile`, `nginx.conf`, `compose.yml` and `README.md` |
| `src/Web/packages/api-client` | the TypeScript client generated from the API's OpenAPI document |
| `src/Web/packages/tsconfig`, `src/Web/packages/eslint-config` | the shared compiler and lint settings |
| `src/Web/packages/browser-smoke` | the Playwright smoke that drives every app in Chromium against the stack |

Each app is its own deployable. Its development server, and in Compose its nginx container or, for
an app rendered on the server, its Node server, relays `/api/` and `/health` to the API, so the
browser talks to one origin per app and the API keeps CORS closed ([running it](#running-it)).

<!--#if (webNodeFramework)-->
## Creating the app

The app is written by its framework's official CLI, at a version pinned in the app's folder:
`create-vite` with its `react-ts`, `vue-ts` or `svelte-ts` template for `vite-react`, `vite-vue`
and `vite-svelte`; `create-react-router` for
`react-router`; the Angular CLI's `ng new` for `angular`. `bootstrap` runs that
step once, as does `dotnet cleanarch add web-app`, and needs the network to fetch the CLI.
It writes the CLI's starter, lays the wiring over it (the `/api` relay, the package name, the
`api-client` dependency, the scripts the workspace runs), moves an `@types/node` the CLI declares to
the major of `src/Web/.node-version`, pins every dependency to the version installed, then runs
`pnpm install` and `pnpm api`.

The CLI runs with its input closed, from the scratch folder it writes into. A CLI that asks a
question therefore makes `add web-app` fail, leaving the app's folder unchanged, instead of waiting
for an answer: the descriptor in the app's folder gives the CLI every answer in its arguments.

Commit the app with the lockfile. From then on the app is this project's own: `add web-app` leaves
it alone, and the pages are yours to write.
<!--#endif-->
<!--#if (webServerRendering && webAngular)-->

The app is rendered on the server (`--web-rendering ssr`): the Angular CLI writes it with
`ng new --ssr`, and the wiring adds its server's relay, headers and nonce, described under
[images and headers](#images-and-headers).
<!--#endif-->
<!--#if (webServerRendering && webReactRouter)-->

The app is rendered on the server (`--web-rendering ssr`): `create-react-router` writes it from its
`node-custom-server` template, React Router behind an Express server of its own, and the wiring
adds that server's relay, headers and nonce, described under [images and headers](#images-and-headers).
<!--#endif-->
<!--#if (webBlazorWasm)-->
## Creating the app

The app is a Blazor WebAssembly project written by `dotnet new blazorwasm`, from the template package
and version its folder's descriptor pins, in a template hive of its own. `bootstrap` runs that step
once, as does `dotnet cleanarch add web-app`, and needs the network to fetch the package. It
keeps the template's pages, layout and `wwwroot`, beside the project file and the `Program.cs` this
project owns, and adds the project to the solution: it builds, formats and is tested with the rest,
under the same analyzers and central package versions. The template's `Weather.razor` declares its
`WeatherForecast` class public, which Sonar's S3260 leaves alone; the step seals it where a template
writes it private and open, as [the portal's](presentation.md) is, and stops with the folder unchanged
when the page declares that class in none of these forms.

It calls the API through the .NET client of `src/Presentation/AT.Presentation.Client`, generated from the same document
([the .NET client](../architecture/layers-and-projects.md#the-net-client)), at the page's own address, so
the `/api` relay of its server keeps the API on the same origin.
<!--#if (localAuth)-->
The client asks for the refresh token in the API's `HttpOnly` cookie
([Authentication](authentication.md#browsers-the-refresh-token-cookie)) and keeps the access token in
memory.
<!--#endif-->

Commit the app. From then on it is this project's own: `add web-app` leaves it alone, and the pages
are yours to write. `dotnet watch` serves the pages without the relay; a page that calls the API runs
through the stack.
<!--#endif-->
<!--#if (webPlaceholder)-->
## Creating the app

The app is a static page in `public/`, served by nginx: replace those files with the build output
of the front end this project grows into.
<!--#endif-->

## Running it

With the API running on the host (`dotnet cleanarch run`), from `src/Web`:

```bash
pnpm --filter <app> dev
```

`<app>` is the folder's kebab name. The development server relays to `API_UPSTREAM`, by default
the API on the host. Under Compose, `docker compose up --build --wait` serves each app's build
through nginx, or an app rendered on the server through its own Node server, on `127.0.0.1`, on the port its `WEB_<NAME>_HOST_PORT` sets in `.env`. `pnpm build`,
`pnpm lint` and `pnpm test` in `src/Web` run every app and package; `pnpm test` runs them one after
another, since Vitest keeps one module cache for the whole workspace and two runs clear it under
each other once the installed lockfile changes.

The API never serves an app, and no app of this workspace needs an entry in `Cors:AllowedOrigins`,
which allows no origin by default. The relay keeps the browser on one origin per app: the client
calls relative paths, an app's cookies and Content-Security-Policy concern its origin alone, and
each app deploys, scales and rolls back apart from the API, though a contract change still releases
both together. An API that served the built apps would carry every app's build in its image,
redeploy for a change to a page, give the apps its own security headers and leave a server-rendered
app nowhere to run. Apps on origins of their own would list each origin in the API's settings,
preflight every call that sends a header, and need CORS to allow credentials for a cookie to cross.
One gateway in front of every app and the API is one more service every project runs, whose routes
follow each app added; a deployment can still put one in front of the relays. The relay is one more
hop per call, whose timeouts and body limits the app keeps in step with the API's.
`WebAppTests.AWebApp_ServesItsPageAndRelaysApiToTheApi` holds the relay of every app in the stack.

A client that is not a web app of this workspace, a desktop or mobile app, a script or a site
another team serves, calls the API on the API's own origin. A browser app on another origin needs
its origin in `Cors:AllowedOrigins`, and gets no cookie-based session from the API.

## Driving the apps in a browser

`src/Web/packages/browser-smoke` opens each app `cleanarch.json` records in Chromium, at the port
`WEB_<APP>_HOST_PORT` gives it, and fails when the page does not load, when the browser reports a
Content-Security-Policy violation, a console error or an uncaught exception, or when a call from the
page through `/api/` does not reach the API. An app added later is driven without an edit. It needs
the Compose stack and Chromium, so it is not part of `pnpm test`: `dotnet cleanarch end-to-end`
runs it after the end-to-end suite, and [testing](../guides/testing.md) says how to install the browser.

## Calling the API

The client is `openapi-fetch` over the types generated from the API's own document, so a route, a
body or a response that does not exist fails the type check.

<!--#if (notes)-->
```ts
import { ApiError, createApiClient, unwrap } from '@app-template/api-client';

const api = createApiClient();

try {
  const note = await unwrap(api.POST('/api/v1/notes', { body: { title, body } }));
} catch (error) {
  if (error instanceof ApiError && error.code === 'request.validationFailed') {
    showErrors(error.fieldErrors);
  }
}
```
<!--#endif-->
<!--#if (!notes)-->
```ts
import { ApiError, createApiClient, unwrap } from '@app-template/api-client';

const api = createApiClient();

try {
  const created = await unwrap(api.POST('/api/v1/<resource>', { body }));
} catch (error) {
  if (error instanceof ApiError && error.code === 'request.validationFailed') {
    showErrors(error.fieldErrors);
  }
}
```
<!--#endif-->

`unwrap` returns the body or throws an `ApiError` carrying the problem document's `code` and field
`errors`; an answer that is no problem document becomes `response.unreadable`.
The generated schema types a problem's `code` as a required string; `unwrap` still checks the body at run
time, because an answer from a proxy or a crash is not a problem document.

After any change to the API's contract, run `pnpm api` in `src/Web`, or `dotnet cleanarch openapi`: it builds the API,
writes its OpenAPI reference and regenerates `src/Web/packages/api-client/src/generated/schema.ts`, which is
committed so an app type-checks without the .NET SDK. `pnpm api --no-build` writes the
reference from the API's last build instead. `add feature`, `add field` and `add use-case` run
`dotnet cleanarch openapi` after theirs, which calls `pnpm api <reference>`.

`openapi-typescript` writes the schema from the API's own document, because types written by hand
drift from what the API returns: a change to the contract is a type error in every app that relied
on the old one, found at build time.
<!--#if (githubCi || gitlabCi)-->
CI regenerates the schema and fails on any difference.
<!--#endif-->
Every framework calls the API through the same wrapper, rather than each solving HTTP, errors and
credentials in its own idiom: credentials enter through an `accessToken` provider and the
`middleware` list, and a caller branches on codes alone. The wrapper is the shape to leave once an
app needs its framework's own HTTP client for something it cannot carry.

## Signing in

<!--#if (localAuth)-->
### Local accounts

A browser keeps the access token in a variable and leaves the refresh token to the `HttpOnly`
cookie the API sets in cookie mode ([Authentication](authentication.md#browsers-the-refresh-token-cookie)).
`createBrowserSession` holds the token; `sessionMiddleware` sends it, asks for cookie mode on the
sign-in, refresh and logout routes, and on a `401` refreshes once and replays the call, except a
`401` that [asks for a new sign-in](../architecture/http-api.md#errors-and-codes), which it hands
back as it came. Call
`refresh()` at start: a reload loses the variable, and the cookie brings the token back.

```ts
import { createApiClient, createBrowserSession, sessionMiddleware, unwrap } from '@app-template/api-client';

export const session = createBrowserSession();
export const api = createApiClient({ middleware: [sessionMiddleware(session)] });

await session.refresh();

const answer = await unwrap(api.POST('/api/v1/auth/login', { body: { email, password } }));

if ('challengeToken' in answer) {
  // ask for the code, then POST /api/v1/auth/login/two-factor with answer.challengeToken
} else {
  session.signedIn(answer.tokens);
}
```

`session.signOut()` ends the session and clears the cookie; `session.onChange` reports when the
signed-in state flips. Concurrent refreshes share one request, since the API treats a second
presentation of a cookie as theft; only a refused refresh signs the page out.

### An app rendered on the server

A server-rendered app keeps both tokens on its server, and the browser holds only the
`__Host-session` cookie its server sets (`HttpOnly`, `Secure`, `SameSite=Lax`).
The page posts the same sign-in routes through the relay, which keeps the tokens the API answers and returns the
answer without them, and calls the API without a token; `serverSessionMiddleware` adds the
`X-CSRF: 1` header the server requires on every call that changes state, and answers `403`
`session.csrfHeaderRequired` without:

```ts
import { createApiClient, serverSessionMiddleware, unwrap } from '@app-template/api-client';

export const api = createApiClient({ middleware: [serverSessionMiddleware()] });

const answer = await unwrap(api.POST('/api/v1/auth/login', { body: { email, password } }));

if (answer.status === 'twoFactorRequired') {
  // ask for the code, then POST /api/v1/auth/login/two-factor with answer.challengeToken
}

await api.POST('/api/v1/auth/logout');
```

The server reads a sign-in body of 64 KiB at most, the default of the API's
`RequestLimits:MaxRequestBodyBytes`, and answers `413` `request.tooLarge` past it without calling
the API. It refreshes the access token before it expires, once for all the requests of a session,
and a refused refresh ends the session. A page rendered on the server reads the session's token
from the context its server hands the framework with each request, Angular's request context or
React Router's load context: `accessToken()`, beside `apiUpstream`, the API's address for a call
made from the server.

The tokens stay on the server because a page request carries neither a token held in a browser
variable nor the refresh-token cookie scoped to `/api/v1/auth`, and the server needs the page's data
before any script runs; rendering for an anonymous caller instead would render every signed-in page
signed out. The tokens live in the server's memory rather than in an encrypted cookie, since two
requests of one page would each rotate the refresh token and the API would read the second as a
replay that ends every session of the account. The cookie is `SameSite=Lax`, not `Strict`, so a
person following a link from another site sees the first page signed in; the `X-CSRF` header guards
every request that changes state.

The server runs as one instance and keeps its sessions in its memory, so a restart signs everyone
out. `serverSessions(apiUpstream, { store })` keeps them in another store instead, which outlives a
restart; this project ships none, since a shared store is one more service every project would run
before one needs it. A `SessionStore` keeps strings under keys: `open(id, value, expiresAt)` writes
one, replacing it, `find(id)` reads it and `end(id)` removes it and returns it. The store forgets
each key at its `expiresAt`, in milliseconds since the epoch, since the server ends no session a
browser abandons. Several instances would need such a store and each browser kept on one
instance: the server refreshes a session once per instance, and two instances refreshing it at once
would rotate its refresh token twice, which the API reads as a replay.
<!--#endif-->
<!--#if (externalAuth)-->
### External provider

A single-page app signs in with a maintained OpenID Connect library running the Authorization Code
flow with PKCE, keeps its tokens in memory, and hands the current access token to the client, which
sends it on every call:

```ts
import { createApiClient } from '@app-template/api-client';

export const api = createApiClient({ accessToken: () => currentAccessToken() });
```

It adds the provider's origin to `connect-src` in its `nginx.conf`; `createBrowserSession` serves
local accounts only.
<!--#if (webBlazorWasm)-->

The WebAssembly app does this already, through Microsoft's authentication library for Blazor and the
.NET client: its `README.md` gives the client to register at the provider and the `SignIn` section of
its `wwwroot/appsettings.json`, which [the configuration reference](../reference/configuration.md)
lists too.
<!--#endif-->

### An app rendered on the server

A server-rendered app signs people in itself: its server is the OpenID Connect client, runs the
authorization code flow with PKCE at the provider, and keeps the provider's tokens in its own
memory; the browser holds only the `__Host-session` cookie its server sets (`HttpOnly`, `Secure`,
`SameSite=Lax`).
The page navigates to the server's routes and calls the API without a token, the server adding it;
`serverSessionMiddleware` adds the `X-CSRF: 1` header the server requires on every call that
changes state, and answers `403` `session.csrfHeaderRequired` without:

```ts
import { createApiClient, serverSessionMiddleware } from '@app-template/api-client';

export const api = createApiClient({ middleware: [serverSessionMiddleware()] });

location.assign(`/session/sign-in?returnTo=${encodeURIComponent(location.pathname)}`);

const answer = await fetch('/session/sign-out', { method: 'POST', headers: { 'X-CSRF': '1' } });
location.assign(((await answer.json()) as { location: string }).location);
```

`/session/sign-in` sends the browser to the provider with a code challenge, a state and a nonce;
the provider sends it back to `/session/callback`, which opens the session and returns to
`returnTo`, a path of the app's own origin. Sign in by a link or a navigation, not a form: the
policy's `form-action 'self'` refuses a form whose answer redirects to the provider.
`/session/sign-out` forgets the tokens and answers where to send the browser: the provider's
sign-out when its discovery document names one, which ends the provider's session too, or `/`.
The server refreshes the access token before it expires when the provider issued a refresh token,
once for all the requests of a session; without one, the session ends with the access token. Each
call to the provider, its discovery, the code grant and the refresh, gives up after 30 seconds,
`openid-client`'s default, or after the `timeout` given to `providerSessions`. A sign-in the
provider leaves that long unanswered gets `504` `session.providerTimeout`, one it cannot reach
`502` `session.providerUnreachable`, and a refresh that fails keeps the session as it was; each
such failure is logged once, through `onError`. A page rendered on the server reads the session's
token from the context its server hands the framework with each request, Angular's request context
or React Router's load context: `accessToken()`, beside `apiUpstream`.

The app's `README.md` gives the client to register at the provider; its settings are in
[the configuration reference](../reference/configuration.md#a-server-rendered-web-app).

The server runs the flow because a page request carries no token held in the browser, and the
server needs the page's data before any script runs; rendering for an anonymous caller instead
would render every signed-in page signed out. The tokens live in its memory rather than in an
encrypted cookie: a provider's identity and refresh tokens can outgrow what a cookie holds, and two
requests of one page would each refresh, which a provider rotating its refresh tokens reads as a
replay. The flow runs on `openid-client`, a certified relying-party library loaded only by the
server, since the state, the nonce, PKCE and the identity token's checks are where code written by
hand goes wrong. The callback is a redirect, not `response_mode=form_post`, whose cross-site post
`SameSite=Lax` would withhold the sign-in cookie from.

The server runs as one instance and keeps its sessions and the sign-ins in progress in its memory,
so a restart signs everyone out. `providerSessions(apiUpstream, process.env, { store })` keeps both
in another store instead, which outlives a restart; this project ships none, since a shared store is
one more service every project would run before one needs it. A `SessionStore` keeps strings under
keys: `open(id, value, expiresAt)` writes one, replacing it, `find(id)` reads it and `end(id)`
removes it and returns it. The store forgets each key at its `expiresAt`, in milliseconds since the
epoch, since the server ends no session a browser abandons and no sign-in it never finishes. A
given store bounds the sign-ins in progress only by their ten minutes and the rate they start at,
which a rate limit where the server is hosted keeps in check; the default keeps 10,000 at most, in
a store of their own, so that they never push a session out. Several instances would need such a
store and each browser kept on one instance: the server refreshes a session once per instance, and
two instances refreshing it at once would each spend the refresh token, which a provider rotating
its refresh tokens reads as a replay.
<!--#endif-->
<!--#if (publicApi)-->
### No accounts

The API authenticates nobody, so `createApiClient()` with no option calls every route.
<!--#endif-->
<!--#if (localAuth)-->

## The pages the mailed links open

The password-reset and email-change mails link to `/reset-password` and `/confirm-email-change`.
The starter app has neither page, so the links keep naming the API's origin. To move them to an app:

1. Add the two pages, each following the contract in
   [Accounts](accounts.md#the-pages-the-mailed-links-open): read the fragment, drop it, post it.
2. Point `PasswordReset:ResetPasswordUrl` and `EmailChange:ConfirmEmailChangeUrl` at the app: its
   development server's origin in `appsettings.Development.json`, `RESET_PASSWORD_URL` and
   `CONFIRM_EMAIL_CHANGE_URL` in `.env` under Compose, its public origin in a deployment.

The registration mail links nowhere: it carries a code, which the app's registration page asks for
once `register` has answered, and posts with the `registrationId` that answer holds, as the same
contract says. The app's relay forwards each page's `POST /api/...` to the API.
<!--#endif-->
<!--#if (accounts)-->

## A back office

An app generated for the `admin` audience is meant for administrators. The account administration
routes answer `403` to an account without the administrator role, so read the caller's roles
from `GET /api/v1/auth/me` before showing those screens. An admin app needs accounts: a public API
has no administrator to sign in.
<!--#endif-->

## More apps and packages

Add an app at the project root; it gets its own folder, image and Compose service:

```bash
dotnet new cleanarch-webapp -n BackOffice --framework angular --audience admin --scope app-template --port 8082
```

<!--#if (githubHost)-->
`--framework` is `vite-react`, `vite-vue`, `vite-svelte`, `react-router`, `angular` or
`placeholder`; `--scope` is the package scope of
`src/Web/package.json`; `--auth` repeats this project's value. The app's `README.md` lists the lines
it adds outside its folder: an `include:` entry in `docker-compose.yml` and `WEB_<NAME>_HOST_PORT` in
`.env.example`. `dotnet cleanarch add web-app --name BackOffice --framework angular --audience admin`, run once the
folder holds the app and adding `--rendering ssr` for an app rendered on the server, makes them,
leaving those in place already, records the app in `cleanarch.json` with the values it was given and
the port its `compose.yml` holds (`--port` states it, and is refused when it differs), then creates
the app for a framework app. A placeholder needs `pnpm install` instead; commit the app with the
lockfile. CI and Dependabot find apps by folder.
`--rendering ssr` with `--framework angular` or `react-router` renders the app on its own Node
server instead, as [images and headers](#images-and-headers) describes; the other frameworks are
single-page apps only, and `--rendering spa` is the default.
<!--#endif-->
<!--#if (!githubHost)-->
`--framework` is `vite-react`, `vite-vue`, `vite-svelte`, `react-router`, `angular` or
`placeholder`; `--scope` is the package scope of
`src/Web/package.json`; `--auth` repeats this project's value. The app's `README.md` lists the lines
it adds outside its folder: an `include:` entry in `docker-compose.yml` and `WEB_<NAME>_HOST_PORT` in
`.env.example`. `dotnet cleanarch add web-app --name BackOffice --framework angular --audience admin`, run once the
folder holds the app and adding `--rendering ssr` for an app rendered on the server, makes them,
leaving those in place already, records the app in `cleanarch.json` with the values it was given and
the port its `compose.yml` holds (`--port` states it, and is refused when it differs), then creates
the app for a framework app. A placeholder needs `pnpm install` instead; commit the app with the
lockfile.
<!--#if (gitlabCi)-->
CI and Renovate find apps by folder.
<!--#endif-->
<!--#if (gitlabHost && !ci)-->
Renovate finds apps by folder.
<!--#endif-->
`--rendering ssr` with `--framework angular` or `react-router` renders the app on its own Node
server instead, as [images and headers](#images-and-headers) describes; the other frameworks are
single-page apps only, and `--rendering spa` is the default.
<!--#endif-->
<!--#if (externalAuth)-->
Such an app also needs its public origin, `WEB_<NAME>_ORIGIN`, in `.env.example`, and the
provider's client of [an app rendered on the server](#an-app-rendered-on-the-server), lines its
`README.md` lists and `add web-app` makes too.
<!--#endif-->
<!--#if (accounts)-->

`--framework blazor-wasm` adds a Blazor WebAssembly app. It also takes `--project-name <Project>`,
this project's `-n`, and its `--examples`, `--files` and `--agent-files` when they are not the defaults, and
brings the .NET client of the API, or with `--has-client true` uses the one this project holds. Its
`README.md` lists the lines it adds outside its folders, which
`dotnet cleanarch add web-app --name BackOffice --framework blazor-wasm` makes before it records
the app, and before it creates it.
<!--#endif-->

Add a framework-agnostic package, one exported function and its test, the same way:

```bash
dotnet new cleanarch-webpackage -n tokens --scope app-template
```

Record it with `dotnet cleanarch add web-package --name tokens`, run `pnpm install` in `src/Web` and add
`"@app-template/tokens": "workspace:*"` to each app that uses it. Internal packages are private and export their TypeScript sources, which each app's bundler
compiles. An app never imports another app. A package for one framework is the project's to write.
Exporting sources leaves no build order between packages and no stale output: a change shows in
every app's dev server at once, and a package's `build` is a type check. The shared compiler settings
turn on what every framework's CLI turns on, so a package that passes its own build passes inside
any app. A package that has to leave the workspace gets a build step of its own.

Removing an app is deleting its folder, its `include:` line and its port line, then running
`pnpm install`.

<!--#if (githubCi)-->
A project generated without a web app adds its first one with the same command plus
`--workspace`, `--project-name <Project>` and `--scope`, which also creates `src/Web`,
`.github/workflows/web.yml`; the API side is in every project already. `add web-app` then makes the lines `src/Web/README.md` lists for the workspace
before the app's, and records both; create the app as above.
<!--#endif-->
<!--#if (gitlabCi)-->
A project generated without a web app adds its first one with the same command plus
`--workspace`, `--project-name <Project>` and `--scope`, which also creates `src/Web` and
`.gitlab/ci/web.yml`, which `.gitlab-ci.yml` includes once it exists; the API side is in every
project already. `add web-app` then makes the lines `src/Web/README.md` lists for the workspace
before the app's, and records both; create the app as above.
<!--#endif-->
<!--#if (!githubCi && !gitlabCi)-->
A project generated without a web app adds its first one with the same command plus
`--workspace`, `--project-name <Project>` and `--scope`, which also creates `src/Web`; the API side
is in every project already. `add web-app` then makes the lines `src/Web/README.md` lists for the
workspace before the app's, and records both; create the app as above.
<!--#endif-->

## Images and headers

Each app is its own image, built from `src/Web` with the workspace lockfile; a single-page app's is
served by `nginx-unprivileged` (uid 101, port 8080). `API_UPSTREAM` names the API, resolved per
request. Build one alone from the project root:

```bash
docker build -f src/Web/apps/<Name>/Dockerfile src/Web
```

A single-page app's `nginx.conf` sets the page headers on the files it serves: a strict Content-Security-Policy,
`X-Content-Type-Options`, `Referrer-Policy`, `Cross-Origin-Opener-Policy` and `Cache-Control`.
Relayed `/api/` and `/health` answers keep the API's own headers. A file whose name carries a
content hash, the eight base64url characters after a hyphen that Vite and Angular write, is cached
for a year; every other file, `index.html` and an icon such as `apple-touch-icon-180x180.png` among
them, revalidates, and an unknown path falls back to `index.html` for the app's router.
`WebNginxTests` holds the pattern against both shapes and those names.
<!--#if (files)-->
Its `/api/` location accepts bodies up to 31 MiB: the 30 MiB `Files:ApiUploadMaxBytes` allows at
most, plus the 16 KiB of multipart framing the upload endpoint also accepts, rounded up to a whole
MiB. The API answers an upload it refuses with its own problem document, and nginx never answers
with an HTML `413`.
<!--#endif-->
<!--#if (webAngular && !webServerRendering)-->
The Angular app's policy allows inline styles, which Angular inserts at run time, and never inline
scripts.
<!--#endif-->
<!--#if (webBlazorWasm)-->
The WebAssembly app is built by the .NET SDK from the project root, which holds the solution's
props and the .NET client, and its compose file names that root as the build context. Its policy
adds `'wasm-unsafe-eval'`, which WebAssembly needs, and the SHA-256 of the import map the published
page carries inline, which the image build computes from the page it has just published. Every file
under `_framework/` carries its fingerprint in its name and is cached for a year.
<!--#if (externalAuth)-->
The origin of `EXTERNAL_AUTH_AUTHORITY`, which its compose file passes as `SIGN_IN_AUTHORITY`, joins
its `connect-src` and `frame-src` when the container starts, so the page reaches the provider, and
`frame-ancestors 'self'` lets the hidden frame that renews the token land back on the page. The
same image serves `appsettings.json` with that issuer and `EXTERNAL_AUTH_BROWSER_CLIENT_ID`, passed
as `SIGN_IN_CLIENT_ID`, in the `SignIn` keys the file leaves empty, so one image signs in wherever
it is deployed.
<!--#endif-->
<!--#endif-->
<!--#if (webReactRouter && !webServerRendering)-->
The React Router app's page starts the app from inline scripts. Its policy allows each by its
SHA-256 and no other: the image build hashes the inline scripts of the page it has just built and
writes those hashes into `script-src` of the server's configuration, so the policy follows the page
with nothing to edit by hand.
<!--#endif-->

An app rendered on the server (`--web-rendering ssr`, or `--rendering ssr` of `cleanarch-webapp`;
Angular's and React Router's) has no `nginx.conf`: its image runs the built server on Node, as the
unprivileged `node` user on port 8080, and its server, Angular's `server.ts` or React Router's
`server/app.ts`, does what nginx does for the others, through the relay of
`@app-template/api-client/server`. Each page is rendered for its request with a fresh nonce, which
its Content-Security-Policy names in `script-src` and the framework writes on every script it adds:
Angular through `CSP_NONCE`, React Router through `<ServerRouter nonce>`. No other inline script
runs, but for the ones Angular's build writes into the page template, its event-dispatch contract,
which run by the SHA-256 the server computes from that template when it starts. Angular's policy
allows inline styles, which Angular inserts at run time; React Router's takes styles from the
app's origin alone. The page is `Cache-Control: no-store`, and every route renders per request,
since a page prerendered at build cannot carry a response's nonce. The Node server replaces nginx
because each response is written anew and the framework adds inline scripts while it renders, which
no hash computed when the image is built can know; nginx in front of it would make each app two
services for a nonce the Node server writes anyway, and prerendering for nginx renders no request's
data. The server calls the API at `API_UPSTREAM` directly, never through its own relay, a hop that
call never needs. The relay decides on the path with its dot segments resolved and forwards that
path, so `/api/../openapi/v1.json` reaches the app, never an API endpoint outside `/api`. It
gives up on an API silent for five minutes and ten seconds, the API's own `RequestTimeouts:Default`
and a margin, so that the API answers its own timeout first and the relay never cuts a request the
API may still finish, and answers `504` `relay.apiTimeout`; an API it cannot reach is `502`
`relay.apiUnreachable`. It logs each such failure once, on standard error; the `timeout`, in
milliseconds, and `onError` options of `relayToApi`, `serverSessions` and `providerSessions` change
either. The server's build bundles its dependencies, so the image holds the build output alone.
Angular's server answers `400` to a host `NG_ALLOWED_HOSTS` does not list: the image allows
`localhost` and `127.0.0.1`, and a deployment adds the host its users reach, since that list is
Angular's defence against server-side request forgery. The API's rate limits see the browser's
address once `ReverseProxy` names the web server, as for nginx; the local stack's API trusts the
network the web apps relay from ([Behind a proxy](../guides/deployment.md#behind-a-proxy)). The server tests of the
`api-client` package hold the relay and the session, and `WebAppTests` holds, for every web app in
the stack, that an inline script runs only by its hash or by its response's nonce, and that no two
responses share a nonce.
<!--#if (accounts)-->
It runs as one instance; its sessions live in its own memory, so a restart signs everyone out,
unless it is given a `store` ([signing in](#signing-in)).
<!--#endif-->
<!--#if (publicApi)-->
It keeps no session, and runs as one instance.
<!--#endif-->
<!--#if (githubCi)-->

## CI

The web job installs with the frozen lockfile, lints, tests and builds every app and package, runs
`pnpm api` and fails when the generated client differs from the committed one. An image job builds
each app under `src/Web/apps` holding a `Dockerfile` and a `package.json`, and checks that it runs as
a user other than root and exposes only 8080. Details are in
[Build and CI](../guides/build-and-ci.md).
<!--#endif-->
<!--#if (gitlabCi)-->

## CI

The `web` job of `.gitlab/ci/web.yml` installs with the frozen lockfile, audits, lints, tests and
builds every app and package, runs `pnpm api` and fails when the generated client differs from the
committed one. The `web-image` job builds each app under `src/Web/apps` holding a `Dockerfile` and a
`package.json`, or a `.csproj` for a .NET app, one after the other, and checks that it runs as a user
other than root and exposes only 8080. A pnpm app builds with `src/Web` as its context and a .NET app,
such as the Blazor WebAssembly one, with the repository root. The job fails when `src/Web/apps` holds
folders but no such app, and passes without building when it holds none. Details are in
[Build and CI](../guides/build-and-ci.md).
<!--#endif-->
