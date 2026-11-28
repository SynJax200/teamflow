# ADR 001: Shared-schema multitenancy

## Status

Accepted

## Context

TeamFlow needs strong tenant isolation without operating a database per customer. Workspace membership and roles must be enforced on every request, including realtime subscriptions and background work.

## Decision

Use one PostgreSQL schema with `WorkspaceId` on every tenant-owned entity. Combine:

- request-scoped tenant context;
- explicit active-membership resolution;
- EF Core global query filters;
- handler-level resource and role checks;
- tenant-aware storage keys and download queries.

`X-Workspace-Id` is only a selector. Background jobs carry workspace/user identity and revalidate membership before execution.

## Consequences

### Positive

- Low operational overhead and straightforward migrations.
- Efficient cross-tenant platform queries when explicitly authorized.
- Centralized backups, patching, monitoring, and connection pooling.
- Query filters reduce accidental unscoped reads in normal code.

### Negative

- A missing filter or unsafe `IgnoreQueryFilters()` call can expose another tenant's data.
- Every new tenant-owned entity must be added to filtering and authorization conventions.
- No database-per-tenant isolation for high-assurance customers.
- Platform administrators do not have a built-in cross-tenant UI.

## Rejected alternatives

- **Database per tenant:** stronger physical isolation but high provisioning, migration, and cost complexity for this assignment.
- **Schema per tenant:** partial isolation but still requires dynamic migration and connection management.
- **Header-only tenant isolation:** simpler but insecure because client-controlled GUIDs are not proof of access.

## Verification

Integration tests cover foreign workspace denial, member removal, role enforcement, and project/task ownership. New tenant entities require isolation tests before release.
