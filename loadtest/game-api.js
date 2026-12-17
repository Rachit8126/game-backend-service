// Load test for the Game Backend API.
//
// Run against the LOCAL Compose stack with the load-test override ONLY
// (never against the live Render/Neon/Upstash deployment):
//
//   docker compose -f compose.yaml -f compose.loadtest.yaml up -d --build
//   .\tools\k6\k6.exe run loadtest\game-api.js
//
// Smoke run (1 user, 10 s):  k6 run -e SMOKE=1 loadtest\game-api.js
// Stress (no think time):    k6 run -e THINK=0 -e VUS=100 loadtest\game-api.js
// Other host:                k6 run -e BASE_URL=http://host:8080 loadtest\game-api.js

import http from 'k6/http';
import { check, sleep } from 'k6';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080';
const PLAYER_COUNT = 20;
const JSON_HEADERS = { 'Content-Type': 'application/json' };

// Smoke = prove the script works. Default = the real load shape.
const smoke = __ENV.SMOKE === '1';

// Think time in seconds between actions. THINK=0 turns this into a stress test
// (every virtual user fires requests back to back) to find peak throughput.
const THINK = Number(__ENV.THINK ?? 1);
// Peak virtual users for the hold stage.
const VUS = Number(__ENV.VUS ?? 50);

export const options = smoke
  ? { vus: 1, duration: '10s' }
  : {
      stages: [
        { duration: '30s', target: VUS }, // ramp up
        { duration: '2m', target: VUS },  // hold
        { duration: '15s', target: 0 },  // ramp down
      ],
      thresholds: {
        http_req_failed: ['rate<0.01'],    // under 1% errors
        http_req_duration: ['p(95)<500'],  // p95 under 500 ms
        checks: ['rate>0.99'],
        // Per-endpoint thresholds so the summary reports each endpoint on its own.
        'http_req_duration{name:POST /scores}': ['p(95)<500'],
        'http_req_duration{name:GET /leaderboards/global}': ['p(95)<500'],
        'http_req_duration{name:GET /leaderboards/global/me}': ['p(95)<500'],
        'http_req_duration{name:GET /leaderboards/weekly}': ['p(95)<500'],
      },
    };

// Runs once before the load. Registers players and logs each in once.
// Login uses Argon2id (slow on purpose), so it is not part of the main loop.
export function setup() {
  const runId = Date.now();
  const players = [];

  for (let i = 0; i < PLAYER_COUNT; i++) {
    const email = `k6_${runId}_${i}@example.com`;
    const password = 'LoadTest-Password-1';
    const username = `k6_${runId}_${i}`;

    const reg = http.post(
      `${BASE_URL}/players/`,
      JSON.stringify({ email, password, username }),
      { headers: JSON_HEADERS }
    );
    check(reg, { 'setup: register is 201': (r) => r.status === 201 });

    const login = http.post(
      `${BASE_URL}/auth/login`,
      JSON.stringify({ email, password }),
      { headers: JSON_HEADERS }
    );
    check(login, { 'setup: login is 200': (r) => r.status === 200 });

    const token = login.json().token;

    // Give every player one score so the leaderboards are not empty.
    http.post(
      `${BASE_URL}/scores/`,
      JSON.stringify({ score: randomScore() }),
      { headers: authHeaders(token) }
    );

    players.push({ token });
  }

  return { players };
}

// Runs in a loop for every virtual user.
export default function (data) {
  // Each virtual user keeps one player for the whole test.
  const player = data.players[(__VU - 1) % data.players.length];
  const headers = authHeaders(player.token);

  // Weighted random mix: 40% submit, 30% global, 20% my rank, 10% weekly.
  const roll = Math.random();

  if (roll < 0.4) {
    const res = http.post(
      `${BASE_URL}/scores/`,
      JSON.stringify({ score: randomScore() }),
      { headers, tags: { name: 'POST /scores' } }
    );
    check(res, { 'submit score is 201': (r) => r.status === 201 });
  } else if (roll < 0.7) {
    const res = http.get(`${BASE_URL}/leaderboards/global`, {
      headers,
      tags: { name: 'GET /leaderboards/global' },
    });
    check(res, { 'global leaderboard is 200': (r) => r.status === 200 });
  } else if (roll < 0.9) {
    const res = http.get(`${BASE_URL}/leaderboards/global/me`, {
      headers,
      tags: { name: 'GET /leaderboards/global/me' },
    });
    check(res, { 'my rank is 200': (r) => r.status === 200 });
  } else {
    const res = http.get(`${BASE_URL}/leaderboards/weekly`, {
      headers,
      tags: { name: 'GET /leaderboards/weekly' },
    });
    check(res, { 'weekly leaderboard is 200': (r) => r.status === 200 });
  }

  if (THINK > 0) {
    sleep(THINK); // think time: a real player does not fire requests back to back
  }
}

function authHeaders(token) {
  return {
    'Content-Type': 'application/json',
    Authorization: `Bearer ${token}`,
  };
}

function randomScore() {
  return Math.floor(Math.random() * 10001); // 0..10000, the API's valid range
}
