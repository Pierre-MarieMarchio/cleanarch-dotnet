import { createServer, request, type IncomingHttpHeaders, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import { sentLine } from './raw-http.ts';
import { apiTimeoutCode, apiUnreachableCode, csrfRefusalCode, serverSessions, type ServerSessions, type SessionStore } from '../src/server.ts';

interface Received {
  readonly method: string;
  readonly path: string;
  readonly headers: IncomingHttpHeaders;
  readonly body: string;
}

const minute = 60_000;
const cookiePattern = /^__Host-session=[A-Za-z0-9_-]{43}; Path=\/; HttpOnly; Secure; SameSite=Lax; Max-Age=\d+$/;
const stepUpChallenge = 'Bearer error="insufficient_user_authentication", max_age=300';
const servers: Server[] = [];

let clock: number;
let received: Received[];
let issued: number;
let refusingRefresh: boolean;
let failingRefresh: boolean;

beforeEach(() => {
  clock = Date.parse('2026-10-29T12:00:00Z');
  received = [];
  issued = 0;
  refusingRefresh = false;
  failingRefresh = false;
});

afterEach(async () => {
  await Promise.all(servers.splice(0).map((server) => new Promise((resolve) => server.close(resolve))));
});

async function listen(server: Server): Promise<string> {
  servers.push(server);
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));

  return `http://127.0.0.1:${String((server.address() as AddressInfo).port)}`;
}

function tokens() {
  issued++;

  return {
    accessToken: `access-${String(issued)}`,
    accessTokenExpiresAt: new Date(clock + minute).toISOString(),
    refreshToken: `refresh-${String(issued)}`,
    refreshTokenExpiresAt: new Date(clock + 24 * 60 * minute).toISOString(),
  };
}

