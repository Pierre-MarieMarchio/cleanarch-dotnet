//#if (localAuth)
// Run against a running stack: k6 run -e BASE_URL=http://localhost:8080 -e MAILPIT_URL=http://localhost:8025 tests/Load/smoke.js
//#elseif (externalAuth)
// Run against a running stack: k6 run -e BASE_URL=http://localhost:8080 -e ACCESS_TOKEN=<a token your provider issued> tests/Load/smoke.js
//#else
// Run against a running stack: k6 run -e BASE_URL=http://localhost:8080 tests/Load/smoke.js
//#endif

import http from 'k6/http';
//#if (localAuth)
import { check, group, sleep } from 'k6';
//#else
import { check, group } from 'k6';
//#endif

const baseUrl = __ENV.BASE_URL || 'http://localhost:8080';
//#if (localAuth)
const mailpitUrl = __ENV.MAILPIT_URL || 'http://localhost:8025';
//#endif

//#if (todoLists)
const pagedRead = '/api/v1/todo-lists?pageSize=20';
//#elseif (notes)
const pagedRead = '/api/v1/notes?pageSize=20';
//#elseif (files)
const pagedRead = '/api/v1/files?pageSize=20';
//#else
const pagedRead = null;
//#endif

export const options = {
  // Adjust the stages to the load your deployment should carry.
  scenarios: {
    browsing: {
      executor: 'ramping-vus',
      startVUs: 1,
      stages: [
        { duration: '20s', target: 10 },
        { duration: '40s', target: 10 },
        { duration: '10s', target: 0 },
      ],
      gracefulRampDown: '10s',
    },
  },

  // Tighten these once the run is on hardware that represents production.
  thresholds: {
    checks: ['rate>0.99'],
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<10000'],
  },
};

// Readiness has a limit of its own per address: a probe polls it a few times a minute, so it is checked once in setup and not on every iteration.
function checkReadiness() {
  check(http.get(`${baseUrl}/health/ready`), {
    'ready is 200': (r) => r.status === 200,
  });
}
//#if (localAuth || externalAuth)

// The limiter answers before authentication and routing, so a refused token or a wrong route would hide among its 429s: one page has to be read first.
function requireAPage(token) {
  const page = http.get(`${baseUrl}${pagedRead}`, { headers: { Authorization: `Bearer ${token}` } });
  if (page.status === 429) {
    throw new Error(`The rate limiter refused ${pagedRead} before the run began: run it again in ${page.headers['Retry-After'] || 60} seconds.`);
  }

  if (page.status !== 200) {
    throw new Error(`${pagedRead} answered ${page.status} to the smoke's token: ${page.body}`);
  }
}
//#endif
//#if (localAuth)

const json = { headers: { 'Content-Type': 'application/json' } };

// No account exists until the address is proven, so the code is read from the mail the API sends, as a user reads it.
function registrationCode(email) {
  for (let attempt = 0; attempt < 30; attempt++) {
    const found = http.get(`${mailpitUrl}/api/v1/search?query=${encodeURIComponent(`to:"${email}"`)}`);
    const messages = found.status === 200 ? found.json('messages') : [];
    if (messages.length > 0) {
      const html = http.get(`${mailpitUrl}/api/v1/message/${messages[0].ID}`).json('HTML');
      const code = /class="code">\s*([0-9]+)\s*</.exec(html);
      if (code) {
        return code[1];
      }
    }

    sleep(1);
  }

  throw new Error(`No registration code reached ${email} through ${mailpitUrl}.`);
}

export function setup() {
  checkReadiness();

  if (!pagedRead) {
    console.warn('The project holds no feature to page: the smoke reads the health endpoints alone.');
    return { token: null };
  }

  const email = `load-${Date.now()}@localhost`;
  const account = JSON.stringify({ email, password: 'Str0ng!Passw0rd' });

  const registered = http.post(`${baseUrl}/api/v1/auth/register`, account, json);
  if (registered.status !== 202) {
    throw new Error(`The account could not register: ${registered.status} ${registered.body}`);
  }

  const registrationId = registered.json('registrationId');
  const verification = JSON.stringify({ registrationId, code: registrationCode(email) });
  const verified = http.post(`${baseUrl}/api/v1/auth/register/verify`, verification, json);
  if (verified.status !== 200) {
    throw new Error(`The registration could not be verified: ${verified.status} ${verified.body}`);
  }

  const login = http.post(`${baseUrl}/api/v1/auth/login`, account, json);
  if (login.status !== 200) {
    throw new Error(`The confirmed account could not sign in: ${login.status} ${login.body}`);
  }

  const token = login.json('tokens.accessToken');
  requireAPage(token);
  return { token };
}
//#elseif (externalAuth)

// The identity provider issues the token, and the stack holds no provider: without one the smoke says so and reads the health endpoints alone.
export function setup() {
  checkReadiness();

  if (!pagedRead) {
    console.warn('The project holds no feature to page: the smoke reads the health endpoints alone.');
    return { token: null };
  }

  const token = __ENV.ACCESS_TOKEN || null;
  if (token) {
    requireAPage(token);
  } else {
    console.warn(`No ACCESS_TOKEN, so ${pagedRead} is not read: the smoke reads the health endpoints alone.`);
  }

  return { token };
}
//#else

export function setup() {
  checkReadiness();

  console.warn('This project authenticates nobody and holds no feature to page: the smoke reads the health endpoints alone.');
  return { token: null };
}
//#endif

export default function (data) {
  group('liveness', () => {
    const response = http.get(`${baseUrl}/health`);

    check(response, {
      'health is 200': (r) => r.status === 200,
    });
  });

  if (!data.token) {
    return;
  }

  // Every user sends from one address, past the global limiter's permits for it: a 429 is the limiter's answer, not a failed request.
  group('paged read', () => {
    const response = http.get(`${baseUrl}${pagedRead}`, {
      headers: { Authorization: `Bearer ${data.token}` },
      responseCallback: http.expectedStatuses({ min: 200, max: 399 }, 429),
    });

    check(response, {
      'listing is 200 or 429': (r) => r.status === 200 || r.status === 429,
    });
  });
}
