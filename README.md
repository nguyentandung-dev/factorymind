# FactoryMind

FactoryMind is a computerized maintenance management system for mechanical manufacturing across multiple factories. The React console and ASP.NET Core API support internal accounts, organization administration, [factory-scoped asset management](docs/architecture/assets.md), [incident reporting and manual triage](docs/architecture/incidents.md), [corrective work orders](docs/architecture/work-orders.md), [work execution](docs/architecture/work-execution.md) and [spare parts and maintenance costs](docs/architecture/spare-parts.md).

## Local release candidate

This is a local demo with synthetic data. Copilot uses deterministic offline matching over approved documents and can abstain when evidence is missing. The demo makes no paid AI calls. It does not establish real-model accuracy, safe maintenance advice or production readiness. Check the cited page before acting.

[Architecture, ERD and API flows](docs/release.md) / [Recovery rehearsal and release gates](docs/release-gates.md) / [Performance and security findings](docs/architecture/release-readiness.md)

Use this path for the synthetic portfolio demo. The development Compose instructions further down are independent. The candidate targets **Windows with Docker Desktop running Linux containers**, Compose v2 or newer, local Docker context, Windows PowerShell, Python 3.11+, .NET 10 SDK, Node 20.19+ with npm, curl.exe and installed Chrome. Allow several GB for images and registry access during builds. Use a trusted local checkout, ordinary user account and a clean terminal. No external model, paid service or root .env file is required.

From the repository root, check the current user's localhost certificate. If the first check fails, run `dotnet dev-certs https --trust` interactively and check again. Never bypass TLS validation.

```powershell
dotnet dev-certs https --check --trust
npm.cmd --prefix frontend ci
python scripts/release.py init portfolio --port 23443
```

Stop on any failure. Initialization reserves a new name and checks the loopback port, exports a password-protected local development certificate, builds the services, starts PostgreSQL, checks for an empty database, runs the EF migrator explicitly, provisions the bootstrap account and starts the API and Worker. Chrome creates a synthetic press line through the application and checks the result. Existing names are refused. Choose another name and unused port for each fresh environment. Allow several minutes for the first build.

