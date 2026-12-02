import type { IncomingMessage } from 'node:http';
import { clearedCookie, cookie, newId, readCookie } from './cookies.ts';

export const sessionCookie = '__Host-session';

export interface SessionStore {
  open(id: string, value: string, expiresAt: number): Promise<void>;
  find(id: string): Promise<string | undefined>;
  end(id: string): Promise<string | undefined>;
}

export interface Grant {
  readonly accessToken: string;
  readonly accessTokenExpiresAt: number;
  readonly expiresAt: number;
}

export type Renewal<G extends Grant> = G | 'ended' | 'kept';

export type Renew<G extends Grant> = (grant: G, request: IncomingMessage) => Promise<Renewal<G>>;

export interface Found<G extends Grant> {
  readonly grant: G | undefined;
  readonly cookie: string | undefined;
}

export interface Sessions<G extends Grant> {
  open(request: IncomingMessage, grant: G): Promise<string>;
  find(request: IncomingMessage): Promise<Found<G>>;
  end(request: IncomingMessage): Promise<G | undefined>;
}

export interface SessionsOptions {
  readonly store: SessionStore;
  readonly refreshAhead?: number | undefined;
  readonly now: () => number;
}

const defaultRefreshAhead = 30_000;
const signedOut = { grant: undefined, cookie: undefined };

export function sessions<G extends Grant>(renew: Renew<G>, options: SessionsOptions): Sessions<G> {
  const { store, refreshAhead = defaultRefreshAhead, now } = options;
  const renewing = new Map<string, Promise<G | undefined>>();
  const ended = { grant: undefined, cookie: clearedCookie(sessionCookie) };

  function cookieFor(id: string, grant: G): string {
    return cookie(sessionCookie, id, Math.max(0, Math.floor((grant.expiresAt - now()) / 1000)));
  }

  function write(id: string, grant: G): Promise<void> {
    return store.open(sessionKey(id), JSON.stringify(grant), grant.expiresAt);
  }

  function read(id: string): Promise<G | undefined> {
    return store.find(sessionKey(id)).then((value) => parsed(value) as G | undefined);
  }

  async function renewed(id: string, grant: G, request: IncomingMessage): Promise<G | undefined> {
    const stored = await read(id);

    // Spending a refresh token another request already spent reads as a replay, which ends every session.
    if (stored?.accessToken !== grant.accessToken) {
      return stored;
    }

    const renewal = await renew(grant, request);

    if (renewal === 'ended') {
      await store.end(sessionKey(id));
      return undefined;
    }

    if (renewal === 'kept') {
      return grant;
    }

    await write(id, renewal);
    return renewal;
  }

  function renewedOnce(id: string, grant: G, request: IncomingMessage): Promise<G | undefined> {
    let renewal = renewing.get(id);

    if (renewal === undefined) {
      renewal = renewed(id, grant, request).finally(() => {
        renewing.delete(id);
      });
      renewing.set(id, renewal);
    }

    return renewal;
  }

  return {
    async open(request, grant) {
      const replaced = readCookie(request, sessionCookie);
      const id = newId();

      if (replaced !== undefined) {
        await store.end(sessionKey(replaced));
      }

      await write(id, grant);

      return cookieFor(id, grant);
    },

    async find(request) {
      const id = readCookie(request, sessionCookie);

      if (id === undefined) {
        return signedOut;
      }

      const grant = await read(id);

      if (grant === undefined || grant.expiresAt <= now()) {
        await store.end(sessionKey(id));
        return ended;
      }

      if (grant.accessTokenExpiresAt - now() > refreshAhead) {
        return { grant, cookie: undefined };
      }

      const current = await renewedOnce(id, grant, request);

      if (current === undefined) {
        return ended;
      }

      return { grant: current, cookie: current.accessToken === grant.accessToken ? undefined : cookieFor(id, current) };
    },

    async end(request) {
      const id = readCookie(request, sessionCookie);

      return id === undefined ? undefined : (parsed(await store.end(sessionKey(id))) as G | undefined);
    },
  };
}

export function memorySessionStore(now: () => number, limit = Infinity): SessionStore {
  const entries = new Map<string, { readonly value: string; readonly expiresAt: number }>();

  return {
    open(id, value, expiresAt) {
      entries.delete(id);
      evictExpired(entries, now(), (entry) => entry.expiresAt, limit);
      entries.set(id, { value, expiresAt });

      return Promise.resolve();
    },

    find(id) {
      const entry = entries.get(id);

      return Promise.resolve(entry === undefined || entry.expiresAt <= now() ? undefined : entry.value);
    },

    end(id) {
      const entry = entries.get(id);
      entries.delete(id);

      return Promise.resolve(entry?.value);
    },
  };
}

export function parsed(value: string | undefined): unknown {
  return value === undefined ? undefined : JSON.parse(value);
}

function sessionKey(id: string): string {
  return `session:${id}`;
}

function evictExpired<V>(entries: Map<string, V>, now: number, expiresAt: (entry: V) => number, limit: number): void {
  for (const [key, entry] of entries) {
    if (expiresAt(entry) <= now || entries.size >= limit) {
      entries.delete(key);
    }
  }
}
