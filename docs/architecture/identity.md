# Identity and factory access

## Local setup

Use an isolated PostgreSQL database. Supply `ConnectionStrings__FactoryMind` through a secret provider and verify the target before applying migrations. The additive migration creates ASP.NET Core Identity tables, sessions, refresh grants, factories and factory grants. It seeds five roles and no accounts or factories.

Configure `Jwt__SigningKey` with at least 32 random bytes encoded as Base64. Use a different secret per environment. The following PowerShell example generates a temporary local key without displaying it. Changing the key invalidates outstanding JWT signatures. Revoke affected sessions separately if necessary.

```powershell
$bytes = New-Object byte[] 32
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$env:Jwt__SigningKey = [Convert]::ToBase64String($bytes)
Remove-Variable bytes
dotnet tool restore
dotnet ef database update --project src/FactoryMind.Infrastructure --startup-project src/FactoryMind.Api
dotnet run --project src/FactoryMind.Api --no-launch-profile -- --urls https://localhost:7143
```

Use a trusted development HTTPS certificate. Keep the host and browser on the same origin. The existing HTTP-only Compose setup does not provide a signing key or terminate TLS. Sign-in requires HTTPS and configured secrets. The public health and information routes remain available without a key.

## Internal provisioning

Restrict the provisioning command and its database credentials to trusted administrators. The authority for this offline operation is possession of the administrative database configuration. No HTTP registration or user-management endpoint exists.

After a Release build, pipe four newline-separated fields from a protected source into `dotnet src/FactoryMind.Api/bin/Release/net10.0/FactoryMind.Api.dll provision-account`. The fields in order are username, exact role, factory UUID and password. Supply a blank third line for Admin. Operational accounts require an existing factory. This command creates one initial role per account. It does not create factories. Use the disposable integration fixture to exercise operational roles before organization provisioning exists.

Do not put passwords in arguments, shell history, tracked files or logs. Use 14–256 characters with upper and lower case, a digit and a symbol. Identity hashes passwords and locks an account for 15 minutes after five failed attempts.

## Session protocol

Send all requests over HTTPS. Include `X-FactoryMind-Request: 1` on every state-changing auth request. Cross-site browser requests are rejected. Keep cross-origin credential access disabled. If a separate browser origin is introduced, review the origin policy and CSRF protections before enabling it.

| Method and path | Behavior |
| --- | --- |
| POST /api/v1/auth/login | JSON fields `username` and `password`. Returns accessToken, expiresIn (seconds) and sessionId. Invalid and locked accounts receive 401. |
| POST /api/v1/auth/refresh | Use the cookie and no request body. Replaces the refresh cookie and returns new access credentials. |
| POST /api/v1/auth/logout | Revokes the cookie session and clears the cookie. Works after the access JWT expires. |
| GET /api/v1/auth/session | Requires a bearer token. Returns the authenticated session ID. |
| DELETE /api/v1/auth/sessions/{id} | Requires a bearer token. Only revokes a session owned by the caller. Returns 204 without disclosing ownership. |

Keep access tokens in memory only. Send them in the Authorization bearer header. Use same-origin fetch with cookies enabled. The browser manages the Secure, HttpOnly, SameSite=Strict, host-only refresh cookie. Never copy credentials to web storage, URLs or telemetry. On logout, discard the in-memory access token. On reload, refresh once. Serialize refresh across tabs and avoid blind retries.

Access JWTs expire in five minutes. The API validates signature, algorithm, issuer, audience, expiry, live session, lockout and security stamp. The database supplies current roles. Sessions have an absolute seven-day lifetime. Only SHA-256 digests of 256-bit random refresh values are stored. Rotation marks the old digest consumed and inserts the replacement in one transaction. Reusing a spent value revokes the whole session, including the winning successor after a concurrent refresh. Sign in again after a replay. Other sessions remain independent.

## Authorization

The API checks permissions against the authenticated identity. A client-supplied factory ID is a selector only. A matching user, factory and role must exist in the same grant. The database enforces membership in the corresponding Identity role. Multiple roles across factories do not combine into wider access.

| Role | Permission |
| --- | --- |
| Admin | accounts.provision (administrative scope only) |
| Manager | reports.read |
| Supervisor | incidents.triage, workorders.create, workorders.approve, workorders.assign, workorders.accept |
| Technician | workorders.execute-assigned, documents.read |
| Operator | incidents.report, incidents.track-own |

Authenticated callers can use GET under `/api/v1/access` to inspect access. `/administration` checks administrative authority. `/factories` lists granted factories. `/factories/{id}` returns one scoped result. `/factories/{id}/permissions/{permission}` returns 204 for a successful permission check. Missing authentication returns 401, an insufficient role returns 403 and inaccessible or unknown factory IDs return 404.

For future operations authorize the factory UUID as the policy resource and constrain the database query by the authenticated caller and factory. Check assignment or ownership on the actual business resource as well. The permission checks themselves do not perform business operations or authorize arbitrary future writes.
