# ADR 002: Browser authentication and session storage

## Status

Accepted

## Context

A Blazor WebAssembly SPA needs an API access strategy while limiting token theft through persistent browser storage. Refresh requests need CSRF resistance and predictable same-origin behavior.

## Decision

- Issue short-lived JWT access tokens and keep them only in memory.
- Store a random refresh token only as a SHA-256 hash in PostgreSQL.
- Return the raw refresh token in an `HttpOnly`, `SameSite=Strict`, `Secure`-in-Production cookie scoped to `/api/auth`.
- Rotate refresh tokens on every use.
- Serialize refresh requests with a PostgreSQL row lock.
- Treat reuse of a revoked token as compromise and revoke all active refresh sessions for that user.
- Serve Blazor and API behind one origin in the supplied Nginx/Container Apps topology.

SignalR uses the `access_token` query string only on `/hubs/board` because browser WebSocket APIs cannot set an Authorization header.

## Consequences

### Positive

- Persistent XSS cannot directly read the refresh cookie.
- Refresh-token database compromise does not reveal usable raw tokens.
- Rotation and reuse detection limit replay.
- Same-origin proxy routing preserves the refresh cookie without cross-site exceptions.

### Negative

- A full page reload discards the in-memory access token and requires refresh.
- Strict SameSite cookies do not work across unrelated sites.
- Query-string SignalR tokens require log redaction.
- Logout/reset cannot immediately invalidate an already issued access token.
- Data Protection keys persist to the configured volume/Azure File share so multi-instance Identity token flows use a shared key ring.

## Rejected alternatives

- **JWT in local storage:** simple but creates a durable XSS exfiltration target.
- **Refresh token in local storage:** removes HttpOnly protection.
- **Server sessions for every API call:** stronger immediate revocation but adds a database/cache lookup to every request and a larger stateful design.

## Follow-up

Add immediate access-token revocation and document cookie/domain behavior for any custom-domain deployment.
