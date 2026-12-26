# ADR 0001 — Modular monolith with inward dependencies

## Context

Maintenance workflows span equipment, faults, parts and scheduled work. The HTTP API and background jobs need consistent rules. Independent services would require distributed coordination and separate operational support before there is evidence that the modules need independent releases.

## Decision

Keep a single solution and release boundary with an API and a Worker. Group capabilities by [module owner](../architecture/module-boundaries.md) within the existing projects. Use Clean Architecture to keep business rules independent of hosting and persistence. Application defines the ports that Infrastructure implements. Both hosts compose the same services.

## Consequences

In-process contracts keep common workflows simple to trace and test. Changing a storage adapter should leave the domain untouched. Shared assemblies also allow accidental cross-module access and couple release schedules. Enforce the [project graph](../architecture/overview.md) with tests and review module imports and ownership on every change.

Revisit separate assemblies if review cannot prevent boundary violations. Consider service extraction only when independent scaling, isolation or release needs justify network failure handling, contract versioning and operational cost. Define a stable contract and data ownership before extraction.
