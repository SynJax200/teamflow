# Build and test guide

## Toolchain

- .NET SDK requested by `global.json`: `10.0.401` with `latestFeature` roll-forward.
- Linux SDK containers currently resolve a later 10.0 feature band.
- PostgreSQL 17.
- Node.js 20+ for live smoke scripts.
- Docker Compose for the full local stack.
- Playwright Chromium for E2E tests.

```bash
dotnet --info
node --version
docker --version
docker compose version
```

## Restore, build, and EF validation

```bash
dotnet tool restore
dotnet restore TeamFlow.slnx
dotnet build TeamFlow.slnx -c Release --no-restore
dotnet ef migrations has-pending-model-changes \
  --configuration Release \
  --project src/TeamFlow.Infrastructure/TeamFlow.Infrastructure.csproj \
  --startup-project src/TeamFlow.Api/TeamFlow.Api.csproj \
  --no-build
```

Always pass `--configuration Release` when using `--no-build`; otherwise EF can inspect stale Debug binaries. For a clean SDK container on Git Bash, disable MSYS path conversion for the bind mount:

```bash
MSYS_NO_PATHCONV=1 docker run --rm \
  -v "C:/Users/sanas/Documents/Qoder/2026-11-27/92336d9d:/src" \
  -w /src mcr.microsoft.com/dotnet/sdk:10.0 bash -lc \
  'dotnet tool restore && dotnet restore TeamFlow.slnx && dotnet build TeamFlow.slnx -c Release --no-restore'
```

## Migrations

The original `InitialCreate` and `EmailOutbox` migrations remain the schema baseline. `SecurityAudit` adds only `SecurityEvents`, its foreign key, and two indexes. `PostgresPersistence` adds the PostgreSQL file-content and Data Protection key tables. The current model snapshot and migration designers are checked in.

Generate SQL for that focused upgrade:

```bash
dotnet ef migrations script \
  20261127010000_EmailOutbox 20261127214801_SecurityAudit \
  --configuration Release \
  --project src/TeamFlow.Infrastructure/TeamFlow.Infrastructure.csproj \
  --startup-project src/TeamFlow.Api/TeamFlow.Api.csproj \
  --no-build \
  --output artifacts/evidence/security-audit.sql
```

Inspect generated SQL before production use. A script starting at the final migration is empty by design because there are no later operations.

## Test tiers

| Project | Coverage | Runtime dependency |
| --- | --- | --- |
| `TeamFlow.UnitTests` | Domain rules, storage boundaries, concurrency tokens, CSV safety | None |
| `TeamFlow.Web.Tests` | bUnit component behavior and API stubs | None |
| `TeamFlow.IntegrationTests` | Real PostgreSQL, Identity, tenancy, auth, SignalR, files, exports, background email | Docker or external PostgreSQL |
| `TeamFlow.E2E` | Chromium UI, drag/drop, two-browser realtime, invitations, reset, attachments, exports | Running Compose stack and Playwright browser |

### Linux test image

The image contains the unit, bUnit, and integration projects.

```bash
docker build -f tests/Dockerfile -t teamflow-tests:latest .

docker run --rm teamflow-tests:latest \
  tests/TeamFlow.UnitTests/TeamFlow.UnitTests.csproj \
  -c Release --no-restore

docker run --rm teamflow-tests:latest \
  tests/TeamFlow.Web.Tests/TeamFlow.Web.Tests.csproj \
  -c Release --no-restore

docker run --rm teamflow-tests:latest \
  tests/TeamFlow.IntegrationTests/TeamFlow.IntegrationTests.csproj \
  -c Release --no-restore
```

The default integration run launches a Testcontainers PostgreSQL instance and therefore needs access to a Docker daemon. To use an existing database, set `TEAMFLOW_TEST_POSTGRES_CONNECTION` to a connection string for a disposable database. Tests apply all migrations and seed data.

### E2E image

Start the current application stack first, then:

```bash
docker compose up --build -d
docker build -f tests/Dockerfile.e2e -t teamflow-e2e:latest .
docker run --rm --network host \
  -e TEAMFLOW_E2E_BASE_URL=http://localhost:8080 \
  -e TEAMFLOW_E2E_API_BASE_URL=http://localhost:5297 \
  -e TEAMFLOW_E2E_EVIDENCE_DIR=/evidence \
  -v "$PWD/artifacts/evidence:/evidence" \
  teamflow-e2e:latest
```

On Docker Desktop without host networking support, use `--add-host=host.docker.internal:host-gateway` and `host.docker.internal` URLs. The test suite creates isolated users, workspaces, projects, tasks, invitations, attachments, and exports.

## Live smoke checks

```bash
node scripts/smoke-api.mjs
node scripts/smoke-grpc.mjs
```

Useful overrides:

- `API_BASE_URL`
- `GRPC_BASE_URL`
- `MAILPIT_BASE_URL`
- `NOTIFICATION_GRPC_API_KEY`

## Troubleshooting

### Windows Application Control blocks test executables

Run tests in the Linux test image. Do not disable endpoint protection or signing checks as a workaround.

### `Microsoft.EntityFrameworkCore.Design.dll` is missing in a fresh container

Run `dotnet restore` and `dotnet build` in the same container before invoking EF. The design-time package comes from the startup project's restored assets.

### EF reports model drift after source changes

Use a non-incremental Release build, then rerun the pending-model command with `--configuration Release --no-build`.

### gRPC negotiation fails

The local service uses HTTP/2 prior knowledge on an internal plaintext connection. Verify `GrpcNotifications__Address`, `GrpcNotifications__ApiKey`, and the notification service health. Do not expose this endpoint publicly.

### Login works but refresh fails

Confirm requests include credentials and reach the same origin as `/api/auth`. The refresh cookie is `HttpOnly`, `SameSite=Strict`, and scoped to `/api/auth`; cross-site browser deployments will not send it.

### SMTP or Blob operations fail

Check Mailpit/notification health, SMTP environment variables, and the selected storage provider. Local storage uses a persistent Compose volume; Azure Blob requires a private container and a valid connection string.
