# Security model

## Trust boundaries

- The browser is untrusted. It may alter headers, client state, return URLs, drag/drop requests, and uploaded bytes.
- `X-Workspace-Id` is a selector, not proof of membership.
- PostgreSQL is authoritative for tenant ownership, membership, state transitions, and concurrency.
- The Notifications gRPC service is an internal trust boundary protected by a shared API key.
- SMTP credentials belong only to Notifications. Database and blob credentials belong only to server-side components.
- Access tokens, refresh cookies, reset tokens, invitation tokens, SMTP credentials, and gRPC keys are secrets and must not appear in logs, screenshots, exports, or source control.

## Tenant isolation

Every tenant-owned entity has `WorkspaceId`. EF Core applies soft-delete and tenant query filters. Before a request reaches a handler:

1. JWT authentication identifies the user.
2. Middleware captures the requested workspace header.
3. Membership resolution requires an active membership for that exact user/workspace pair.
4. Validated workspace and role are stored in request-scoped `TenantContext`.
5. Query filters constrain normal queries.
6. Handlers validate project/task/workspace relationships and role permissions.

`IgnoreQueryFilters()` is limited to explicit identity/session flows such as invitation acceptance, refresh-token lookup, and background recovery. A request cannot become authorized by supplying another workspace's GUID.

SignalR repeats membership and project-workspace validation before joining a project group. Exports repeat membership validation when work executes.

## Roles

| Capability | Owner | Admin | Member | Read Only |
| --- | --- | --- | --- | --- |
| View workspace projects/tasks | Yes | Yes | Yes | Yes |
| Create/edit/archive projects | Yes | Yes | Yes | No |
| Create/edit/move/assign tasks | Yes | Yes | Yes | No |
| Comment or upload attachment | Yes | Yes | Yes | No |
| Export workspace tasks | Yes | Yes | Yes | Yes |
| Invite members | Yes | Yes | No | No |
| Change non-owner role | Yes | Yes | No | No |
| Remove non-owner member | Yes | Yes | No | No |
| Remove/demote owner | Protected | Protected | No | No |

There is no separate project membership model and no platform-wide administrator.

## Authentication and sessions

- Passwords use ASP.NET Identity hashing, a 12-character minimum, complexity requirements, five-failure lockout, and a 15-minute lockout.
- Registration currently sets `EmailConfirmed = true`; email verification is not implemented.
- Access tokens are HMAC-SHA256 JWTs with issuer, audience, lifetime, subject, email, display name, and JWT ID validation.
- Access tokens are short-lived and held only in browser memory, never `localStorage`.
- Refresh tokens are random opaque values. Only SHA-256 hashes are stored.
- The refresh cookie is `HttpOnly`, `SameSite=Strict`, scoped to `/api/auth`, and `Secure` in Production.
- Refresh rotation is serialized with a PostgreSQL row lock.
- Reusing a revoked token revokes all active refresh sessions for that user.
- Logout revokes the presented refresh session and clears the cookie.
- Password reset revokes active refresh sessions.
- Refresh lifetime comes from `Jwt:RefreshTokenDays`.

**Residual risk:** logout, reset, and refresh-session revocation do not immediately invalidate already issued JWTs. They remain usable until expiry. Immediate revocation requires an access-token denylist or server-side session check.

## Password reset and invitations

Password reset uses Identity's protected token provider. The raw reset token appears only in the email link; it is not persisted as a reusable database token. Development mode returns the token for local testing. Production returns a non-enumerating accepted response and sends email through the outbox.

Invitation tokens are random, stored as SHA-256 hashes, expire, and are bound to the invited email and workspace. Acceptance requires authentication and creates an active membership.

## Authorization and HTTP behavior

- Missing/invalid JWT: `401`.
- Authenticated but insufficient permission or invalid workspace selector: `403`.
- Missing resource: `404`.
- Validation errors: ProblemDetails with field errors.
- Optimistic concurrency conflict: `409`.
- Auth endpoint fixed window: five requests per minute, no queue, `429` on rejection.

Return URLs accept only local absolute paths beginning with a single `/`; protocol-relative external URLs are rejected.

## Audit and logs

Two audit models serve different purposes:

- `ActivityLogs`: tenant business actions such as project, task, comment, invitation, membership, and attachment changes.
- `SecurityEvents`: authentication/security outcomes such as login failure, lockout, refresh reuse, logout, and password reset.

Security events store event type, outcome, optional user ID, IP, and bounded user agent. They do not intentionally store passwords, JWTs, raw refresh/reset/invitation tokens, or email addresses. Unknown-user login attempts use a null user ID.

`SecurityEvents` is append-oriented by application convention. Production operators should enforce insert-only database permissions or triggers and define retention/privacy policy.

Serilog uses structured properties. Do not log request bodies on auth routes. Proxy/access logs must redact `access_token`, cookies, authorization headers, reset/invitation query values, and gRPC metadata.

## Realtime

The browser supplies the JWT in `access_token` only for `/hubs/board`. This is necessary because WebSocket browser APIs cannot set arbitrary authorization headers. The token is short-lived, but URLs can leak through proxy logs, browser history, and monitoring. Redact query strings and prefer a tightly controlled same-origin route.

SignalR is not a backplane. Multi-replica API deployments require sticky sessions or a supported backplane before claiming scale-out correctness.

## Files and exports

Uploads are limited to 10 MB and an allowlist of PNG, JPEG, GIF, PDF, TXT, CSV, DOCX, XLSX, and ZIP. Content type and file signature are checked. Storage uses generated names and a root-boundary check. Metadata and download authorization remain tenant-aware.

Blob containers must be private. Azure Blob configuration compiles and has unit coverage, but live Azure/Azurite behavior is unverified.

CSV exports neutralize formula-leading cells. Export files are scoped to both workspace and requesting user. Job execution revalidates current membership.

## Email and gRPC

The API calls `teamflow.email.v1.EmailService/Send` over internal HTTP/2 prior knowledge. `x-teamflow-api-key` is mandatory and compared with constant-time equality. Missing and invalid keys return gRPC `Unauthenticated` (`16`). The service bounds recipient, subject, and body lengths and maps SMTP failures to gRPC `Internal`.

The email outbox provides retries, leases, stale-claim recovery, and exponential backoff. It is at-least-once: an SMTP success followed by a database failure can produce duplicate mail.

## Secrets and transport

- Use TLS at the public edge and for PostgreSQL.
- Store production secrets in Key Vault or an equivalent managed secret store.
- Never use the checked-in development defaults in production.
- Rotate JWT keys with a planned overlap; current code has a single signing key and no key ring.
- Rotate the gRPC key on both API and Notifications together.
- Keep Notifications and PostgreSQL/Blob endpoints private.
- Restrict CORS to explicit web origins and retain credentials only for those origins.
- Configure proxy/container log redaction before production.

## Production hardening checklist

- [ ] Replace all development credentials and seed accounts.
- [ ] Implement email verification.
- [ ] Add immediate access-token revocation or short enough expiry with documented residual risk.
- [ ] Add durable export queue, stuck-job recovery, and SignalR backplane before scaling API replicas.
- [ ] Enforce insert-only security audit storage and retention policy.
- [ ] Verify Azure private Blob upload/download and private PostgreSQL connectivity.
- [ ] Configure WAF/rate limits, alerting, backup restore drills, and incident ownership.
- [ ] Add OpenTelemetry tracing and metrics.
- [ ] Review SameSite cookie behavior behind the chosen custom domain/proxy.
- [ ] Threat-model tenant isolation and perform an independent penetration test.
