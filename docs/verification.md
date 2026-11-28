# Verification report

Verified locally on 2026-11-28 against the final source tree. Counts below are observed results, not estimates.

## Automated quality gates

| Gate | Result | Evidence |
| --- | --- | --- |
| Release solution restore/build | Passed, 0 warnings, 0 errors | `dotnet build TeamFlow.slnx -c Release --no-restore` |
| EF Core pending-model check | Passed; no model changes since the last migration | `dotnet ef migrations has-pending-model-changes --configuration Release --no-build` |
| Unit tests | 33/33 passed | Linux `teamflow-tests:latest` image |
| bUnit component tests | 9/9 passed | Linux `teamflow-tests:latest` image |
| PostgreSQL integration tests | 20/20 passed | PostgreSQL 17 disposable database on the Compose network |
| Playwright browser tests | 14/14 passed across final-source runs: 13 production-shape + 1 Development password reset | Chromium through the same-origin proxy; Development reset used the Development API |
| API smoke | Passed | Health, tenant denial, invitation/reset email, refresh rotation, reuse revocation |
| gRPC smoke | Passed | Missing/invalid key rejection and authenticated Mailpit delivery |
| Nginx configuration | Passed | `nginx -t` inside the running web container |
| Same-origin readiness | Passed | `GET http://localhost:8080/health/ready` returned healthy |
| MudBlazor stylesheet | Passed | `_content/MudBlazor/MudBlazor.min.css` returned HTTP 200 through Nginx |
| Runtime configuration caching | Passed | `runtime-config.js` returned `Cache-Control: no-store, must-revalidate` |
| Composite restart/persistence | Passed | Clean shutdown exit 0; API ready; Notifications healthy; refresh session, attachment, Data Protection key, and WebSocket upgrade survived restart |
| Production login UI | Passed in a real browser | Blank credentials; no demo accounts or demo password; reset-link wording visible; normal sign-in reached Projects |
| Northflank deployment dry-run | Passed; no resources created | `node --check deploy/northflank/deploy.mjs` and default dry-run |
| Azure Bicep compilation | Passed without warnings or errors | Compiled template at `artifacts/evidence/main.json` |

The host Release build used SDK `10.0.401`. Linux test containers resolved SDK `10.0.15`. Integration and component tests ran in Linux because Windows Application Control blocked locally built integration assemblies and `AngleSharp.Css.dll` in earlier host attempts; endpoint protection was not disabled.

## Production-shape verification

The final production-shape run used the composite API + Notifications image behind the Nginx/Blazor image, PostgreSQL 17, local private storage, Production configuration, and the same-origin refresh-cookie path. The 13 passing scenarios excluded only `Password_reset_completes`, because Production intentionally does not return a reset token. That scenario passed separately against the Development API with the final UI selector.

Observed browser checks on the Production build confirmed that both login fields start empty, the development demo accounts and demo password are absent, “Send reset link” appears after selecting “Forgot password?”, and a valid account can still sign in and reach Projects.

## Browser coverage

The passing Playwright suite covers:

- Safe local return URLs and rejection of external redirect targets.
- Workspace switching and project editing.
- Project/task creation, Kanban pointer drag/drop, comments, and sign-out.
- Two-browser realtime task updates.
- Optimistic concurrency conflict handling and rollback.
- Invitation acceptance, role changes, read-only enforcement, and member removal.
- Password reset and old-password rejection.
- Private attachment upload/download with byte-for-byte content verification.
- Background CSV export completion and download.
- Full demo capture with screenshots and WebM video.

## Captured evidence

- [Projects dashboard](../artifacts/evidence/production-shape/01-projects.png)
- [Kanban board](../artifacts/evidence/production-shape/02-kanban-board.png)
- [Task collaboration](../artifacts/evidence/production-shape/03-task-collaboration.png)
- [Activity audit](../artifacts/evidence/production-shape/04-activity-audit.png)
- [Background export](../artifacts/evidence/production-shape/05-background-export.png)
- [Production login hardening](../artifacts/evidence/production-shape/06-production-login.png)
- [Demo recording](../artifacts/evidence/production-shape/teamflow-demo.webm)
- [Compiled Azure template](../artifacts/evidence/main.json)
- [Focused security-audit migration SQL](../artifacts/evidence/security-audit.sql)

The screenshots and recording were regenerated after the logo and graphite/teal/violet theme integration. The five workflow screenshots and recording are 1440×900; the full-page login capture is 1440×964 and confirms blank credentials with no development demo accounts. The browser evidence was visually inspected after capture.

## Reproduce the main gates

```bash
dotnet restore TeamFlow.slnx
dotnet build TeamFlow.slnx -c Release --no-restore

docker build -f tests/Dockerfile -t teamflow-tests:latest .
docker run --rm teamflow-tests:latest tests/TeamFlow.UnitTests/TeamFlow.UnitTests.csproj -c Release --no-restore
docker run --rm teamflow-tests:latest tests/TeamFlow.Web.Tests/TeamFlow.Web.Tests.csproj -c Release --no-restore

docker compose up --build -d
docker build -f tests/Dockerfile.e2e -t teamflow-e2e:latest .
node scripts/smoke-api.mjs
node scripts/smoke-grpc.mjs
```

See [BUILD_GUIDE.md](BUILD_GUIDE.md) for integration-database and Docker Desktop networking variants.

## Not verified

The following are implemented or documented but were **not** exercised end-to-end in this environment:

- Northflank account quota/payment verification, resource creation, and a public deployment URL. The deployment script passed dry-run only; no cloud resources were created.
- Azure deployment, `az deployment group validate`, private endpoints/DNS, NAT attachment, managed identities, and custom domains.
- Live Azure Blob or Azurite attachment/export behavior. Local private storage is verified; Azure configuration and unit validation are verified.
- A production SMTP provider. MailKit delivery was verified against Mailpit only.
- GitHub Actions execution. The workflow is present but this workspace has no Git remote/CI run.
- Production backup/restore, secret rotation, load testing, failover, and multi-replica SignalR behavior.

## Known product limitations

- Registration auto-confirms email addresses; email verification is not implemented.
- Access tokens remain valid until expiry after logout/reset; there is no immediate access-token denylist.
- Export job records are durable, but the processing queue is in memory and has no automatic stuck-job recovery.
- Email delivery is at-least-once and may duplicate after an ambiguous SMTP failure.
- API versioning is documented but not implemented as routing middleware.
- SignalR uses a short-lived `access_token` query string and requires proxy/log redaction.
- Permissions are workspace-role based, not per-project ACLs; there is no platform administrator.
- Security events are append-oriented by application convention, not database-enforced immutable records.
- There is no OpenTelemetry exporter or SignalR backplane.
