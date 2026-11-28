# ADR 004: Transactional outbox and gRPC email boundary

## Status

Accepted

## Context

Invitation and password-reset operations must not lose email when the business transaction commits but SMTP is unavailable. SMTP credentials should not be distributed to every API instance, and email delivery must be retryable.

## Decision

Persist an `OutboxEmails` row in the same database transaction as the invitation/reset operation. An API hosted worker claims due rows and calls a separate Notifications service through authenticated gRPC. Notifications validates the request and sends through MailKit.

Outbox processing uses a lease, stale-claim recovery, exponential backoff, terminal failure state, and optimistic concurrency. The gRPC key is mandatory and compared in constant time.

In-app notifications remain database records and are pushed through SignalR. CSV export execution is a separate in-memory background queue.

## Consequences

### Positive

- Business commit and email intent are atomic.
- SMTP outage does not fail the user's original transaction.
- SMTP credentials stay in Notifications.
- Retries and observability are centralized.
- Notifications can be deployed and scaled separately within supported limits.

### Negative

- Delivery is at-least-once, not exactly-once; duplicate email is possible after ambiguous failures.
- Operators must monitor backlog age, attempts, and terminal failures.
- gRPC adds a service and internal network/key dependency.
- The export queue is not durable and does not share the outbox's guarantees.

## Rejected alternatives

- **Direct SMTP in the API request:** simple but couples user latency and correctness to SMTP availability.
- **Fire-and-forget email:** loses work on process failure.
- **External broker immediately:** stronger queue semantics but additional infrastructure beyond the assignment's local/free-hosting constraints.

## Follow-up

Add idempotency keys/deduplication where providers permit it, replace the export queue with a durable broker, and define outbox retention/archival policy.
