# FactoryMind

FactoryMind is a computerized maintenance management system for mechanical manufacturing across multiple factories. This initial solution provides an ASP.NET Core API, a background worker, and automated checks. Business features and external services are outside this initial setup.

## Build and test

Install the .NET 10 SDK and ensure NuGet packages are accessible. The integration suite requires a running Docker engine with Linux containers. Testcontainers starts an isolated PostgreSQL 16 instance with a random password and removes it after the test. No local database connection is required for tests.

Run these commands from the repository root.

```sh
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

## Local PostgreSQL and migrations

For manual database work, start a local PostgreSQL server and use its client tools. With a local administrator account, create a development role and database once. The first command prompts for a new password.

```sh
createuser -h localhost -U postgres --pwprompt factorymind_dev
createdb -h localhost -U postgres --owner=factorymind_dev factorymind_dev
```

Both hosts read `ConnectionStrings:FactoryMind` from their environment's configuration. For local PowerShell, enter the complete Npgsql connection string at the masked prompt. Use host `localhost`, database and username `factorymind_dev`, and the password chosen above. Verify the target before running migrations. The variable is inherited by child processes in this session.

```powershell
dotnet tool restore
$env:ConnectionStrings__FactoryMind = [System.Net.NetworkCredential]::new('', (Read-Host 'Npgsql connection string' -AsSecureString)).Password
dotnet ef database update --project src/FactoryMind.Infrastructure --startup-project src/FactoryMind.Api
dotnet ef migrations list --project src/FactoryMind.Infrastructure --startup-project src/FactoryMind.Api
```

Run the update again to verify that no migrations remain. Clear the session value with `Remove-Item Env:ConnectionStrings__FactoryMind` when finished. For shared environments, inject the value from the environment's secret store. Keep credentials out of files, command arguments and logs.

The baseline records migration history only. Neither host runs migrations on startup. To scaffold a reviewed model change, run the following command with a descriptive migration name, then inspect the migration and snapshot before applying it.

```sh
dotnet ef migrations add ChangeName --project src/FactoryMind.Infrastructure --startup-project src/FactoryMind.Api --output-dir Persistence/Migrations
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
