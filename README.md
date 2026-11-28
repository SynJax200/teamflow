# TeamFlow Enterprise

TeamFlow is a multi-tenant project and workforce-management SaaS reference application. It combines workspace membership, project planning, Kanban execution, comments, private attachments, realtime notifications, asynchronous CSV exports, email delivery, and security auditing.

## Implemented

- ASP.NET Core API on .NET 10 with EF Core, PostgreSQL, ASP.NET Identity, JWT access tokens, rotating refresh cookies, and session reuse detection.
- Server-enforced tenant isolation and Owner/Admin/Member/Read Only workspace roles.
- Blazor WebAssembly and MudBlazor UI for authentication, workspaces, members, projects, Kanban boards, task details, activity, notifications, and exports.
- SignalR project groups with membership revalidation.
- Transactional email outbox delivered through authenticated gRPC and MailKit/SMTP.
- Private local, PostgreSQL, or Azure Blob attachment storage, generated storage names, file-signature checks, and a 10 MB limit.
- Durable export job records with an in-memory processing queue and execution-time membership validation.
- Structured Serilog logs, Seq sink, PostgreSQL readiness health check, ProblemDetails, fixed-window auth rate limiting, and Development OpenAPI.
- Unit, bUnit, PostgreSQL integration, Playwright E2E, security, concurrency, and reliability tests.
- Docker Compose, GitHub Actions, deployment documentation, a card-free Render + Neon Blueprint, Northflank specifications, and Azure Bicep infrastructure.

## Repository map

| Path | Purpose |
| --- | --- |
| `src/TeamFlow.Domain` | Entities, enums, invariants, and domain exceptions |
| `src/TeamFlow.Contracts` | API DTOs and gRPC protobuf contracts |
| `src/TeamFlow.Application` | CQRS handlers, validators, and abstractions |
| `src/TeamFlow.Infrastructure` | EF Core, storage, notifications, exports, workers, and identity |
| `src/TeamFlow.Api` | HTTP API, SignalR hub, authentication, health, and background services |
| `src/TeamFlow.Notifications` | Authenticated gRPC email service and SMTP sender |
| `src/TeamFlow.Web` | Blazor WebAssembly client and Nginx reverse proxy |
| `tests` | Unit, bUnit, integration, and E2E tests |
| `scripts` | Repeatable live API and gRPC smoke checks |
| `docs` | Architecture, security, ADRs, API guide, runbook, and evidence |
| `infra` | Azure Bicep deployment template |
| `deploy/northflank` | Dry-run-first PaaS deployment specifications and script |
| `deploy/render` | Single-container card-free Render runtime and Nginx configuration |
| `render.yaml` | Render Free Blueprint; Neon connection and SMTP values are entered securely |
| `.github/workflows` | Continuous integration and E2E workflow |

## Quick start with Docker Compose

Prerequisites: Docker with Compose and Node.js 20 or later for smoke scripts.

```bash
cp .env.example .env
# Replace every placeholder in .env before exposing the app beyond localhost.
docker compose up --build -d
```

Open:

| Service | Local address |
| --- | --- |
| Blazor web | http://localhost:8080 |
| API | http://localhost:5297 |
| API health | http://localhost:5297/health/ready |
| Development OpenAPI | http://localhost:5297/openapi/v1.json |
| Mailpit UI | http://localhost:8025 |
| Seq UI | http://localhost:5341 |
| Azurite Blob | http://localhost:10000 |

Development seed accounts are `alice@teamflow.dev`, `bob@teamflow.dev`, `dave@teamflow.dev`, and `charlie@teamflow.dev`. Their default password is `LocalDevOnly!123`. These credentials are for local development only.

The API applies EF Core migrations and development seed data automatically. Set `Database__AutoMigrate=false` in controlled environments and run migrations as a separate deployment step.

## Live smoke checks

With Compose running:

```bash
node scripts/smoke-api.mjs
node scripts/smoke-grpc.mjs
```

The API smoke verifies health, tenant denial, invitation/reset outbox delivery, refresh rotation, and reuse revocation. The gRPC smoke verifies missing and invalid API-key rejection plus authenticated SMTP delivery to Mailpit.

## Build and tests

See [docs/BUILD_GUIDE.md](docs/BUILD_GUIDE.md) for exact commands.

```bash
dotnet restore TeamFlow.slnx
dotnet build TeamFlow.slnx -c Release --no-restore
dotnet test tests/TeamFlow.UnitTests/TeamFlow.UnitTests.csproj -c Release --no-build
dotnet test tests/TeamFlow.Web.Tests/TeamFlow.Web.Tests.csproj -c Release --no-build
dotnet test tests/TeamFlow.IntegrationTests/TeamFlow.IntegrationTests.csproj -c Release --no-build
```

Integration tests require Docker when `TEAMFLOW_TEST_POSTGRES_CONNECTION` is not set. On Windows hosts where Application Control blocks locally built test assemblies, use the Linux test image described in the build guide.

The Playwright suite starts from a running Compose stack. Demo capture writes screenshots and a WebM recording to the configured evidence directory.

## Documentation

- [Architecture and ERD](docs/architecture.md)
- [Security model](docs/security-model.md)
- [API and versioning guide](docs/api.md)
- [Build and test guide](docs/BUILD_GUIDE.md)
- [Deployment and operations runbook](docs/runbook.md)
- [Verification evidence](docs/verification.md)
- [ADR 001: multitenancy](docs/adr-001-multitenancy-strategy.md)
- [ADR 002: browser authentication](docs/adr-002-browser-authentication.md)
- [ADR 003: API style](docs/adr-003-api-style.md)
- [ADR 004: notification boundary](docs/adr-004-notification-boundary.md)

## Important limitations

- Email verification is not implemented; registration currently auto-confirms the address.
- Access tokens remain usable until their short expiry after logout, password reset, or session revocation. There is no access-token denylist.
- Export execution uses an in-memory queue. Job records survive restarts, but queued work can be lost and stuck jobs are not automatically recovered.
- The email outbox is at-least-once and can duplicate delivery after an ambiguous SMTP failure.
- API versioning is documented but not implemented as a routing package.
- SignalR accepts its short-lived token through the `access_token` query string; proxies and access logs must redact it.
- Workspace permissions are not separate per-project permissions, and there is no platform-wide administrator.
- `SecurityEvents` is append-oriented by application convention, not by a database immutability trigger.
- Local storage and Mailpit are development providers. Azure Blob compiles and is configuration-tested, but live Azure/Azurite end-to-end behavior and Azure deployment remain unverified.
- The supplied Azure Bicep and Northflank specifications are deployment-ready source, not evidence of a successful cloud deployment. The Render Blueprint is also source until a public URL passes the verification checklist.
- The card-free Render topology uses Neon for durable application records, file bytes, and Data Protection keys. Its free instance still spins down when idle and is not production-grade.
- The Northflank composite topology uses local persistent storage for uploads and Data Protection keys; backup/restore and account-specific free-tier quota/cost still require operational verification.
