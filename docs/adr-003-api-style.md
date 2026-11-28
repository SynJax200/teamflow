# ADR 003: REST/JSON API with internal CQRS

## Status

Accepted

## Context

The application needs a browser-friendly API, clear tenant semantics, validation, optimistic concurrency, testable business logic, and a path to future breaking changes.

## Decision

Expose resource-oriented REST/JSON endpoints under `/api`. Keep controllers thin and implement use cases as MediatR commands/queries with FluentValidation. Return DTOs rather than EF entities. Use ProblemDetails for errors and GUID `RowVersion` values for optimistic concurrency.

SignalR and gRPC are separate realtime and internal-service protocols, not replacements for the public HTTP API.

API versioning is documented but not implemented. The current surface is implicitly v1; breaking changes will move to `/api/v2` with separate OpenAPI documents and a sunset policy.

## Consequences

### Positive

- Direct fit for the Blazor client and Playwright tests.
- Clear cache/proxy and tooling behavior.
- Business rules remain independent of HTTP.
- Validation and authorization tests can target handlers and API separately.
- Additive v1 changes are straightforward.

### Negative

- CQRS introduces more files than a controller-only design.
- REST does not eliminate authorization mistakes.
- No implemented version-routing package yet.
- OpenAPI security schemes are reusable definitions, but per-operation annotations are incomplete.

## Rejected alternatives

- **GraphQL:** flexible querying but unnecessary complexity and a larger authorization surface for this application.
- **Direct entity exposure:** faster scaffolding but leaks persistence shape and weakens contracts.
- **gRPC for the browser API:** poor direct browser tooling and proxy ergonomics compared with HTTP/JSON here.
