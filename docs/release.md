# FactoryMind local release and recovery

[Startup and seven-minute walkthrough](../README.md#local-release-candidate) · [Gate evidence](release-gates.md)

## Architecture

```mermaid
flowchart LR
    Browser[Chrome on localhost] -->|HTTPS 23443| API[ASP.NET Core API]
    Frontend[React and Vite publisher] -->|one shot| Web[(SPA volume)]
    API -->|read only| Web
    API --> DB[(PostgreSQL 16 and pgvector)]
    Worker[Maintenance, ingestion and notifications] --> DB
    EF[Explicit EF migration job] --> DB
    DB --> Data[(Project data volume)]
    DB -->|quiesced pg_dump| Vault[User protected local snapshot]
    Vault -->|pg_restore| NewDB[(Fresh recovery project)]
```

Each invocation of init creates a random Compose project, isolated network and project-owned volumes. Only Kestrel publishes a host port, bound to IPv4 loopback. The API serves the built SPA from a read-only mount in Development mode. Swagger is available at /docs. Frontend and migrator are jobs, so a successful exit is expected. The server does not run schema updates on boot. The Worker polls the shared database. Its process status alone does not prove ingestion, so the browser also waits for READY and retrieves a cited page.

The controller supplies FM_PROJECT and FM_PORT, generates FM_DB, FM_JWT and FM_TLS and supplies FM_CERT as the local PFX path. It passes an empty Compose env file and explicitly selects compose.release.yaml. Never publish expanded Compose configuration or container environment listings. Keep Docker access private. The default embedding and answer modes are offline. No inference endpoint or cloud credentials are configured.

## Logical ERD

Selected relationships only. History, attachments and ledger entries are stored in PostgreSQL.

```mermaid
erDiagram
    AspNetUsers ||--o{ FactoryGrant : receives
    Factory ||--o{ FactoryGrant : scopes
    Factory ||--o{ Area : contains
    Area ||--o{ ProductionLine : contains
    ProductionLine ||--o{ Asset : locates
    Asset ||--o{ Incident : reports
    Incident ||--o{ IncidentPhoto : includes
    Asset ||--o{ WorkOrder : needs
    WorkOrder ||--o{ WorkOrderHistory : records
    WorkOrder ||--o{ WorkInterval : tracks
    WorkOrder o|--o{ StockMovement : consumes
    SparePart ||--o{ StockMovement : balances
    Factory ||--o{ DocumentVersion : owns
    DocumentVersion ||--|| DocumentFile : stores
    DocumentVersion ||--o{ DocumentChunk : indexes
    ChatSession ||--o{ ChatMessage : contains
    ChatMessage ||--o{ ChatSource : cites
    DocumentChunk ||--o{ ChatSource : supports
```

## API and evidence flow

Paths after login are relative to /api/v1/factories/{factoryId}. The server checks current access and object eligibility on each request. Raw uploads and citations use the same HTTPS origin as the SPA.

```mermaid
sequenceDiagram
    participant U as Browser
    participant A as API
    participant D as PostgreSQL
    participant W as Worker
    U->>A: POST /api/v1/auth/login
    A-->>U: Short access token and secure refresh cookie
    U->>A: POST documents then review and approve by role
    A->>D: Version, bytes, metadata and ingestion state
    W->>D: Claim and index eligible evidence
    U->>A: POST chat then chat/{session}/messages
    A->>D: Retrieve scoped chunks and record source references
    A-->>U: Supported excerpt or abstention
    U->>A: GET chat/{session}/messages/{message}/citations/{version}/{ordinal}
    A->>D: Recheck owner and active document
    A-->>U: Authorized evidence or denial
```

## Backup and restore

Close browser tabs first. Use a seeded, running, disposable demo with an approved manual, cited chat, assigned order, incident photo and opening stock. Keep the checkout unchanged. Source writes pause during backup. Allow time for shutdown and reconnection.

```powershell
python scripts/release.py backup portfolio --snapshot rehearsal
python scripts/release.py failure-test portfolio --snapshot rehearsal
python scripts/release.py restore recovered --snapshot rehearsal --port 24443
python scripts/release.py verify recovered
python scripts/release.py stop recovered
```

1. Backup stops API and Worker, computes counts and ordered row digests for all public tables, checks PDF metadata, reconstructs running balances and on-hand quantities, and checks migration IDs against source. It streams a custom-format dump through memory and repeats the checks before restarting in a finally block. There is no separate file share. DocumentFile and IncidentPhoto include the actual bytes. The SPA is rebuilt from source.
2. The encrypted package holds the dump, SHA-256 manifest, attachment hashes, Compose recipe, build definitions, offline profile and synthetic role settings. The controller verifies the written temporary file before renaming. Existing snapshot names are refused. Treat console manifests as private operational evidence. Do not copy them to Git.
3. Storage is under %LOCALAPPDATA%\FactoryMindRC with a user-only ACL. Windows DPAPI protects snapshots, runtime configuration and bootstrap credentials. The role handout is readable plaintext inside the restricted folder. Restore needs the same Windows user profile and key material, matching checkout and trusted development certificate. Database, JWT and PFX passwords are regenerated. Keep the original protected bootstrap file if future administration is required. Restore does not provision accounts or run the seed again.
4. Restore validates integrity and configuration before provisioning. Only a new name and separate port are allowed. It requires an empty public schema, runs pg_restore in one transaction with exit-on-error, runs EF explicitly, then compares every table and attachment before starting writers. Browser verification adds new login, audit and chat rows after the comparison. Compare the recorded pre-start manifest, not later live totals.
5. The failure test uses invalid in-memory copies. For a failed restore, leave the source in place and stop the failed target if it was created. Preserve evidence, diagnose the failure and retry with a new name. If startup or verification fails after recovery, return to the original URL and run start and verify on the original name. Never repoint a recovery job at an existing database. Changes made only on a recovery target are not synchronized back.
6. Stop preserves data. For deliberate disposal, check the printed random project ID against the intended name and inspect its labeled resources in Docker Desktop. Remove only that project's containers, network and volumes after approval. Retain protected recovery material according to your own retention policy. Never run a global prune.

## Limits

This is a single-host Windows demonstration. The dump and sorted row digests must fit memory. Recovery covers the last verified snapshot, with no continuous archive, off-host redundancy or guaranteed recovery time. Shared synthetic passwords, developer TLS, local Docker secrets, Development diagnostics and database-owner connections are unsuitable for public use. Use independent credential management, least privilege, production ingress, off-host encrypted backups, monitored recovery and production-scale testing before considering public service. The authorization checks and offline citations do not measure real-model quality.
