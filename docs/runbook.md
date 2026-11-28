# Deployment and operations runbook

## Scope

This runbook covers local Compose operation, the prepared Northflank free-hosting topology, and the Azure Bicep topology in `infra/main.bicep`. Azure deployment is supplied as source and **has not been executed or verified** in this environment. Northflank resources are also not live until the apply procedure and public verification below have succeeded. Do not treat template compilation or a dry-run as proof of a working cloud deployment.

## Configuration reference

| Component | Setting | Purpose |
| --- | --- | --- |
| API | `ConnectionStrings__Postgres` | Npgsql connection string |
| API | `Jwt__SigningKey` | At least 32 bytes; production secret |
| API | `Jwt__Issuer`, `Jwt__Audience` | Token validation identities |
| API | `Jwt__AccessTokenMinutes` | Default 15 |
| API | `Jwt__RefreshTokenDays` | Default 7, maximum 30 |
| API | `Cors__AllowedOrigins__0` | Explicit web origin |
| API | `Web__BaseUrl` | Public URL placed in invitation/reset links |
| API | `Database__AutoMigrate` | `false` for controlled production migration |
| API | `Seed__Enabled` | Must be `false` in production |
| API | `DataProtection__KeysDirectory` | Persistent Identity key-ring directory |
| API | `FileStorage__Provider` | `Local` or `AzureBlob` |
| API | `FileStorage__ConnectionString` | Required for `AzureBlob` |
| API | `FileStorage__ContainerName` | Private blob container |
| API | `GrpcNotifications__Address` | Internal HTTP/2 endpoint |
| API | `GrpcNotifications__ApiKey` | Shared gRPC secret |
| API | `EmailOutbox__PollIntervalSeconds` | Default 5 |
| API | `EmailOutbox__BatchSize` | Default 20 |
| API | `EmailOutbox__MaxAttempts` | Default 5 |
| Notifications | `Grpc__ApiKey` | Must exactly match the API value |
| Notifications | `Smtp__Host`, `Smtp__Port` | SMTP destination |
| Notifications | `Smtp__UseStartTls` | STARTTLS negotiation |
| Notifications | `Smtp__Username`, `Smtp__Password` | SMTP authentication |
| Notifications | `Smtp__From` | Envelope/message sender |
| Web | `API_UPSTREAM` | Nginx proxy target; `http://api:8080` locally, HTTPS internal API FQDN in Azure |
| Web | `API_BASE_URL`, `HUB_URL` | Build-time defaults; runtime config uses same-origin paths |

The API trusts forwarded `For`/`Proto` headers. Keep its ingress private and allow only the web proxy/Container Apps environment to reach it. Do not expose the API directly to untrusted clients in this topology.

## Local operations

```bash
cp .env.example .env
docker compose config
docker compose up --build -d
docker compose ps
docker compose logs --tail=100 api notifications web
curl --fail http://localhost:5297/health/ready
node scripts/smoke-api.mjs
node scripts/smoke-grpc.mjs
```

Local uploads and Data Protection keys use `uploads-data` and `dp-keys-data` volumes. PostgreSQL and Seq also use named volumes. Mailpit and Azurite data are development-only.

Stop without deleting data:

```bash
docker compose down
```

`docker compose down --volumes` is destructive and deletes all local data.

## Northflank free-hosting topology

This is a PaaS deployment: Northflank supplies container execution, PostgreSQL, persistent storage, TLS, and routing. No VPS is required because there is no guest operating system to patch or administer. The trade-off is reliance on provider quotas, pricing, build infrastructure, and availability.

The prepared topology uses two services, one addon, and one volume:

- `teamflow-api`: one composite container running the API on port `8080` and Notifications on loopback port `8081`. The API port is VPC-accessible, not public.
- `teamflow-web`: public Nginx/Blazor entry point. `/api/`, `/hubs/`, and `/health/` are proxied to the API so the refresh cookie remains first-party and same-origin.
- `teamflow-postgres`: private PostgreSQL 17 with TLS and external access disabled.
- `teamflow-storage`: persistent `/app/storage` mount for private uploads and Data Protection keys.
- `teamflow-runtime`: API-only secret group. Database, JWT, gRPC, and SMTP values are restricted to services tagged `teamflow-api`; the web service does not inherit them.

