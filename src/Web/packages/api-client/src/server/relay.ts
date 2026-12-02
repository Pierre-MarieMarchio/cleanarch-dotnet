import { request as httpRequest, type IncomingHttpHeaders, type IncomingMessage, type OutgoingHttpHeaders, type ServerResponse } from 'node:http';
import { request as httpsRequest } from 'node:https';
import { pipeline } from 'node:stream';
import { answerProblem } from './answers.ts';

export type NextHandler = (error?: unknown) => void;

export type ApiRelay = (request: IncomingMessage, response: ServerResponse, next: NextHandler) => void;

export interface RelayOptions {
  readonly timeout?: number;
  readonly onError?: (error: unknown) => void;
}

export interface Upstream {
  readonly target: URL;
  readonly timeout: number;
  readonly onError: (error: unknown) => void;
}

export interface Forwarding {
  readonly drop?: readonly string[];
  readonly add?: Readonly<Record<string, string>>;
  readonly answer?: OutgoingHttpHeaders;
}

export const apiUnreachableCode = 'relay.apiUnreachable';
export const apiTimeoutCode = 'relay.apiTimeout';

const apiRequestTimeout = 5 * 60_000;
// A margin past the API's RequestTimeouts:Default, so the API answers its own timeout before this server cuts.
const defaultTimeout = apiRequestTimeout + 10_000;

const hopByHopHeaders = new Set([
  'connection',
  'keep-alive',
  'proxy-authenticate',
  'proxy-authorization',
  'proxy-connection',
  'te',
  'trailer',
  'transfer-encoding',
  'upgrade',
]);

const anyOrigin = 'http://relay.invalid';

export function pathOf(url: string): string | undefined {
  try {
    return new URL(url, anyOrigin).pathname;
  } catch {
    return undefined;
  }
}

function normalised(url: string): string {
  const { pathname, search } = new URL(url, anyOrigin);

  return `${pathname}${search}`;
}

export function isRelayedToApi(url: string): boolean {
  const path = pathOf(url);

  return path !== undefined && (path.startsWith('/api/') || path === '/health');
}

export function apiOrigin(upstream: string): URL {
  const target = new URL(upstream);

  if (target.pathname !== '/' || target.search !== '' || target.hash !== '') {
    throw new Error(`The API's address must be an origin, such as http://api:8080, not ${upstream}.`);
  }

  return target;
}

export function apiUpstream(upstream: string, options: RelayOptions): Upstream {
  return {
    target: apiOrigin(upstream),
    timeout: options.timeout ?? defaultTimeout,
    onError:
      options.onError ??
      ((error: unknown) => {
        console.error('Calling the API failed:', error);
      }),
  };
}

export function relayToApi(upstream: string, options: RelayOptions = {}): ApiRelay {
  const api = apiUpstream(upstream, options);

  return (request, response, next) => {
    if (!isRelayedToApi(request.url ?? '/')) {
      next();
      return;
    }

    forward(api, request, response, {});
  };
}

export function forward(api: Upstream, request: IncomingMessage, response: ServerResponse, forwarding: Forwarding): void {
  const { target, timeout } = api;
  const send = target.protocol === 'https:' ? httpsRequest : httpRequest;
  const dropped = new Set(forwarding.drop);
  const headers: OutgoingHttpHeaders = {
    ...Object.fromEntries(Object.entries(forwardedHeaders(request)).filter(([name]) => !dropped.has(name))),
    ...forwarding.add,
  };
  let settled = false;

  const fail = (error: unknown) => {
    if (settled) {
      return;
    }

    settled = true;
    api.onError(error);

    if (response.headersSent) {
      response.destroy();
    } else {
      answerApiFailure(response, error, forwarding.answer);
    }
  };

  const forwarded = send(
    {
      protocol: target.protocol,
      hostname: target.hostname,
      port: target.port,
      method: request.method ?? 'GET',
      path: normalised(request.url ?? '/'),
      headers,
      timeout,
    },
    (answer) => {
      response.writeHead(answer.statusCode ?? 502, { ...withoutHopByHop(answer.headers), ...forwarding.answer });
      pipeline(answer, response, (error) => {
        if (error) {
          fail(error);
        }
      });
    },
  );

  forwarded.on('timeout', () => {
    forwarded.destroy(new DOMException(`The API sent nothing for ${String(timeout)} ms.`, 'TimeoutError'));
  });
  forwarded.on('error', fail);
  response.on('close', () => {
    settled ||= !response.writableFinished;
    forwarded.destroy();
  });
  request.pipe(forwarded);
}

export function answerApiFailure(response: ServerResponse, error: unknown, headers: OutgoingHttpHeaders = {}): void {
  if (error instanceof Error && error.name === 'TimeoutError') {
    answerProblem(response, 504, 'Gateway Timeout', 'The API did not answer in time.', apiTimeoutCode, headers);
  } else {
    answerProblem(response, 502, 'Bad Gateway', 'The API could not be reached.', apiUnreachableCode, headers);
  }
}

export function forwardedHeaders(request: IncomingMessage): IncomingHttpHeaders {
  const headers = withoutHopByHop(request.headers);
  const address = request.socket.remoteAddress;
  const chain = request.headers['x-forwarded-for'];

  if (address !== undefined) {
    headers['x-forwarded-for'] = chain === undefined ? address : `${String(chain)}, ${address}`;
  }

  headers['x-forwarded-proto'] = 'encrypted' in request.socket ? 'https' : 'http';

  if (request.headers.host !== undefined) {
    headers['x-forwarded-host'] = request.headers.host;
  }

  return headers;
}

export function withoutHopByHop(headers: IncomingHttpHeaders): IncomingHttpHeaders {
  const named = new Set(
    (headers.connection ?? '')
      .split(',')
      .map((name) => name.trim().toLowerCase())
      .filter((name) => name !== ''),
  );

  return Object.fromEntries(
    Object.entries(headers).filter(([name]) => !hopByHopHeaders.has(name) && !named.has(name)),
  );
}
