import http from 'k6/http';
import { check, sleep } from 'k6';
import { Rate, Trend } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:4200';
const ADMIN_USER = __ENV.ADMIN_USER || 'hradmin';
const ADMIN_PASSWORD = __ENV.ADMIN_PASSWORD || 'Admin@123';

const errorRate = new Rate('app_errors');
const calendarLatency = new Trend('calendar_latency_ms');
const rateLimited = new Rate('rate_limited');

export const options = {
  scenarios: {
    read_heavy: {
      executor: 'ramping-vus',
      startVUs: 2,
      stages: [
        { duration: '15s', target: 10 },
        { duration: '30s', target: 25 },
        { duration: '15s', target: 0 }
      ]
    }
  },
  thresholds: {
    http_req_duration: ['p(95)<500'],
    app_errors: ['rate<0.05'],
    // Nginx answers 429 without the API, so a test of the API has to fail when that happens a lot
    ...(__ENV.MAX_RATE_LIMITED ? { rate_limited: [`rate<${__ENV.MAX_RATE_LIMITED}`] } : {})
  }
};

export function setup() {
  const loginRes = http.post(
    `${BASE_URL}/api/auth/login`,
    JSON.stringify({ username: ADMIN_USER, password: ADMIN_PASSWORD }),
    { headers: { 'Content-Type': 'application/json' } }
  );
  check(loginRes, { 'admin login 200': (r) => r.status === 200 });
  const token = loginRes.json('data.accessToken');
  return { token };
}

export default function (data) {
  const headers = { Authorization: `Bearer ${data.token}` };

  const usersRes = http.get(`${BASE_URL}/api/admin/users?limit=20`, { headers });
  const okUsers = check(usersRes, {
    'users 200 or 429': (r) => r.status === 200 || r.status === 429
  });
  errorRate.add(!okUsers);

  const calRes = http.get(`${BASE_URL}/api/team/calendar?from=2027-01-01&to=2027-01-31`, { headers });
  calendarLatency.add(calRes.timings.duration);
  const okCal = check(calRes, {
    'calendar 200 or 429': (r) => r.status === 200 || r.status === 429
  });
  errorRate.add(!okCal);

  const holidaysRes = http.get(`${BASE_URL}/api/public-holidays`, { headers });
  const okHol = check(holidaysRes, {
    'holidays 200 or 429': (r) => r.status === 200 || r.status === 429
  });
  errorRate.add(!okHol);

  for (const response of [usersRes, calRes, holidaysRes]) {
    rateLimited.add(response.status === 429);
  }

  sleep(0.5);
}
