# Game Backend Service

A REST API for a game backend: player accounts, score submission and global and weekly leaderboards. Built with ASP.NET Core (.NET 10), PostgreSQL and Redis, tested with real containers, shipped through a CI/CD pipeline and running live.

[![ci](https://github.com/Rachit8126/game-backend-service/actions/workflows/ci.yaml/badge.svg)](https://github.com/Rachit8126/game-backend-service/actions/workflows/ci.yaml)

**Live:** https://game-backend-service-tdin.onrender.com ([interactive API docs](https://game-backend-service-tdin.onrender.com/scalar/))

> The live service runs on free tiers (Render, Neon, Upstash). Render sleeps idle services and Neon scales to zero, so the **first request after a quiet period can take 30 to 60 seconds**. Later requests are fast.

## Highlights

- **JWT authentication** with Argon2id password hashing (libsodium) and constant-time checks. Unknown emails take the same time as wrong passwords, so login timing does not reveal which accounts exist.
- **Leaderboards on Redis sorted sets**, with PostgreSQL as the source of truth. If Redis is wiped, an admin endpoint rebuilds it from the database.
- **Rate limiting** per client IP and per user (fixed window and token bucket), correct behind a reverse proxy.
- **Integration tests against real PostgreSQL and Redis** using Testcontainers, not mocks.
- **CI/CD**: every push builds and tests. A merge to `main` builds a container image, applies database migrations, deploys, waits for the new version to be live and runs a smoke test.
- **Structured JSON logs** with trace IDs, health endpoints and a `/version` endpoint that reports the deployed commit.
- **Load tested** with k6: about 10,000 requests per second on one developer machine with 0% errors (see [Performance](#performance), including the caveats).

## Architecture

### System overview

```mermaid
flowchart LR
    Client["Game client / curl / Scalar docs"] -->|HTTPS + JWT| API["ASP.NET Core API<br/>(minimal APIs, .NET 10)"]
    API -->|"EF Core + Npgsql<br/>source of truth"| PG[("PostgreSQL<br/>players, scores")]
    API -->|"StackExchange.Redis<br/>rebuildable copy"| RD[("Redis<br/>sorted sets")]
```

PostgreSQL holds every player and every score. Redis holds only a ranked copy of each player's best score, so leaderboard reads are fast. Redis can be lost and rebuilt, PostgreSQL cannot.

### Request pipeline

```mermaid
flowchart LR
    R[Request] --> FH["Forwarded headers<br/>(real client IP)"]
    FH --> HL[Request logging]
    HL --> EX[Exception handler]
    EX --> AU[Authentication<br/>JWT]
    AU --> RL["Rate limiter<br/>per IP / per user"]
    RL --> AZ[Authorization]
    AZ --> EP[Endpoint]
```

Forwarded headers run first so that logging and rate limiting see the real client IP instead of the proxy's.

### Submitting a score

```mermaid
sequenceDiagram
    participant C as Client
    participant A as API
    participant P as PostgreSQL
    participant R as Redis
    C->>A: POST /scores {"score": 4200} + JWT
    A->>A: validate token, rate limit (token bucket per user)
    A->>P: INSERT score (the record)
    P-->>A: saved
    A->>R: ZADD GT leaderboard:global and weekly key
    Note over A,R: GT keeps only the best score per player
    R-->>A: ok (or failure is logged and ignored)
    A-->>C: 201 Created
```

The database write happens first and is what makes the score real. If the Redis update fails, the API still returns 201 and logs a warning. The leaderboard catches up on the next rebuild. See [design decisions](#design-decisions).

### Data model

```mermaid
erDiagram
    PLAYER ||--o{ SCORE : submits
    PLAYER {
        int Id PK
        citext Username "unique, case-insensitive"
        citext Email "unique, case-insensitive"
        string HashedPassword "Argon2id"
        int Rating
        timestamptz CreatedAt
    }
    SCORE {
        bigint Id PK
        int PlayerId FK
        int Score "0 to 10000"
        timestamptz SubmissionTime "indexed"
    }
```

Redis keys: `leaderboard:global` and `leaderboard:weekly:{ISO year}-W{week}`. Each is a sorted set where the member is the player ID and the score is the best score. Weekly keys expire two weeks after the week starts.

### CI/CD pipeline

```mermaid
flowchart LR
    PR["Pull request / push"] --> BT["build-and-test<br/>restore, build, test<br/>(Testcontainers)"]
    BT --> IMG["docker<br/>build image<br/>tag: commit SHA"]
    IMG -->|only on main| PUSH["push to GHCR"]
    PUSH --> MIG["deploy: apply EF migrations<br/>(migration bundle)"]
    MIG --> HOOK["trigger Render deploy<br/>with the SHA image"]
    HOOK --> WAIT["poll /version until<br/>it reports the new SHA"]
    WAIT --> SMOKE["smoke test:<br/>readiness + login returns 401"]
```

`main` is protected by a ruleset that requires `build-and-test` to pass. The image is tagged with the commit SHA, so every deployment is traceable and can be rolled back by redeploying an earlier SHA. The deploy waits for `/version` to report the new commit, so a green pipeline means the new version is actually serving traffic.

## Quick start (one command)

You need [Docker](https://www.docker.com/products/docker-desktop/) and nothing else.

```bash
git clone https://github.com/Rachit8126/game-backend-service.git
cd game-backend-service
cp .env.example .env
docker compose up --build
```

This starts PostgreSQL, Redis and the API, creates the database tables automatically and serves the API on http://localhost:8080.

- Interactive API docs: http://localhost:8080/scalar/
- Liveness: http://localhost:8080/health-liveness
- Readiness (checks PostgreSQL and Redis): http://localhost:8080/health-readiness

The values in `.env.example` are for local use only. Change the secrets before exposing the service anywhere.

To stop it and delete the local data: `docker compose down -v`.

## Try it with curl

```bash
BASE=http://localhost:8080

# 1. Register
curl -s -X POST $BASE/players/ -H "Content-Type: application/json" \
  -d '{"username":"alice","email":"alice@example.com","password":"correct-horse-battery"}'

# 2. Log in and keep the token
TOKEN=$(curl -s -X POST $BASE/auth/login -H "Content-Type: application/json" \
  -d '{"email":"alice@example.com","password":"correct-horse-battery"}' | sed -E 's/.*"token":"([^"]+)".*/\1/')

# 3. Submit a score (0 to 10000)
curl -s -X POST $BASE/scores/ -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" -d '{"score":4200}'

# 4. Global leaderboard (page and pageSize are optional)
curl -s "$BASE/leaderboards/global?page=1&pageSize=10" -H "Authorization: Bearer $TOKEN"

# 5. Your own rank (rank and score are null if you have not played)
curl -s $BASE/leaderboards/global/me -H "Authorization: Bearer $TOKEN"

# 6. This week's leaderboard and your weekly rank
curl -s $BASE/leaderboards/weekly -H "Authorization: Bearer $TOKEN"
curl -s $BASE/leaderboards/weekly/me -H "Authorization: Bearer $TOKEN"
```

## API reference

| Method | Path | Auth | Purpose |
|---|---|---|---|
| POST | `/players/` | none | Register a player (201, 409 if email or username is taken) |
| POST | `/auth/login` | none | Exchange email and password for a JWT |
| GET | `/players/me` | JWT | Own profile |
| PATCH | `/players/me` | JWT | Update own email or username |
| GET | `/players/{id}` | JWT | Public profile of any player |
| POST | `/scores/` | JWT | Submit a score (201) |
| GET | `/leaderboards/global` | JWT | Global leaderboard, paginated |
| GET | `/leaderboards/weekly` | JWT | Current ISO-week leaderboard, paginated |
| GET | `/leaderboards/global/me` | JWT | Own global rank and best score |
| GET | `/leaderboards/weekly/me` | JWT | Own weekly rank and best score |
| POST | `/admin/leaderboards/rebuild` | `X-Admin-Key` header | Rebuild Redis leaderboards from PostgreSQL |
| GET | `/health-liveness`, `/health-readiness` | none | Probes |
| GET | `/version` | none | Commit SHA of the running build |

Errors use RFC 9457 problem details and include a `traceId` that matches the server logs. The full schema is in the [Scalar docs](https://game-backend-service-tdin.onrender.com/scalar/) and the OpenAPI document at `/openapi/v1.json`.

## Design decisions

| Decision | Why | Trade-off |
|---|---|---|
| PostgreSQL is the record, Redis is a rebuildable copy | Redis is fast for ranking but not durable. Losing it must not lose scores. | Two stores can disagree. The rebuild endpoint repairs it. |
| Write to PostgreSQL first, then Redis. A Redis failure still returns 201 | The score is saved, which is what the player cares about. | A score can be missing from the leaderboard until the next rebuild (no outbox yet). |
| Leaderboard keeps each player's best score (`ZADD ... GT`) | Simple, cheap, and matches how leaderboards are read. | Score history is only in PostgreSQL. |
| Weekly boards use the ISO week from the database timestamp, in UTC | One clock (the database) decides which week a score belongs to. | All players share UTC weeks. |
| Rebuild writes to a temporary key and then `RENAME`s it | Readers never see a half-built leaderboard. | Scores submitted during a rebuild can be missed. |
| Argon2id via libsodium, with a dummy hash for unknown emails | Memory-hard hashing, and equal timing for known and unknown accounts. | Login is deliberately CPU-heavy (so it has the tightest rate limit). |
| Per-IP limits on login, register and admin. Per-user token bucket on scores | Credential stuffing is per IP. Legitimate bursts of scores are per player. | Limits are in memory, so they are per instance (see limitations). |
| Forwarded headers are off by default and enabled by config | Trusting `X-Forwarded-For` is only safe when the app is reachable only through the proxy. | Must be set correctly per environment. |
| Migrations run in CI (EF bundle) in production, and on startup only for local Docker | Several instances racing to migrate is a known hazard. | The local flag must never be set in production. |
| Registration returns 409 for a duplicate email | Simple and honest for a game. | It reveals whether an email is registered (account enumeration). |

## Security

- Passwords: Argon2id (3 iterations, about 19 MiB memory), never logged, never returned.
- JWT: HS256, 60 minute lifetime, issuer, audience, signature and lifetime validated, algorithm pinned.
- Admin endpoint: static key compared in constant time, rate limited.
- Rate limits (per client IP unless noted): login 10 per minute, register 5 per hour, admin 3 per minute, scores a token bucket of 10 with 1 token per 2 seconds per user.
- Configuration is validated at startup (secret length, ports, flags) so a bad deployment fails immediately instead of running half-configured.
- Logs contain no emails, passwords, tokens or admin keys. Failed logins log only the player ID.
- Dependencies are scanned with `dotnet list package --vulnerable --include-transitive`. A High advisory in a transitive package (`Microsoft.Bcl.Cryptography`) was found and fixed by pinning the patched version.

## Testing

```bash
dotnet test GameBackendAPI.slnx
```

Docker must be running. The tests start throwaway PostgreSQL and Redis containers (Testcontainers) with the same major versions as production, apply the real migrations and call the real HTTP pipeline through `WebApplicationFactory`.

- Authentication: register, login, duplicate account, wrong password, missing and invalid tokens.
- Scores and leaderboards: a lower score never replaces a higher one, ranks are ordered, unranked players get null.
- Admin rebuild: a wiped Redis is restored from PostgreSQL.
- Rate limiting: excess logins get 429 with `Retry-After`.
- Hashing, ISO-week and expiry logic, forwarded headers, health checks, `/version` and the OpenAPI document.

CI runs the same suite on every push.

## Performance

Measured with [k6](https://k6.io) (`loadtest/game-api.js`) against the local Docker Compose stack. 20 players, a mixed workload of 40% score submits, 30% global leaderboard reads, 20% own-rank reads and 10% weekly reads.

| Scenario | Users | Requests | Throughput | Errors | p50 | p95 | Max |
|---|---|---|---|---|---|---|---|
| Realistic (1 s think time) | 50 | 7,202 | 43 req/s | 0% | 1.7 ms | 2.6 ms | 22 ms |
| Stress (no think time) | 100 | 1,690,069 | about 10,200 req/s | 0% | 8.2 ms | 13.8 ms | 71 ms |

Per-endpoint p95 in the stress run was between 12.6 and 14.6 ms for all four endpoints, so no single endpoint was the bottleneck.

**Read these numbers carefully.** Everything ran on one machine (AMD Ryzen 7 9700X, 8 cores, 31 GB RAM): the API, PostgreSQL, Redis and k6 itself competed for the same CPU. Rate limits were raised for the test. These are local results, not production capacity, and the free hosting tier will be much slower.

To reproduce (never run this against the live deployment, it would burn the free-tier quotas):

```bash
docker compose -f compose.yaml -f compose.loadtest.yaml up -d --build
k6 run loadtest/game-api.js                       # realistic run
k6 run -e THINK=0 -e VUS=100 loadtest/game-api.js # stress run
```

`compose.loadtest.yaml` sets `RATELIMITING__MULTIPLIER=1000`, which multiplies every rate limit. It defaults to 1 and must stay at 1 in production.

## Observability

- Logs are JSON on stdout outside Development, with UTC timestamps and the request `TraceId` in scope.
- Request logs record method, path, status and duration. Health checks are excluded.
- Events: registration, score submitted, failed login, rate limit rejected, admin key missing or invalid.
- `/health-liveness` only says the process is up. `/health-readiness` also checks PostgreSQL and Redis. Hosting probes use liveness so they do not wake the free databases.
- `/version` returns the commit SHA baked into the image.

## Configuration

Set through environment variables (double underscore for nesting) or user secrets.

| Variable | Required | Purpose |
|---|---|---|
| `POSTGRES__HOST`, `__PORT`, `__DATABASE`, `__USERNAME`, `__PASSWORD` | yes | PostgreSQL connection |
| `POSTGRES__SSLMODE` | no | e.g. `VerifyFull` for hosted databases |
| `REDIS__HOST`, `REDIS__PORT` | yes | Redis connection |
| `REDIS__PASSWORD`, `REDIS__SSL` | no | Hosted Redis |
| `AUTH__KEY` | yes | JWT signing key, at least 32 characters |
| `ADMIN__APIKEY` | yes | Admin key, at least 16 characters |
| `FORWARDEDHEADERS__ENABLED` | no | `true` only behind a trusted reverse proxy |
| `DATABASE__MIGRATEONSTARTUP` | no | `true` applies migrations on startup (local Docker only) |
| `RATELIMITING__MULTIPLIER` | no | Multiplies all rate limits, load tests only |

## Project structure

```
src/GameBackendAPI/
  Endpoints/      HTTP endpoints (Players, Auth, Scores, Leaderboards, Admin)
  Services/       JWT creation, leaderboard rebuild
  Security/       password hashing, auth and admin settings
  RateLimiting/   policies and limiter setup
  Data/ Entities/ Migrations/   EF Core model and schema
  HealthChecks/ Helper/ DTOs/ OpenAPI/ Requests/ (.http files)
tests/GameBackendAPI.Tests/     unit and integration tests (Testcontainers)
loadtest/game-api.js            k6 load test
.github/workflows/ci.yaml       build, test, image, migrate, deploy, smoke test
compose.yaml                    local PostgreSQL + Redis + API
compose.loadtest.yaml           local override for load tests
```

## Known limitations

These are deliberate trade-offs for a single-developer portfolio project.

- **Single instance.** Rate-limit counters live in memory. Running several instances would need shared counters (for example in Redis).
- **PostgreSQL and Redis writes are not atomic.** A score can be saved but missing from Redis if Redis fails at that moment. A transactional outbox would fix this. The rebuild endpoint repairs it, and scores submitted during a rebuild can be missed.
- **Slow failure when dependencies are down.** With PostgreSQL down, requests fail after about 4 seconds (EF retries). With Redis down, a score submit takes about 6 seconds before returning 201. Timeouts and a circuit breaker would improve this.
- **No refresh tokens, email verification, password change or account deletion.** Tokens last 60 minutes.
- **Duplicate emails return 409**, which reveals that an email is registered.
- **Scores are trusted.** There is no anti-cheat, and no idempotency key, so a retried request records the score twice (harmless for a best-score leaderboard, but not for a history).
- **Free-tier hosting.** Cold starts of 30 to 60 seconds, and limited database connections.
- **No rollback job.** To roll back, redeploy an earlier image SHA with the deploy hook.
- **Not tested at scale.** Load results are from one machine, see [Performance](#performance).

## Future work

- Prometheus metrics and dashboards
- A fuller security review (OWASP API Top 10 checklist)
- Transactional outbox for the PostgreSQL to Redis write
- Redis-backed rate limiting for multiple instances
- Refresh tokens, email verification, password change
- Optional matchmaking: a Redis queue ordered by rating, with a background pairing service

## License

MIT, see [LICENSE](LICENSE).
