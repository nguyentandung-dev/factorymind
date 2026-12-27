# Account and organization administration

## Local HTTPS preview

Use the .NET 10 SDK, Node.js 22, Chrome and an isolated PostgreSQL database. Start from the repository root. Verify the localhost development certificate with `dotnet dev-certs https --check --trust`. If trust is absent, stop and ask the workstation owner to establish it. Keep TLS verification enabled.

Follow [internal access](identity.md) to set a fresh signing key and the connection for the disposable database. Migrate to the latest schema **before** provisioning. The older schema lacks the account status and profile columns. Provision a synthetic Admin named PreviewAdmin through the offline command. Never supply the password in command arguments.

```powershell
dotnet tool restore
dotnet build FactoryMind.sln --configuration Release
dotnet ef database update --project src/FactoryMind.Infrastructure --startup-project src/FactoryMind.Api --configuration Release --no-build
npm --prefix frontend ci
npm --prefix frontend run build
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:PreviewRoot = (Resolve-Path frontend/dist).Path
dotnet src/FactoryMind.Api/bin/Release/net10.0/FactoryMind.Api.dll --urls https://localhost:17443
```

Open [the local console](https://localhost:17443). Serve only the built dist directory. Static serving is opt-in and Development-only. The frontend uses the same origin for all API calls. Each tab holds its bearer token in memory. A Web Lock serializes login, refresh and logout across tabs. The cookie is supplied by the browser when each request starts. BroadcastChannel sends session-change notices without credentials. Use a modern browser that supports both APIs.

For the browser tests, use a fresh synthetic database only. In a separate terminal with the same database connection, run `dotnet src/FactoryMind.Worker/bin/Release/net10.0/FactoryMind.Worker.dll` for scheduled maintenance. It creates an account, factory, area and line, changes the grant, edits a profile and disables the new account. In a second PowerShell session at the repository root, set the temporary password through a masked prompt.

```powershell
$env:FM_PREVIEW_PASSWORD = [Net.NetworkCredential]::new('', (Read-Host 'Synthetic preview password' -AsSecureString)).Password
try { npm --prefix frontend run test:preview } finally { Remove-Item Env:FM_PREVIEW_PASSWORD }
```

Stop the Worker and preview processes with Ctrl+C and remove only its disposable database. The existing HTTP Compose stack is independent.

## Access model

All routes below use the `/api/v1` prefix and an authenticated HTTPS session. Admin is a company-wide configuration role. It grants administrative directory access without granting operational privileges.

| Route | Behavior |
| --- | --- |
| GET, PUT /me | Caller profile only. Profile updates accept displayName and email only. |
| GET, POST /users | Admin directory and internal account creation. Supply username, password, profile and an access array. |
| PUT /users/{id}/access | Admin replaces assignments. Each entry pairs a role with a factoryId, or null for Admin. |
| POST /users/{id}/disable | Admin permanently disables an account. |
| GET /company, PUT /company/{id} | Single company configuration. The root cannot be created or deleted through the API. |
| /factories | Factories in the company. |
| /factories/{factoryId}/areas | Areas belonging to the selected factory. |
| /factories/{factoryId}/areas/{areaId}/production-lines | Lines within the exact factory and area. |

Admins cannot modify their own grants or disable themselves. Changes to assignments and account disablement invalidate sessions. Privilege changes write actor, target, UTC time and before/after assignments in the same transaction. The offline command uses the empty actor UUID. The audit records exclude passwords and refresh tokens. Legacy users may initially have no email. Profile and online account creation require an email with database-enforced normalized uniqueness.

Organization collections support GET and admin-only POST. Append an ID for GET, PUT and DELETE. Codes are normalized to uppercase and unique within the parent. The parent is determined by the route and cannot be changed through the body. Mark a location inactive before deleting it. Database constraints protect referenced locations. Inactive ancestors hide descendants from operational users. Only Admin can write configuration or view inactive records.

Use q, page and size for directory and organization lists. The first page is 1, the default size is 20 and the maximum size is 100. Organization lists also accept active=true or active=false. The response contains items and total.
