# FactoryMind

FactoryMind is a computerized maintenance management system for mechanical manufacturing across multiple factories. This initial solution provides an ASP.NET Core API, a background worker, and automated checks. Business features and external services are outside this initial setup.

## Build and test

Install the .NET 10 SDK and ensure NuGet packages are accessible. Run these commands from the repository root.

```sh
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

## Run locally

```sh
dotnet run --project src/FactoryMind.Api --no-build -- --urls http://127.0.0.1:5080
```

Open [the health endpoint](http://127.0.0.1:5080/health) and expect HTTP 200 with the body `Healthy`. This checks that the API is responsive. It has no external dependencies.

In another terminal, start the Worker with the following command.

```sh
dotnet run --project src/FactoryMind.Worker --no-build
```

The Worker waits for cancellation without scheduling jobs. Press Ctrl+C in each terminal to stop the corresponding host.

## Layout

All projects target `net10.0` and use the `FactoryMind.` prefix.

| Project under src | Responsibility | Direct project references |
| --- | --- | --- |
| Domain | Core business rules | None |
| Application | Use cases and contracts | Domain |
| Infrastructure | External service adapters | Application |
| Api | HTTP host | Application, Infrastructure |
| Worker | Background host | Application, Infrastructure |

The xUnit projects under `tests/` cover assembly loading, project dependencies, and HTTP responses. Try [system information](http://127.0.0.1:5080/api/v1/system/info) to see the public application name.

See the [architecture overview](docs/architecture/overview.md), [module boundaries](docs/architecture/module-boundaries.md), and [architecture decision](docs/adr/0001-modular-monolith.md).

## Local files

Keep credentials out of source files. Store private task documents in `docs/tasks/` and internal AI prompts in `prompts/`. Git ignores both directories. Review untracked files before staging changes.
