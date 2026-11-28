# Architecture

## System context

```mermaid
flowchart LR
    User[Browser] -->|HTTPS + WebAssembly| Web[Blazor WebAssembly / Nginx]
    Web -->|/api same-origin| API[ASP.NET Core API]
    Web -->|/hubs/board WebSocket| API
    API -->|EF Core / Npgsql| DB[(PostgreSQL)]
    API -->|SignalR project/user groups| Web
    API -->|authenticated gRPC| Notify[Notifications service]
    Notify -->|MailKit SMTP| SMTP[Mailpit / SMTP provider]
    API -->|private blobs| Blob[Local volume / Azure Blob]
    API -->|outbox worker| DB
    API -->|in-memory export queue| Export[Export worker]
    Export --> Blob
    API --> Logs[Serilog console / Seq]
    Notify --> Logs
```

The browser never connects directly to PostgreSQL, SMTP, or blob storage. Nginx keeps the SPA and API on one origin so the refresh cookie remains first-party and same-site.

## Projects and dependencies

- **Domain** has no framework dependencies. It owns entity construction, state transitions, optimistic concurrency values, and core invariants.
- **Contracts** contains JSON DTOs and protobuf contracts. It does not expose EF entities directly.
- **Application** implements CQRS through MediatR, FluentValidation, and narrow abstractions such as `IAppDbContext`, `IMembershipService`, `IFileStorage`, `IEmailSender`, and `IExportProcessor`.
- **Infrastructure** implements persistence, Identity integration, tenant filters, storage providers, gRPC email, CSV export, and workers.
- **API** is the composition root for HTTP, SignalR, authentication, middleware, health, OpenAPI, and hosted workers.
- **Notifications** is a separately deployable gRPC/SMTP boundary.
- **Web** is a standalone Blazor WebAssembly client. Access tokens live in memory and the refresh cookie is managed by the API.

Dependencies point inward: API and Notifications compose Application/Infrastructure, while Domain and Contracts remain reusable.

## Request flow

1. JWT authentication establishes the user.
2. `TenantResolutionMiddleware` reads `X-Workspace-Id` only as a requested selector.
3. `MembershipService` checks the user has an active membership in that workspace.
4. `TenantContext` receives the validated workspace and role.
5. EF Core global query filters constrain tenant-owned queries and hide soft-deleted rows.
6. CQRS handlers enforce resource ownership, role checks, and transitions.
7. `SaveChangesAsync` commits business changes, activity logs, notifications, and outbox rows in the relevant transaction.
8. Responses use DTOs. Exceptions are mapped to ProblemDetails or the documented HTTP status.

A workspace selector is never authorization evidence. Removing a member immediately breaks subsequent membership resolution even if their short-lived JWT has not expired.

## Data model

```mermaid
erDiagram
    AspNetUsers ||--o{ Memberships : has
    AspNetUsers ||--o{ RefreshTokens : owns
    AspNetUsers ||--o{ SecurityEvents : audited_as
    AspNetUsers ||--o{ ExportJobs : requests
    AspNetUsers ||--o{ Notifications : receives
    Workspaces ||--o{ Memberships : contains
    Workspaces ||--o{ Projects : contains
    Workspaces ||--o{ Invitations : issues
    Workspaces ||--o{ ActivityLogs : records
    Projects ||--o{ TaskItem : contains
    TaskItem ||--o{ Comment : discusses
    TaskItem ||--o{ Attachment : stores
    AspNetUsers ||--o{ Comment : authors
    AspNetUsers ||--o{ ActivityLogs : acts
    TaskItem |o--o| AspNetUsers : assigned_to
    TaskItem ||--o{ ExportJob : exported_in

    Workspaces {
        uuid Id PK
        string Name
        string Slug UK
        boolean IsDeleted
    }
    Memberships {
        uuid Id PK
        uuid WorkspaceId FK
        uuid UserId FK
        string Role
        string Status
    }
    Projects {
        uuid Id PK
        uuid WorkspaceId FK
        string Name
        string Status
        boolean IsDeleted
    }
    TaskItem {
        uuid Id PK
        uuid WorkspaceId FK
        uuid ProjectId FK
        uuid AssigneeId FK
        string Title
        string Status
        string Priority
        decimal Position
        uuid RowVersion
    }
    RefreshTokens {
        uuid Id PK
        uuid UserId FK
        string TokenHash UK
        datetime ExpiresAt
        datetime RevokedAt
        string ReplacedByTokenHash
    }
    SecurityEvents {
        uuid Id PK
        datetime OccurredAt
        uuid UserId FK
        string EventType
        string Outcome
        string IpAddress
        string UserAgent
    }
    OutboxEmails {
        uuid Id PK
        string ToEmail
        string Status
        int AttemptCount
        datetime NextAttemptAt
        uuid RowVersion
    }
    ExportJobs {
        uuid Id PK
        uuid WorkspaceId FK
        uuid RequestedByUserId FK
        string Status
        string BlobKey
    }
```

