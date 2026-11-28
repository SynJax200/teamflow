# API guide

## Base paths and formats

- API base: `/api`
- JSON requests/responses use camelCase and string enum values.
- Errors use ASP.NET Core ProblemDetails.
- Development OpenAPI: `/openapi/v1.json`
- Realtime hub: `/hubs/board`

Authenticated tenant endpoints require both:

```text
Authorization: Bearer <access-token>
X-Workspace-Id: <workspace-guid>
```

The workspace header is validated against active membership; it does not grant access.

OpenAPI defines reusable `Bearer` and `RefreshCookie` security schemes. Operation-level security requirements are not exhaustively annotated, so use the endpoint table and `[Authorize]` behavior as the authority.

## Authentication

| Method | Route | Access | Purpose |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | Anonymous | Register and issue a session |
| POST | `/api/auth/login` | Anonymous | Authenticate and issue a session |
| GET | `/api/auth/me` | Bearer | Current user |
| POST | `/api/auth/refresh` | Refresh cookie | Rotate refresh token |
| POST | `/api/auth/logout` | Refresh cookie | Revoke current refresh session |
| POST | `/api/auth/forgot-password` | Anonymous | Queue reset email; Development returns token |
| POST | `/api/auth/password-reset` | Anonymous | Reset password and revoke refresh sessions |

Refresh and logout depend on the `teamflow_refresh` cookie. Requests must include credentials and use the `/api/auth` cookie path.

## Workspaces and members

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/api/workspaces` | List current user's workspaces |
| POST | `/api/workspaces` | Create workspace and Owner membership |
| GET | `/api/workspaces/{id}/members` | List members |
| POST | `/api/workspaces/{id}/invitations` | Invite by email and role |
| DELETE | `/api/workspaces/{id}/members/{userId}` | Remove non-owner member |
| PUT | `/api/workspaces/{id}/members/{userId}/role` | Change non-owner role |
| POST | `/api/invitations/accept` | Accept authenticated invitation |

The path workspace ID must match the selected workspace. Invitation and role changes require Owner/Admin. Owner cannot be invited, removed, or demoted through normal role commands.

## Projects and tasks

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/api/workspaces/{id}/projects` | List active projects |
| POST | `/api/projects` | Create project |
| PUT | `/api/projects/{id}` | Edit project |
| POST | `/api/projects/{id}/archive` | Archive project |
| GET | `/api/projects/{id}/board` | Board columns, tasks, and members |
| POST | `/api/projects/{projectId}/tasks` | Create task |
| GET | `/api/tasks/{id}` | Task details, comments, attachments, activity |
| PUT | `/api/tasks/{id}` | Edit task using `RowVersion` |
| PUT | `/api/tasks/{id}/move` | Move task using `RowVersion` |
| POST | `/api/tasks/{id}/comments` | Add comment |
| POST | `/api/tasks/{id}/attachments` | Upload multipart private file |
| GET | `/api/attachments/{id}/download` | Download tenant-authorized attachment |

Task statuses are `Todo`, `InProgress`, `Review`, and `Done`. Priorities are `Low`, `Medium`, `High`, and `Critical`. Project archiving is logical; archived projects are excluded from active lists.

Task update/move requests must include the current `RowVersion`. A stale value returns `409`; clients should refresh rather than overwrite blindly.

## Collaboration, notifications, and exports

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/api/collaboration/activity?take=100` | Tenant activity history |
| GET | `/api/collaboration/notifications` | Current user's notifications |
| POST | `/api/collaboration/notifications/{id}/read` | Mark notification read |
| POST | `/api/exports/tasks` | Queue workspace/project CSV export |
| GET | `/api/exports` | Current user's export jobs |
| GET | `/api/exports/{id}/download` | Download completed private export |

Export statuses are `Queued`, `Processing`, `Completed`, and `Failed`. Job records persist, but the execution queue is in memory and can lose queued work on restart.

## Health

| Route | Behavior |
| --- | --- |
| `/health/live` | Process liveness; no dependency checks |
| `/health/ready` | PostgreSQL readiness |

## Realtime protocol

Connect to `/hubs/board` with the access token in `access_token`. Call `JoinProject` with project ID and workspace ID. The hub revalidates membership and project ownership before adding the connection to the project group. Task updates and user notifications are pushed to authorized groups only.

Redact the query-string token in infrastructure logs.

## Versioning strategy

Versioning is **not implemented** as URL routing or an API-versioning package. The current API is implicitly v1.

The migration strategy is:

1. Keep `/api/...` as the compatible v1 surface.
2. Make additive, backward-compatible changes in v1.
3. Introduce `/api/v2/...` only for breaking changes such as removed fields, changed enum semantics, or incompatible authorization behavior.
4. Publish separate OpenAPI documents and deprecation notices before removing v1.
5. Run contract tests for each supported version and maintain a documented sunset window.

The Web client targets the current v1 contract. Adding versioning later should not change tenant or authentication semantics.
