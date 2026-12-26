# Architecture overview

FactoryMind has two entry points into one modular application. The API handles HTTP and the Worker runs background jobs. Each process builds its own service collection. Both call the same use cases.

## Direct project references

```text
Api            -> Application, Infrastructure
Worker         -> Application, Infrastructure
Infrastructure -> Application
Application    -> Domain
Domain         -> (none)
```

Domain owns business rules, entities and value objects. Application coordinates use cases, defines the interfaces it needs from external systems and returns DTOs. Infrastructure implements those interfaces. Hosts use Infrastructure for registration and keep business decisions in the inner layers. Neither host calls the other.

## Following a request

1. Both hosts call `AddApplication()` and `AddInfrastructure()` before building. Application registers the stateless `SystemInfoService` as a singleton. Infrastructure has no adapters to register yet.
2. For `GET /api/v1/system/info`, ASP.NET Core injects the service into the route handler. The service returns a public name. The API serializes it as `{"name":"FactoryMind"}`. No configuration or host metadata enters the response.
3. The separate `/health` route uses ASP.NET Core health checks. The Worker waits for cancellation until jobs are introduced.

## Adding functionality

Choose an [owner](module-boundaries.md) first. Add a module folder and matching namespace in each layer only when it has code. For example, an Assets use case would live under `FactoryMind.Application/Assets`, its rules in `FactoryMind.Domain/Assets`, and its adapters in `FactoryMind.Infrastructure/Assets`. Keep HTTP mapping in Api and scheduling in Worker. SystemInfo is a technical feature outside the business modules.

Use constructor or handler injection. Keep registrations explicit and avoid resolving dependencies through a service provider in application code. Add rules tests, contract tests and host coverage with each feature. Run `dotnet test` from the checkout. Architecture tests read direct project references from project files and check for cycles. Within a project, module boundaries currently rely on code review.

See [ADR 0001](../adr/0001-modular-monolith.md) for the design trade-offs.
