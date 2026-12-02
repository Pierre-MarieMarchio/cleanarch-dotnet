import type { IncomingMessage, OutgoingHttpHeaders, ServerResponse } from 'node:http';
import { bearer, grantPaths, logoutPath, refreshPath } from '../protocol.ts';
import { answerProblem, answerUncached } from './answers.ts';
import { clearedCookie } from './cookies.ts';
import { answerApiFailure, apiUpstream, forwardedHeaders, type RelayOptions } from './relay.ts';
import { browserCredentials, sessionServer, type ServerSessions, type SessionRoute } from './router.ts';
import { memorySessionStore, sessionCookie, sessions, type Grant, type Renewal, type SessionStore } from './store.ts';

export type { ServerSessions } from './router.ts';

export interface ServerSessionsOptions extends RelayOptions {
  readonly store?: SessionStore;
  readonly refreshAhead?: number;
  readonly now?: () => number;
}

interface LocalGrant extends Grant {
  readonly refreshToken: string;
}

const unrelayedAnswerHeaders = new Set(['connection', 'content-encoding', 'content-length', 'keep-alive', 'set-cookie', 'transfer-encoding']);

const unsentCallHeaders = new Set(['accept-encoding', 'content-length', 'host', ...browserCredentials]);

const bodyLimit = 64 * 1024;

export function serverSessions(upstream: string, options: ServerSessionsOptions = {}): ServerSessions {
  const api = apiUpstream(upstream, options);

  function post(path: string, headers: Record<string, string>, body: BodyInit): Promise<Response> {
    return fetch(new URL(path, api.target), { method: 'POST', headers, body, signal: AbortSignal.timeout(api.timeout) });
  }

  function call(path: string, request: IncomingMessage, body: string, accessToken?: string): Promise<Response> {
    const headers = callHeaders(request);
    headers['content-type'] = 'application/json';

    if (accessToken !== undefined) {
      headers['authorization'] = bearer(accessToken);
    }

    return post(path, headers, body);
  }

  async function refresh(grant: LocalGrant, request: IncomingMessage): Promise<Renewal<LocalGrant>> {
    try {
      const answer = await call(refreshPath, request, JSON.stringify({ refreshToken: grant.refreshToken }));

      if (answer.status >= 500) {
        api.onError(new Error(`The API answered ${String(answer.status)} to a refresh.`));
        return 'kept';
      }

      return (answer.ok ? readGrant(await readJson(answer)) : undefined) ?? 'ended';
    } catch (error) {
      api.onError(error);
      return 'kept';
    }
  }

  const now = options.now ?? Date.now;
  const store = sessions(refresh, { store: options.store ?? memorySessionStore(now), refreshAhead: options.refreshAhead, now });

  async function signIn(grantPath: string, request: IncomingMessage, response: ServerResponse): Promise<void> {
    const headers = callHeaders(request);
    const body = await readBody(request, bodyLimit);

    if (body === undefined) {
      const detail = `A sign-in body holds ${String(bodyLimit)} bytes at most.`;
      answerProblem(response, 413, 'Content Too Large', detail, 'request.tooLarge', { connection: 'close' });
      return;
    }

    let answer: Response;
    let text: string;

    try {
      answer = await post(grantPath, headers, body);
      text = await answer.text();
    } catch (error) {
      api.onError(error);
      answerApiFailure(response, error);
      return;
    }

    const answered = answerHeaders(answer);
    const parsed = answer.ok ? parseJson(text) : undefined;
    const grant = readGrant(isRecord(parsed) && 'tokens' in parsed ? parsed['tokens'] : parsed);

    if (grant !== undefined) {
      answered['set-cookie'] = await store.open(request, grant);
      text = JSON.stringify(withoutSecrets(parsed));
    }

    answered['content-length'] = Buffer.byteLength(text);
    response.writeHead(answer.status, answered);
    response.end(text);
  }

  async function signOut(request: IncomingMessage, response: ServerResponse): Promise<void> {
    request.resume();
    const grant = await store.end(request);

    if (grant !== undefined) {
      await call(logoutPath, request, JSON.stringify({ refreshToken: grant.refreshToken }), grant.accessToken).catch(api.onError);
    }

    answerUncached(response, 204, { 'set-cookie': clearedCookie(sessionCookie) });
  }

  const routes: Record<string, SessionRoute> = {
    [logoutPath]: { method: 'POST', handle: signOut },
  };

  for (const grantPath of grantPaths) {
    routes[grantPath] = { method: 'POST', handle: (request, response) => signIn(grantPath, request, response) };
  }

  return sessionServer(api, store, routes);
}

function callHeaders(request: IncomingMessage): Record<string, string> {
  return Object.fromEntries(
    Object.entries(forwardedHeaders(request))
      .filter(([name, value]) => !unsentCallHeaders.has(name) && value !== undefined)
      .map(([name, value]) => [name, Array.isArray(value) ? value.join(', ') : String(value)]),
  );
}

function answerHeaders(answer: Response): OutgoingHttpHeaders {
  const headers: OutgoingHttpHeaders = {};

  answer.headers.forEach((value, name) => {
    if (!unrelayedAnswerHeaders.has(name)) {
      headers[name] = value;
    }
  });

  return headers;
}

function readBody(request: IncomingMessage, limit: number): Promise<Uint8Array<ArrayBuffer> | undefined> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    let size = 0;

    request.on('data', (chunk: Buffer) => {
      size += chunk.length;

      if (size > limit) {
        resolve(undefined);
      } else {
        chunks.push(chunk);
      }
    });
    request.on('end', () => {
      resolve(size > limit ? undefined : new Uint8Array(Buffer.concat(chunks)));
    });
    request.on('error', reject);
  });
}

async function readJson(answer: Response): Promise<unknown> {
  return parseJson(await answer.text());
}

function parseJson(text: string): unknown {
  try {
    return JSON.parse(text) as unknown;
  } catch {
    return undefined;
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function readGrant(value: unknown): LocalGrant | undefined {
  if (!isRecord(value)) {
    return undefined;
  }

  const { accessToken, accessTokenExpiresAt, refreshToken, refreshTokenExpiresAt } = value;

  if (
    typeof accessToken !== 'string' ||
    accessToken === '' ||
    typeof refreshToken !== 'string' ||
    refreshToken === '' ||
    typeof accessTokenExpiresAt !== 'string' ||
    typeof refreshTokenExpiresAt !== 'string'
  ) {
    return undefined;
  }

  return {
    accessToken,
    accessTokenExpiresAt: Date.parse(accessTokenExpiresAt),
    refreshToken,
    expiresAt: Date.parse(refreshTokenExpiresAt),
  };
}

function withoutSecrets(answer: unknown): unknown {
  if (!isRecord(answer)) {
    return answer;
  }

  if (isRecord(answer['tokens'])) {
    return { ...answer, tokens: withoutSecrets(answer['tokens']) };
  }

  return Object.fromEntries(Object.entries(answer).filter(([name]) => name !== 'accessToken' && name !== 'refreshToken'));
}