function api(): Promise<string> {
  return listen(
    createServer((request, response) => {
      const chunks: Buffer[] = [];

      request.on('data', (chunk: Buffer) => chunks.push(chunk));
      request.on('end', () => {
        const body = Buffer.concat(chunks).toString();
        const path = request.url ?? '/';
        received.push({ method: request.method ?? 'GET', path, headers: request.headers, body });

        const answer = (status: number, value?: unknown) => {
          response.writeHead(status, { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' });
          response.end(value === undefined ? undefined : JSON.stringify(value));
        };

        if (path === '/api/v1/auth/login' && request.method === 'POST') {
          const { password } = JSON.parse(body) as { password: string };
          answer(200, password === 'second-factor' ? { status: 'twoFactorRequired', challengeToken: 'challenge' } : { status: 'authenticated', tokens: tokens() });
        } else if (path === '/api/v1/auth/refresh' && failingRefresh) {
          answer(503, { status: 503, code: 'unavailable' });
        } else if (path === '/api/v1/auth/refresh') {
          setTimeout(() => {
            answer(refusingRefresh ? 401 : 200, refusingRefresh ? { status: 401, code: 'auth.required' } : tokens());
          }, 50);
        } else if (path === '/api/v1/auth/logout') {
          answer(204);
        } else if (path === '/api/v1/auth/delete-account') {
          response.writeHead(401, { 'Content-Type': 'application/problem+json', 'WWW-Authenticate': stepUpChallenge });
          response.end(JSON.stringify({ status: 401, code: 'auth.account.reAuthenticationRequired' }));
        } else {
          answer(200, { authorization: request.headers.authorization ?? null });
        }
      });
    }),
  );
}

async function site(sessions: ServerSessions): Promise<string> {
  return listen(
    createServer((request, response) => {
      sessions.relay(request, response, () => {
        void sessions.accessToken(request, response).then((token) => {
          response.writeHead(200, { 'Content-Type': 'text/plain' });
          response.end(token ?? 'signed out');
        });
      });
    }),
  );
}

async function signedIn(base: string): Promise<string> {
  const answer = await fetch(`${base}/api/v1/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-CSRF': '1' },
    body: JSON.stringify({ email: 'ada@example.com', password: 'secret' }),
  });

  return (answer.headers.getSetCookie()[0] ?? '').split(';', 1)[0] ?? '';
}

interface RawAnswer {
  readonly text: string;
  readonly cookies: string[];
}

function sentRaw(base: string, path: string, body: string): Promise<RawAnswer> {
  const { hostname, port } = new URL(base);
  const headers = { 'Content-Type': 'application/json', 'X-CSRF': '1' };

  return new Promise((resolve, reject) => {
    request({ hostname, port, path, method: 'POST', headers }, (answer) => {
      answer.setEncoding('utf8');
      let text = '';
      answer.on('data', (chunk: string) => (text += chunk));
      answer.on('end', () => {
        resolve({ text, cookies: answer.headers['set-cookie'] ?? [] });
      });
    })
      .on('error', reject)
      .end(body);
  });
}

async function closedOrigin(): Promise<string> {
  const server = createServer();
  const origin = await listen(server);
  servers.splice(servers.indexOf(server), 1);
  await new Promise((resolve) => server.close(resolve));

  return origin;
}

function sharedStore(): { readonly store: SessionStore; readonly keys: () => string[] } {
  const entries = new Map<string, string>();
  const store: SessionStore = {
    open: (id, value) => {
      entries.set(id, value);
      return Promise.resolve();
    },
    find: (id) => Promise.resolve(entries.get(id)),
    end: (id) => {
      const value = entries.get(id);
      entries.delete(id);
      return Promise.resolve(value);
    },
  };

  return { store, keys: () => [...entries.keys()] };
}

interface Hold {
  readonly held: Promise<undefined>;
  readonly release: () => void;
}

function gate(): { readonly opened: Promise<undefined>; readonly open: () => void } {
  let open: () => void = () => undefined;
  const opened = new Promise<undefined>((resolve) => {
    open = () => {
      resolve(undefined);
    };
  });

  return { opened, open };
}

function laggingStore(): { readonly store: SessionStore; readonly hold: () => Hold } {
  const { store: shared } = sharedStore();
  let holding: { readonly reached: () => void; readonly released: Promise<undefined> } | undefined;

  const store: SessionStore = {
    ...shared,
    find: async (id) => {
      const value = await shared.find(id);
      const lag = holding;
      holding = undefined;

      if (lag !== undefined) {
        lag.reached();
        await lag.released;
      }

      return value;
    },
  };

  const hold = (): Hold => {
    const reached = gate();
    const released = gate();
    holding = { reached: reached.open, released: released.opened };

    return { held: reached.opened, release: released.open };
  };

  return { store, hold };
}

async function stack(): Promise<string> {
  return site(serverSessions(await api(), { now: () => clock }));
}

describe('serverSessions', () => {
  it('opens a session on sign-in in the __Host-session cookie alone, and answers without the tokens', async () => {
    const base = await stack();

    const answer = await fetch(`${base}/api/v1/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF': '1', 'User-Agent': 'browser/1', 'X-Refresh-Token-Mode': 'cookie' },
      body: JSON.stringify({ email: 'ada@example.com', password: 'secret' }),
    });
    const text = await answer.text();

    expect(answer.status).toBe(200);
    expect(answer.headers.getSetCookie()).toHaveLength(1);
    expect(answer.headers.getSetCookie()[0]).toMatch(cookiePattern);
    expect(text).not.toContain('access-1');
    expect(text).not.toContain('refresh-1');
    expect(JSON.parse(text)).toEqual({
      status: 'authenticated',
      tokens: { accessTokenExpiresAt: new Date(clock + minute).toISOString(), refreshTokenExpiresAt: new Date(clock + 24 * 60 * minute).toISOString() },
    });
    expect(received[0]?.body).toBe('{"email":"ada@example.com","password":"secret"}');
    expect(received[0]?.headers['user-agent']).toBe('browser/1');
    expect(received[0]?.headers['x-refresh-token-mode']).toBeUndefined();
  });

  it('sends a sign-in to its route at the API alone, whatever the request line adds', async () => {
    const base = await stack();

    const answer = await fetch(`${base}/api/v1/auth/login?next=//elsewhere.test/`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF': '1' },
      body: JSON.stringify({ email: 'ada@example.com', password: 'secret' }),
    });

    expect(answer.status).toBe(200);
    expect(received.map((request) => request.path)).toEqual(['/api/v1/auth/login']);
  });

  it('keeps the tokens of a sign-in whose path the API reads as its route, whatever its case, escapes, dot segments or final slash', async () => {
    const base = await stack();
    const credentials = JSON.stringify({ email: 'ada@example.com', password: 'secret' });

    for (const path of ['/api/V1/Auth/LOGIN', '/api/v1/auth/login/', '/api/v1/auth/%6Cogin', '/api/v2/../v1/auth/login']) {
      const answer = await sentRaw(base, path, credentials);

      expect(answer.text, path).not.toContain('access-');
      expect(answer.cookies, path).toEqual([expect.stringMatching(cookiePattern)]);
    }
    expect(received.map((request) => request.path)).toEqual(Array.from({ length: 4 }, () => '/api/v1/auth/login'));
  });

  it('leaves a request whose target is no URL to the next handler', async () => {
    const base = await stack();

    expect(await sentLine(base, 'GET //[ HTTP/1.1')).toContain('signed out');
    expect(received).toHaveLength(0);
  });

  it('relays a sign-in route called with another method than POST to the API, opening no session', async () => {
    const base = await stack();

    const answer = await fetch(`${base}/api/v1/auth/login`);

    expect(answer.status).toBe(200);
    expect(answer.headers.getSetCookie()).toEqual([]);
    expect(received.map((request) => [request.method, request.path])).toEqual([['GET', '/api/v1/auth/login']]);
  });

  it('answers 502 when the API cannot be reached at sign-in, 504 when it does not answer in time, never cached', async () => {
    const logged: unknown[] = [];
    const options = { timeout: 200, onError: (error: unknown) => logged.push(error) };
    const unreachable = await site(serverSessions(await closedOrigin(), options));
    const silent = await site(serverSessions(await listen(createServer(() => undefined)), options));
    const signIn = (base: string) =>
      fetch(`${base}/api/v1/auth/login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'X-CSRF': '1' },
        body: JSON.stringify({ email: 'ada@example.com', password: 'secret' }),
      });

    for (const [base, status, code] of [[unreachable, 502, apiUnreachableCode], [silent, 504, apiTimeoutCode]] as const) {
      const answer = await signIn(base);

      expect(answer.status).toBe(status);
      expect(await answer.json()).toMatchObject({ status, code });
      expect(answer.headers.get('cache-control')).toBe('no-store');
      expect(answer.headers.getSetCookie()).toEqual([]);
    }
    expect(logged).toHaveLength(2);
  });

  it('reads a sign-in body of 64 KiB, and answers 413 problem+json past it without calling the API', async () => {
    const base = await stack();
    const body = (size: number) => {
      const frame = JSON.stringify({ email: 'ada@example.com', password: '' });

      return JSON.stringify({ email: 'ada@example.com', password: 'x'.repeat(size - frame.length) });
    };
    const post = (text: string) =>
      fetch(`${base}/api/v1/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF': '1' }, body: text });

    const largest = await post(body(64 * 1024));
    const tooLarge = await post(body(64 * 1024 + 1));

    expect(largest.status).toBe(200);
    expect(tooLarge.status).toBe(413);
    expect(tooLarge.headers.get('content-type')).toBe('application/problem+json');
    expect(await tooLarge.json()).toMatchObject({ status: 413, code: 'request.tooLarge' });
    expect(received).toHaveLength(1);
  });

  it('opens no session on a two-factor challenge, which it passes through', async () => {
    const base = await stack();

    const answer = await fetch(`${base}/api/v1/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF': '1' },
      body: JSON.stringify({ email: 'ada@example.com', password: 'second-factor' }),
    });

    expect(await answer.json()).toEqual({ status: 'twoFactorRequired', challengeToken: 'challenge' });
    expect(answer.headers.getSetCookie()).toEqual([]);
  });

  it("sends the session's access token on each call, and never the browser's credentials", async () => {
    const base = await stack();
    const cookie = await signedIn(base);

    const answer = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: `${cookie}; other=1`, Authorization: 'Bearer forged' } });

    expect(await answer.json()).toEqual({ authorization: 'Bearer access-1' });
    expect(received.at(-1)?.headers.cookie).toBeUndefined();
  });

  it("relays a step-up 401 with the API's WWW-Authenticate, refreshing nothing", async () => {
    const base = await stack();
    const cookie = await signedIn(base);

    const answer = await fetch(`${base}/api/v1/auth/delete-account`, { method: 'POST', headers: { Cookie: cookie, 'X-CSRF': '1' }, body: '{}' });

    expect(answer.status).toBe(401);
    expect(answer.headers.get('www-authenticate')).toBe(stepUpChallenge);
    expect(received.filter((call) => call.path === '/api/v1/auth/refresh')).toHaveLength(0);
  });

  it('refuses a request that changes state without X-CSRF, before the API sees it', async () => {
    const base = await stack();
    const cookie = await signedIn(base);

    const refused = await fetch(`${base}/api/v1/notes`, { method: 'POST', headers: { Cookie: cookie }, body: '{}' });
    const control = await fetch(`${base}/api/v1/notes`, { method: 'POST', headers: { Cookie: cookie, 'X-CSRF': '1' }, body: '{}' });
    const read = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie } });

    expect(refused.status).toBe(403);
    expect(refused.headers.get('content-type')).toBe('application/problem+json');
    expect(await refused.json()).toMatchObject({ status: 403, code: csrfRefusalCode });
    expect(received.filter((call) => call.path === '/api/v1/notes' && call.method === 'POST')).toHaveLength(1);
    expect(control.status).toBe(200);
    expect(read.status).toBe(200);
  });

  it('refreshes once for two concurrent calls of a session near expiry, and both carry the new token', async () => {
    const base = await stack();
    const cookie = await signedIn(base);
    clock += minute - 10_000;

    const answers = await Promise.all(
      [1, 2].map(() => fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie, 'User-Agent': 'browser/2' } })),
    );

    const refreshes = received.filter((call) => call.path === '/api/v1/auth/refresh');
    expect(refreshes).toHaveLength(1);
    expect(refreshes[0]?.body).toBe('{"refreshToken":"refresh-1"}');
    expect(refreshes[0]?.headers['user-agent']).toBe('browser/2');
    expect(await Promise.all(answers.map((answer) => answer.json()))).toEqual([
      { authorization: 'Bearer access-2' },
      { authorization: 'Bearer access-2' },
    ]);
  });

  it('refreshes no session another request renewed after this one read it, and sends the renewed token', async () => {
    const { store, hold } = laggingStore();
    const base = await site(serverSessions(await api(), { now: () => clock, store }));
    const cookie = await signedIn(base);
    clock += minute - 10_000;

    const { held, release } = hold();
    const late = fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie } });
    await held;
    const first = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie } });
    release();
    const second = await late;

    const refreshes = received.filter((call) => call.path === '/api/v1/auth/refresh').map((call) => call.body);
    expect(refreshes).toEqual(['{"refreshToken":"refresh-1"}']);
    expect(await first.json()).toEqual({ authorization: 'Bearer access-2' });
    expect(await second.json()).toEqual({ authorization: 'Bearer access-2' });
  });

  it('keeps the session, and logs once, when the API fails its refresh', async () => {
    const logged: unknown[] = [];
    const base = await site(serverSessions(await api(), { now: () => clock, onError: (error: unknown) => logged.push(error) }));
    const cookie = await signedIn(base);
    clock += minute - 10_000;
    failingRefresh = true;

    const answer = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie } });

    expect(await answer.json()).toEqual({ authorization: 'Bearer access-1' });
    expect(answer.headers.getSetCookie()).toEqual([]);
    expect(logged.map(String)).toEqual([expect.stringContaining('503')]);
  });

  it('ends the session when the API refuses its refresh, and clears the cookie', async () => {
    const base = await stack();
    const cookie = await signedIn(base);
    clock += minute;
    refusingRefresh = true;

    const answer = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie } });
    const after = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie } });

    expect(await answer.json()).toEqual({ authorization: null });
    expect(answer.headers.getSetCookie()).toEqual(['__Host-session=; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age=0']);
    expect(await after.json()).toEqual({ authorization: null });
    expect(received.filter((call) => call.path === '/api/v1/auth/refresh')).toHaveLength(1);
  });

  it('revokes the grant on sign-out, ends the session and clears the cookie', async () => {
    const base = await stack();
    const cookie = await signedIn(base);

    const answer = await fetch(`${base}/api/v1/auth/logout`, { method: 'POST', headers: { Cookie: cookie, 'X-CSRF': '1' } });
    const after = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: cookie } });

    const logout = received.find((call) => call.path === '/api/v1/auth/logout');
    expect(answer.status).toBe(204);
    expect(answer.headers.get('cache-control')).toBe('no-store');
    expect(answer.headers.getSetCookie()).toEqual(['__Host-session=; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age=0']);
    expect(logout?.body).toBe('{"refreshToken":"refresh-1"}');
    expect(logout?.headers.authorization).toBe('Bearer access-1');
    expect(await after.json()).toEqual({ authorization: null });
  });

  it('replaces the session a browser had when it signs in again', async () => {
    const base = await stack();
    const first = await signedIn(base);

    const second = await fetch(`${base}/api/v1/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF': '1', Cookie: first },
      body: JSON.stringify({ email: 'ada@example.com', password: 'secret' }),
    });
    const after = await fetch(`${base}/api/v1/notes`, { headers: { Cookie: first } });

    expect(second.headers.getSetCookie()[0]?.split(';', 1)[0]).not.toBe(first);
    expect(await after.json()).toEqual({ authorization: null });
  });

  it('opens and ends sessions in the store it is given, which another server reads', async () => {
    const { store, keys } = sharedStore();
    const upstream = await api();
    const first = await site(serverSessions(upstream, { now: () => clock, store }));
    const second = await site(serverSessions(upstream, { now: () => clock, store }));
    const cookie = await signedIn(first);

    expect(keys()).toEqual([`session:${cookie.split('=', 2)[1] ?? ''}`]);
    expect(await (await fetch(`${second}/api/v1/notes`, { headers: { Cookie: cookie } })).json()).toEqual({ authorization: 'Bearer access-1' });

    await fetch(`${second}/api/v1/auth/logout`, { method: 'POST', headers: { Cookie: cookie, 'X-CSRF': '1' } });

    expect(keys()).toEqual([]);
    expect(received.find((call) => call.path === '/api/v1/auth/logout')?.body).toBe('{"refreshToken":"refresh-1"}');
  });

  it("gives a page rendered for a signed-in browser the session's token, and none otherwise", async () => {
    const base = await stack();
    const cookie = await signedIn(base);

    expect(await (await fetch(`${base}/page`, { headers: { Cookie: cookie } })).text()).toBe('access-1');
    expect(await (await fetch(`${base}/page`)).text()).toBe('signed out');

    const unknown = await fetch(`${base}/page`, { headers: { Cookie: '__Host-session=unknown' } });
    expect(await unknown.text()).toBe('signed out');
    expect(unknown.headers.getSetCookie()).toEqual(['__Host-session=; Path=/; HttpOnly; Secure; SameSite=Lax; Max-Age=0']);
  });
});