`SecurityEvents` and `OutboxEmails` are platform records without a tenant query filter. Tenant-owned entities carry `WorkspaceId`; authentication/session records are user-scoped. Soft deletion is used on tenant business records, while refresh-session lifecycle is represented explicitly.

## Consistency and concurrency

- Invitations and password-reset requests write the business/session change and outbox row in one transaction.
- Refresh rotation runs in a PostgreSQL transaction and locks the presented token row with `SELECT ... FOR UPDATE`. Simultaneous requests cannot both rotate one cookie.
- Refresh-token reuse revokes the user's other active sessions.
- Task edits use a GUID `RowVersion`; EF concurrency conflicts return `409`.
- Outbox processing uses leases, stale-claim recovery, exponential backoff, and optimistic concurrency.
- Export execution revalidates membership. Export job records persist, but the queue itself is in memory.

## Realtime

`BoardHub` accepts a short-lived access token only for `/hubs/board`. Before joining a project group, it verifies active membership and that the project belongs to the requested workspace. Groups are keyed by project and user. The browser leaves project groups when switching workspaces or disposing the connection.

## Notification and email boundary

In-app notifications are persisted and sent through SignalR. Operational email is persisted in `OutboxEmails`, claimed by the API worker, and sent through authenticated gRPC to Notifications. The Notifications service validates requests and uses MailKit for SMTP. The internal key is compared in constant time.

This boundary keeps SMTP credentials out of the API and decouples request latency from mail delivery. Delivery is at-least-once, not exactly-once.

## Storage and exports

Attachments and exports use generated blob keys and never expose user-controlled filesystem paths. Uploads enforce extension, content type, signature, and size checks. Downloads resolve metadata by tenant and resource ownership.

The export queue is bounded at 100 items. Workers create a DI scope, validate membership, set tenant context, generate CSV, save the private blob, update the job, persist a notification, and broadcast it. CSV cells are neutralized against spreadsheet formula injection.

## Deployment topology

Compose runs PostgreSQL, Seq, Mailpit, Azurite, Notifications, API, and Web. Production-oriented Azure Bicep provisions a VNet, private PostgreSQL and Blob endpoints, Key Vault, Azure Container Registry, and Container Apps for API, Notifications, and Web.

The API is intentionally single-replica in the template until the export queue is durable. The Web app proxies `/api` and `/hubs` to the API so browser cookies remain same-origin.

## Architectural constraints

- No direct browser-to-database or browser-to-SMTP access.
- No per-project ACL model; permissions are workspace-role based.
- No platform-wide administrator.
- No distributed cache or backplane; SignalR requires sticky routing or a backplane before multi-replica API scaling.
- No OpenTelemetry pipeline; structured logs and health checks are the current observability baseline.
- No durable external export broker; restart and stuck-job recovery are limited.
