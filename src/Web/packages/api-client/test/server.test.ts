import { createServer, request, type IncomingHttpHeaders, type Server } from 'node:http';
import type { AddressInfo } from 'node:net';
import { afterEach, describe, expect, it } from 'vitest';
import { sentLine } from './raw-http.ts';
import { apiTimeoutCode, apiUnreachableCode, isRelayedToApi, relayToApi, type RelayOptions } from '../src/server.ts';

interface Received {
  readonly method: string | undefined;
  readonly url: string | undefined;
  readonly headers: IncomingHttpHeaders;
  readonly body: string;
}

const servers: Server[] = [];

afterEach(async () => {
  await Promise.all(servers.splice(0).map((server) => new Promise((resolve) => server.close(resolve))));
});

async function listen(server: Server): Promise<string> {
  servers.push(server);
  await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));

  return `http://127.0.0.1:${String((server.address() as AddressInfo).port)}`;
}

async function api(received: Received[]): Promise<string> {
  return listen(
    createServer((request, response) => {
      const chunks: Buffer[] = [];

      request.on('data', (chunk: Buffer) => chunks.push(chunk));
      request.on('end', () => {
        received.push({ method: request.method, url: request.url, headers: request.headers, body: Buffer.concat(chunks).toString() });
        response.writeHead(201, [
          ['Content-Type', 'application/problem+json'],
          ['Set-Cookie', 'first=1; HttpOnly'],
          ['Set-Cookie', 'second=2; HttpOnly'],
          ['X-Answered-By', 'api'],
        ]);
        response.end('{"code":"relayed"}');
      });
    }),
  );
}

async function site(upstream: string, options: RelayOptions = {}): Promise<string> {
  const relay = relayToApi(upstream, options);

  return listen(
    createServer((request, response) => {
      relay(request, response, () => {
        response.writeHead(200, { 'Content-Type': 'text/html' });
        response.end('<html>page</html>');
      });
    }),
  );
}