### Prerequisites

- A Northflank account with an authenticated CLI context and any required payment-method verification.
- Account-specific confirmation that the Sandbox allowance and quotas cover the selected services, addon, volume, and build usage. Provider allowances can change.
- A Git repository accessible to Northflank, with the branch containing the composite Dockerfile and web Dockerfile.
- SMTP credentials and a verified sender. The configured sender must be authorized by the SMTP provider.

Northflank's current pricing page states that Sandbox is free but requires a valid payment method to help prevent abuse; account-specific allowances still need confirmation in the dashboard ([Northflank pricing](https://northflank.com/pricing)).

### SMTP2GO free option

SMTP2GO's free plan currently allows 1,000 emails/month and 200/day ([free-plan details](https://support.smtp2go.com/hc/en-gb/articles/223087947-Free-Plan)). To prepare its credentials:

1. Create an account and complete any email/phone verification.
2. Under **Sending → SMTP Users**, create an SMTP user and retain its username/password.
3. Verify the sender email address or sender domain in SMTP2GO.
4. Use server `mail.smtp2go.com`, port `2525`, STARTTLS enabled, and the SMTP-user credentials ([SMTP settings](https://support.smtp2go.com/hc/en-gb/articles/223087627-SMTP-Settings)).

Install and authenticate the CLI if needed:

```bash
npm install -g @northflank/cli
northflank login
northflank context ls
```

### Review the plan

The deployment script is dry-run by default and does not call Northflank:

```bash
node deploy/northflank/deploy.mjs
```

It renders the JSON specifications, validates numeric storage fields, and redacts supplied secrets from its output. Review the two compute plans, build plan, storage sizes, repository, branch, and SMTP settings before applying.

### Apply

Set these values in the current shell without committing them:

```bash
export GIT_REPOSITORY_URL='https://github.com/<owner>/<repository>.git'
export GIT_BRANCH='main'
export SMTP_HOST='<smtp-host>'
export SMTP_PORT='2525'
export SMTP_USE_STARTTLS='true'
export SMTP_USERNAME='<smtp-username>'
export SMTP_PASSWORD='<smtp-password>'
export SMTP_FROM='<verified-sender>'

CONFIRM_APPLY=TEAMFLOW_DEPLOY node deploy/northflank/deploy.mjs --apply
```

`JWT_SIGNING_KEY` and `GRPC_API_KEY` are generated cryptographically when omitted and are kept out of logs and files. If supplied, each must contain at least 32 characters. The script refuses duplicate resource names and stops on an unrecognized or uncertain CLI response; inspect Northflank before rerunning after any partial outcome.

Optional sizing and project overrides are `NF_API_PLAN`, `NF_WEB_PLAN`, `NF_POSTGRES_PLAN`, `NF_BUILD_PLAN`, `NF_POSTGRES_STORAGE_MB`, `NF_VOLUME_SIZE_MB`, `NF_PROJECT_ID`, and `NF_VERIFY_TIMEOUT_SECONDS`. Defaults are defined in `deploy/northflank/deploy.mjs`. A deployment plan must not be reused as a build plan.

The script reads the API VPC DNS and public web DNS returned by Northflank, configures the proxy and API link origins, and polls public HTTPS readiness. A successful readiness poll is not functional acceptance: complete the authenticated checklist under **Post-deployment verification** and retain the resulting evidence before calling the deployment complete.

## Azure prerequisites

- Azure subscription and permission to create resource groups, role assignments, VNets, private endpoints, private DNS, ACR, Key Vault, Storage, PostgreSQL flexible server, Container Apps, and Log Analytics.
- Quota for the selected region, including at least three Container Apps replicas in total and one PostgreSQL flexible server.
- Docker and Azure CLI with the Bicep extension.
- A private-network-connected migration host or equivalent path to the private PostgreSQL server.
- An SMTP relay/provider that permits connections from the Container Apps egress IP.
- A custom domain and certificate if email links must use a stable public URL.

The template creates private endpoints for ACR, Storage Blob/Files, and Key Vault. PostgreSQL uses delegated-subnet private access and a private DNS zone. Public access to those data services is disabled.

## Build and publish images

Use the same immutable tag for all three applications:

```bash
export ACR=$(az deployment sub show --query properties.outputs.acrLoginServer.value -o tsv)
export TAG=release-001

az acr build --registry "$ACR" \
  --image "teamflow-api:$TAG" \
  --file src/TeamFlow.Api/Dockerfile .

az acr build --registry "$ACR" \
  --image "teamflow-notifications:$TAG" \
  --file src/TeamFlow.Notifications/Dockerfile .

az acr build --registry "$ACR" \
  --image "teamflow-web:$TAG" \
  --file src/TeamFlow.Web/Dockerfile .
```

The Web image Nginx template requires `API_UPSTREAM`; it defaults to `http://api:8080` for Compose. Bicep overrides it with the internal API HTTPS FQDN. Nginx sends the upstream host and SNI while retaining the public host in application links and forwarded request context.

## Validate and deploy Bicep

```bash
az bicep build --file infra/main.bicep
cp infra/main.parameters.example.json infra/main.parameters.json
# Replace every placeholder with locally generated secrets.
az deployment group validate \
  --resource-group teamflow-prod-rg \
  --template-file infra/main.bicep \
  --parameters infra/main.parameters.json

az deployment group create \
  --resource-group teamflow-prod-rg \
  --template-file infra/main.bicep \
  --parameters infra/main.parameters.json
```

Do not commit `main.parameters.json`. Prefer a secure CI deployment pipeline that retrieves secrets from a protected secret store.

The first deployment uses `webBaseUrl` for API links. Read `webFqdn`/`webUrl` from deployment outputs. If using the default Container Apps hostname, set `webBaseUrl` to that HTTPS URL and redeploy. If using a custom domain:

1. Validate the domain.
2. Create the required DNS TXT record.
3. Add a CNAME pointing the domain to `webFqdn`.
4. Bind the custom domain and managed certificate to the web Container App.
5. Set `webBaseUrl` to the custom HTTPS URL and redeploy.

The Bicep template does not automate custom-domain validation, DNS, or certificate binding.

## Database migration

Bicep creates an empty database and sets `Database__AutoMigrate=false`. From a host with private network access and the repository checked out:

```bash
export ConnectionStrings__Postgres='Host=<postgres-fqdn>;Database=teamflow;Username=teamflowadmin;Password=<secret>;SSL Mode=VerifyFull;Trust Server Certificate=false'

dotnet restore TeamFlow.slnx
dotnet build TeamFlow.slnx -c Release --no-restore

ASPNETCORE_ENVIRONMENT=Production \
ConnectionStrings__Postgres="$ConnectionStrings__Postgres" \
Jwt__SigningKey='<at-least-32-bytes-only-for-startup-validation>' \
dotnet ef database update \
  --configuration Release \
  --project src/TeamFlow.Infrastructure/TeamFlow.Infrastructure.csproj \
  --startup-project src/TeamFlow.Api/TeamFlow.Api.csproj \
  --no-build
```

EF loads API startup configuration; a temporary valid signing key is required even for a migration-only command. Never use development defaults in production.

For controlled release pipelines, pre-generate and review an idempotent migration SQL bundle, run it in a deployment job, then deploy application images. Do not run migration concurrently from multiple API replicas.

## Post-deployment verification

```bash
az containerapp replica list --name <api-app> --resource-group teamflow-prod-rg
az containerapp replica list --name <notifications-app> --resource-group teamflow-prod-rg
az containerapp replica list --name <web-app> --resource-group teamflow-prod-rg
curl --fail https://<web-fqdn>/health/ready
```

Then perform an authenticated browser check:

1. Register a unique user.
2. Create a workspace/project/task.
3. Move a task and add a comment.
4. Invite a second user and accept the invitation.
5. Request password reset and confirm Mailpit/provider delivery.
6. Upload and download a small allowed attachment through the same-origin web route.
7. Queue and download a CSV export.
8. Confirm SignalR updates in two browser sessions.
9. Inspect Container App and Log Analytics logs for exceptions and secret leakage.

Production OpenAPI is disabled by the current Development-only mapping. Do not enable it publicly without an access-control and information-disclosure review.

## Backups and restore

PostgreSQL Bicep enables seven-day point-in-time recovery but no geo-redundancy. Storage has no versioning or soft-delete configured. Before production:

- Choose an RPO/RTO and enable backup/geo-backup where required.
- Test a restore into an isolated server and run application verification.
- Configure blob versioning/soft delete or an independent file backup.
- Back up the `teamflow-dp-keys` Azure File share. Losing it invalidates pending Identity reset/invitation protection flows.
- Store recovery instructions and access ownership outside the application.

## Rollback

### Application

Keep previous image tags in ACR and redeploy Bicep with the previous `imageTag`. Container Apps uses active revision mode `Single`. Verify web/API health and a login after rollback.

### Database

Rolling back application code does not reverse migrations. Only reverse a migration after taking a backup and proving compatibility:

```bash
dotnet ef migrations script \
  20261127214801_SecurityAudit 20261127010000_EmailOutbox \
  --configuration Release \
  --project src/TeamFlow.Infrastructure/TeamFlow.Infrastructure.csproj \
  --startup-project src/TeamFlow.Api/TeamFlow.Api.csproj \
  --no-build
```

Inspect the SQL. Prefer forward fixes for destructive schema changes.

## Secret rotation

- **JWT signing key:** generate a new key, update Key Vault, restart API, and expect existing access tokens to fail. Current code has no multi-key overlap.
- **gRPC key:** update Key Vault, restart Notifications and API in a coordinated maintenance window.
- **SMTP password:** update Key Vault and restart Notifications.
- **PostgreSQL password:** rotate on the server, update the API Container App secret, and verify connectivity before restarting.
- **Storage account key:** rotate the key, redeploy Bicep so both the blob connection secret and Data Protection Azure File mount update, then verify attachment and reset flows.
- **Data Protection keys:** preserve the old keys during rotation; key ring rollover is automatic.

Key Vault secret references are resolved by Container Apps; restart the affected app after updating a secret value.

## Incident procedures

### API unavailable

1. Check Container App revision/replica status and recent logs.
2. Verify `/health/ready` through the web proxy.
3. Check PostgreSQL private DNS, private endpoint, server health, and connection credentials.
4. Check Key Vault/ACR private endpoint resolution if a revision cannot start.
5. Roll back to the last known image if the failure followed a release.

### Invitations/reset email not arriving

1. Check `OutboxEmails` for pending/failed rows and the Notifications replica.
2. Check Notifications SMTP logs without printing credentials or message tokens.
3. Confirm SMTP host, port, STARTTLS setting, sender authorization, and egress IP allowlist.
4. Verify gRPC key equality and internal FQDN reachability.
5. Retry only after fixing the cause. Delivery is at-least-once, so duplicates are possible.

### Suspected refresh-token theft

1. Inspect `SecurityEvents` for refresh reuse and related session revocations.
2. Confirm the user can log in again and all old refresh sessions are rejected.
3. Rotate JWT signing key if broader token compromise is suspected.
4. Preserve audit evidence and follow incident/privacy policy. Access JWTs remain valid until expiry unless the signing key is rotated.

### Export remains queued

The execution queue is in memory. On restart, existing `Queued`/`Processing` records are not automatically recovered. Mark stale rows as failed through an audited database operation and ask the user to submit a new export. Implement a durable queue before relying on export SLAs.

### Security audit concerns

`SecurityEvents` is not database-enforced immutable. Preserve logs and backups, restrict application database roles, and add an insert-only trigger/role in production. Do not purge evidence during an active incident.

## Known operational limits

- One API replica is the safe default; SignalR has no backplane and export work is local to the process.
- Rate limits are per process, not globally coordinated.
- Email outbox is at-least-once.
- `SecurityEvents` is append-only by application convention.
- There is no platform administrator or automated cross-tenant support tooling.
- There is no OpenTelemetry exporter, WAF, or automated alert rule in Bicep.
- Azure deployment, Northflank deployment, account-specific free-tier quota/cost, SMTP provider behavior, Azure Blob behavior, private DNS, NAT attachment, custom domains, and restore procedures remain unverified.