Open [the local demo](https://localhost:23443/) or the port you selected. Find the randomly generated role suffix and shared synthetic password in the current user's protected folder. Keep these values private.

```powershell
notepad "$env:LOCALAPPDATA\FactoryMindRC\demo-portfolio\roles.json"
```

Append the value of `tag` to **Operator**, **Supervisor**, **Technician** or **Manager**. Use the value of `secret` as the password. These accounts belong to the same isolated factory. Use Sign out between roles. Cookies are shared by localhost ports, so use a separate browser profile from other localhost demos.

### Seven-minute walkthrough

| Minute | Role | What to show |
| --- | --- | --- |
| 0-1 | Operator | Open Incidents, select Oil leak at cylinder and view Photo 1. Point out the absence of administrative and supervisory actions. |
| 1-3 | Supervisor | Inspect the incident and then open Work orders -> Service drive. Trace draft, approval and assignment. The order and oil leak are separate examples. |
| 3-4 | Technician | Open My Work, inspect the assigned task and its checklist. Leave the assignment open for repeat verification. |
| 4-6 | Technician | Open Documents and download Press guide. In Copilot start a chat for PR-1 and ask "Sample limits". Open the page-one citation. Ask "Missing spindle torque" to demonstrate abstention. This is deterministic offline retrieval. |
| 6-7 | Manager | Inspect BR-42 in Spare parts and its opening movement of five bearings. Open Dashboard for the current UTC date and explain why incomplete history leaves some metrics unavailable. |

### Operate the demo

```powershell
curl.exe -fsS https://localhost:23443/health
curl.exe -fsS https://localhost:23443/ready
python scripts/release.py verify portfolio
python scripts/release.py stop portfolio
python scripts/release.py start portfolio
```

Health tests the API process. Readiness checks PostgreSQL connectivity. Startup also checks the SPA and running services. The frontend publisher exits successfully after copying built assets. Worker ingestion is exercised when the PDF becomes READY. Verify performs sign-ins and writes a chat. Use `python scripts/release.py ci portfolio` only on a disposable source to run all Chrome workflows. It adds separate synthetic factories. Stop retains volumes, configuration and credentials. Start neither reseeds nor migrates. Use a new isolated name for a different build. Follow the [recovery guide](docs/release.md#backup-and-restore) before discarding anything.

## Build and test

Install the .NET 10 SDK and ensure NuGet packages are accessible. The integration suite requires a running Docker engine with Linux containers. Testcontainers starts an isolated PostgreSQL 16 instance with a random password and removes it after the test. No local database connection is required for tests.

Run these commands from the repository root.

```sh
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```

## Continuous integration

[FactoryMind CI](.github/workflows/ci.yml) runs on pull requests targeting `main` and pushes to `main`. Its single Ubuntu 24.04 job uses the .NET 10 SDK and read-only repository access. The official checkout and SDK setup actions are pinned to full commit SHAs.

To run the same checks locally, start Docker with Linux containers and run these commands from the repository root in PowerShell. Stop if any command fails.

```powershell
dotnet restore FactoryMind.sln
dotnet build FactoryMind.sln --configuration Release --no-restore
./scripts/test-ci.ps1
```

The script runs the full solution with `dotnet test FactoryMind.sln --configuration Release --no-build` and checks fresh TRX results. A runner failure, skipped test, missing suite or count below the baseline fails the job. The baseline is 22 unit, 73 integration and 7 architecture tests. Raise the minimums in the script as coverage grows. CI prints summaries only. To investigate failures, run the test command directly on a trusted local machine.

The same job also checks the React build and runs the [HTTPS preview tests](docs/architecture/administration.md) in Chrome with a disposable PostgreSQL container.

No Compose stack, database credentials or repository secrets are needed. The PostgreSQL migration test obtains its connection from its own disposable container. HTTP tests start with an empty database setting. The unavailable-database test also exercises a closed loopback port.

Recommended required check for `main`: **Build and test (.NET 10)** under **FactoryMind CI**. Select it after the first hosted run if the repository owner approves branch protection.

## Internal access

See [identity and factory access](docs/architecture/identity.md) for signing keys, internal provisioning, HTTPS, refresh cookies and factory permissions. The existing HTTP Compose endpoints remain suitable for diagnostics. Use a separate HTTPS host and an isolated migrated database for sign-in.

## Docker Compose development environment

Use Docker Compose v2 or newer with Linux containers. Run commands at the repository root. The `factorymind-dev` project runs the API and PostgreSQL 16 on `factorymind-dev-network`. The React preview runs separately over HTTPS.

For first setup, copy `.env.example` to `.env` and set `POSTGRES_PASSWORD` to a unique random hexadecimal value. This PowerShell snippet creates the ignored file without printing the password.

```powershell
if (Test-Path .env) { throw 'Keep the existing .env file.' }
$bytes = New-Object byte[] 32
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$password = [BitConverter]::ToString($bytes).Replace('-', '')
(Get-Content .env.example) -replace '^POSTGRES_PASSWORD=$', "POSTGRES_PASSWORD=$password" | Set-Content .env -Encoding ascii
Remove-Variable password, bytes
```

Keep the same password for the lifetime of the database volume. Shell variables override `.env`. Avoid printing resolved Compose configuration because it includes the password. Adjust the two port variables in `.env` if necessary.

```sh
docker compose config --quiet
docker compose up -d --build --wait
docker compose ps
docker compose run --rm --build migrate
```

The final command explicitly applies pending migrations over the Compose network. Run it again after migration changes. Startup never migrates the database.

- [Health](http://127.0.0.1:15080/health) returns `Healthy`. [System information](http://127.0.0.1:15080/api/v1/system/info) returns the application name.
- PostgreSQL listens on `127.0.0.1:15432` for host clients. The database and role are both `factorymind`. Containers use `db:5432`.
- Check the database with `docker compose exec db psql -U factorymind -d factorymind -c "SELECT current_database();"`.

Stop and remove the development containers with `docker compose down`. Start again with `docker compose up -d --wait`. The named volume `factorymind-dev-pgdata` retains the data. Avoid the volume removal flag when shutting down.

## API diagnostics

The Compose API runs in Development at `http://127.0.0.1:15080`. For the direct .NET command below, use port 5080 and set `ASPNETCORE_ENVIRONMENT=Development` to enable documentation.

| GET endpoint | Expected result |
| --- | --- |
| [Liveness](http://127.0.0.1:15080/health) | 200 Healthy while the API can serve requests, independent of the database |
| [Readiness](http://127.0.0.1:15080/ready) | 200 Healthy when PostgreSQL is reachable, otherwise 503 with a safe problem response |
| [System information](http://127.0.0.1:15080/api/v1/system/info) | 200 with the application name |
| [Swagger UI](http://127.0.0.1:15080/docs/index.html) | Interactive explorer in Development only |
| [OpenAPI](http://127.0.0.1:15080/openapi/v1.json) | JSON contract in Development only |

Send an optional UUID in `X-Correlation-ID`. The API returns the ID in the response header and generates one when absent. Invalid values return 400 with a fresh ID. Problem responses use `application/problem+json` and include a stable `code` and `correlationId`. Unexpected failures return 500 without exception details.

Verify with curl from PowerShell. The last HTTP request deliberately tests validation.

```powershell
curl.exe -i http://127.0.0.1:15080/health
curl.exe -i http://127.0.0.1:15080/ready
curl.exe -i -H "X-Correlation-ID: 59f3a369-56ed-42b1-a7e4-9a5547765140" http://127.0.0.1:15080/api/v1/system/info
curl.exe -i -H "X-Correlation-ID: invalid" http://127.0.0.1:15080/api/v1/system/info
docker compose logs --tail 20 api
```

Match the response ID to the JSON request log's `CorrelationId`. The API logs the route template, status and elapsed milliseconds. Keep secrets out of identifiers. The integration suite checks unavailable database behavior without stopping the local database.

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

The Worker generates [preventive maintenance](docs/architecture/preventive-maintenance.md) drafts against the configured, migrated database. Press Ctrl+C in each terminal to stop the corresponding host.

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