describe('relayToApi', () => {
  it('relays a call to the API with its method, path, query and body, returns its answer whole, and logs nothing', async () => {
    const received: Received[] = [];
    const logged: unknown[] = [];
    const base = await site(await api(received), { onError: (error) => logged.push(error) });

    const answer = await fetch(`${base}/api/v1/notes?page=2`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: '{"title":"t"}',
    });

    expect(answer.status).toBe(201);
    expect(await answer.text()).toBe('{"code":"relayed"}');
    expect(answer.headers.get('x-answered-by')).toBe('api');
    expect(answer.headers.getSetCookie()).toEqual(['first=1; HttpOnly', 'second=2; HttpOnly']);
    expect(received).toHaveLength(1);
    expect(received[0]).toMatchObject({ method: 'POST', url: '/api/v1/notes?page=2', body: '{"title":"t"}' });
    expect(logged).toEqual([]);
  });

  it('keeps the browser host and names the browser in the forwarded headers', async () => {
    const received: Received[] = [];
    const base = await site(await api(received));

    await fetch(`${base}/health`, { headers: { 'X-Forwarded-For': '203.0.113.7' } });

    const headers = received[0]?.headers;
    expect(headers?.host).toBe(new URL(base).host);
    expect(headers?.['x-forwarded-host']).toBe(new URL(base).host);
    expect(headers?.['x-forwarded-proto']).toBe('http');
    expect(headers?.['x-forwarded-for']).toBe('203.0.113.7, 127.0.0.1');
  });

  it('forwards no hop-by-hop header, nor one the connection header names', async () => {
    const received: Received[] = [];
    const base = await site(await api(received));

    await new Promise((resolve, reject) => {
      request(
        `${base}/api/v1/notes`,
        { headers: { 'Proxy-Authorization': 'Basic c2VjcmV0', Connection: 'x-private', 'X-Private': 'secret', 'X-Kept': 'kept' } },
        (answer) => {
          answer.resume();
          answer.on('end', resolve);
        },
      )
        .on('error', reject)
        .end();
    });

    const headers = received[0]?.headers;
    expect(headers?.['proxy-authorization']).toBeUndefined();
    expect(headers?.['x-private']).toBeUndefined();
    expect(headers?.['x-kept']).toBe('kept');
  });

  it('leaves every other path to the next handler', async () => {
    const received: Received[] = [];
    const base = await site(await api(received));

    for (const path of ['/', '/apis', '/api', '/healthz', '/notes/api/v1']) {
      const answer = await fetch(`${base}${path}`);

      expect(await answer.text()).toBe('<html>page</html>');
    }

    expect(received).toHaveLength(0);
  });

  it('decides and forwards on the path with its dot segments resolved', async () => {
    const received: Received[] = [];
    const base = await site(await api(received));
    const sent = (path: string) =>
      new Promise<string>((resolve, reject) => {
        request({ host: new URL(base).hostname, port: new URL(base).port, path }, (answer) => {
          answer.setEncoding('utf8');
          let text = '';
          answer.on('data', (chunk: string) => (text += chunk));
          answer.on('end', () => {
            resolve(text);
          });
        })
          .on('error', reject)
          .end();
      });

    expect(await sent('/api/../openapi/v1.json')).toBe('<html>page</html>');
    expect(await sent('/api/%2e%2e/openapi/v1.json')).toBe('<html>page</html>');
    expect(await sent('/api/v2/../v1/notes?page=2')).toBe('{"code":"relayed"}');
    expect(received.map((call) => call.url)).toEqual(['/api/v1/notes?page=2']);
  });

  it('leaves a request whose target is no URL to the next handler', async () => {
    const received: Received[] = [];
    const base = await site(await api(received));

    const answer = await sentLine(base, 'GET //[ HTTP/1.1');

    expect(answer).toContain('<html>page</html>');
    expect(received).toHaveLength(0);
  });

  it('answers 502 problem+json, and logs once, when the API cannot be reached', async () => {
    const stopped = createServer();
    const unreachable = await listen(stopped);
    servers.pop();
    await new Promise((resolve) => stopped.close(resolve));
    const logged: unknown[] = [];
    const base = await site(unreachable, { onError: (error) => logged.push(error) });

    const answer = await fetch(`${base}/api/v1/notes`);

    expect(answer.status).toBe(502);
    expect(await answer.json()).toMatchObject({ status: 502, code: apiUnreachableCode });
    expect(logged).toHaveLength(1);
  });

  it('answers 504 problem+json within its timeout, and logs once, when the API never answers', async () => {
    const silent = await listen(createServer(() => undefined));
    const logged: unknown[] = [];
    const base = await site(silent, { timeout: 200, onError: (error) => logged.push(error) });
    const started = performance.now();

    const answer = await fetch(`${base}/api/v1/notes`);
    const waited = performance.now() - started;

    expect(answer.status).toBe(504);
    expect(await answer.json()).toMatchObject({ status: 504, code: apiTimeoutCode });
    expect(waited).toBeGreaterThanOrEqual(150);
    expect(waited).toBeLessThan(2_000);
    expect(logged).toHaveLength(1);
  });

  it('relays an answer slower than its timeout as long as the API keeps sending', async () => {
    const trickling = await listen(
      createServer((_request, response) => {
        response.writeHead(200, { 'Content-Type': 'text/plain' });
        let sent = 0;
        const timer = setInterval(() => {
          sent++;
          response.write(String(sent));

          if (sent === 5) {
            clearInterval(timer);
            response.end();
          }
        }, 100);
      }),
    );
    const logged: unknown[] = [];
    const base = await site(trickling, { timeout: 200, onError: (error) => logged.push(error) });

    const answer = await fetch(`${base}/api/v1/notes`);

    expect(await answer.text()).toBe('12345');
    expect(logged).toEqual([]);
  });

  it('logs nothing when the browser leaves before the answer ends', async () => {
    const streaming = await listen(
      createServer((_request, response) => {
        response.writeHead(200);
        response.write('first part');
      }),
    );
    const logged: unknown[] = [];
    const base = await site(streaming, { onError: (error) => logged.push(error) });
    const leaving = new AbortController();

    const answer = await fetch(`${base}/api/v1/notes`, { signal: leaving.signal });
    leaving.abort();
    await new Promise((resolve) => setTimeout(resolve, 200));

    expect(answer.status).toBe(200);
    expect(logged).toEqual([]);
  });

  it('refuses an address that is not an origin', () => {
    expect(() => relayToApi('http://api:8080/base')).toThrow(/must be an origin/);
  });
});

describe('isRelayedToApi', () => {
  it('names the API routes and its health check, with or without a query', () => {
    expect(isRelayedToApi('/api/v1/notes?page=1')).toBe(true);
    expect(isRelayedToApi('/health?probe=1')).toBe(true);
    expect(isRelayedToApi('/health/ready')).toBe(false);
  });
});
