# Release readiness · Tasks 46–48

Local review on 2026-12-27 against [accepted main 3b7bb0e](https://github.com/nguyentandung-dev/factorymind/actions/runs/52135973431). The successful push workflow belongs to the baseline. See the [release gates](../release-gates.md) for the accepted scope.

## Trust boundaries and findings

Protect factory records, files, session credentials and decision history from unrelated users, stale grants, foreign browser origins and untrusted uploads or retrieved text. The browser, API, database, worker, parser and optional AI provider cross separate trust boundaries.

| Boundary | Controls reviewed and changes | Remaining limits |
| --- | --- | --- |
| Login and session | Five-minute HS256 tokens with issuer, audience and lifetime validation. Live session, security stamp, disablement, lockout and grants checked. Bearer stays in memory. Seven-day Secure, HttpOnly, Strict __Host refresh cookie uses digest storage, rotation and family revocation on replay. Five failures trigger 15-minute account lockout. Added IP admission control at 30 login attempts per 10 seconds with no queue. | Process-local counters reset on restart. Shared IPs can share limits. Validate ingress address handling and distributed enforcement before scaling. |
| Factory and object access | Server checks membership and roles, operator incident ownership, technician assignment, chat ownership, current citation eligibility, notification recipient and administrator audit access. Browser checks cover direct denials as well as hidden navigation. | Synthetic role combinations only. Recheck deployment-specific grants. |
| Browser and caching | The custom mutation header and strict cookie remain. Added API checks for exact Origin when present and Fetch Metadata restrictions. No cross-origin CORS grant. Centralized private no-store including errors, nosniff, no-referrer, frame denial and CSP restrictions on framing, base and form target. | Origin metadata can be absent outside browsers. Authorization remains mandatory. Verify TLS termination and public host mapping at ingress. |
| Files and capacity | Added four concurrent upload slots per process shared across authenticated photo and PDF routes. Rejections return 429. PDF now rejects client Content-Disposition consistently with photos. JPEG/PNG input is limited to 5 MiB, one frame, 8192 pixels per side and 16 MP, normalized to JPEG with two decode slots. PDFs are limited to 10 MiB, 250 pages and one million characters. Encrypted documents are rejected. Parser child uses a clean environment, heap limit and 15-second deadline. | The child has no OS sandbox guarantee. Malware scanning and infrastructure resource isolation remain outside this check. |
| AI and content | Previously the instruction screen could see different Unicode forms. Added compatibility normalization and format-character removal for questions and passages before screening. Preserve citation text, constrain evidence IDs, recheck access and abstain without support. Suggestions require user confirmation. | Heuristics cannot guarantee instruction isolation. Offline mode tested without paid AI. A configured local provider failure returns 503, with no silent provider switch. |
| Secrets and logging | Preview uses disposable runtime credentials outside source. Audit records use metadata and request logging uses route templates. No preview secrets or generated captures belong in the patch. | Pattern scan found three existing runtime generators in preview-ci.sh and no added matches. Pattern checks cannot prove absence of secrets. No production secret store or live data inspected. |

NuGet restore used force-evaluate, audit enabled, all dependencies and low severity across eight projects. No advisory warnings. npm ci audited 78 packages and npm audit --audit-level=low reported zero vulnerabilities. No critical or high advisory reported by these checks. Coverage depends on registry data and excludes OS and container packages. No gate or severity threshold was relaxed.

## Local verification

- Windows Release build with .NET SDK 10.0.405, zero warnings and errors. scripts/test-ci.ps1 passed 22 unit, 116 integration and 7 architecture tests. Separate build output and bin/obj exclusions avoided stale nested build artifacts. Node 20.19.5 and npm 11.6.0 passed clean install, typecheck and Vite build. Hosted Linux uses Node 22.
- EF detected no pending model change. Applied migrations to a fresh pinned pgvector PostgreSQL 16 database and repeated the update. No schema change required.
- Request-policy tests cover origin decisions, headers, limits and AI screening. Initial tests shared one unknown client address and exhausted the new login allowance. The test host now assigns distinct client addresses per scenario and retains shared identity within each scenario.
- Transaction tests cover refresh rotation, concurrent incident linking, labor and closure contention, stock races and rollback. Worker checks cover maintenance generation, ingestion lease ownership and retries. Notification retry now competes across three worker scopes with deduplication assertions.
- All nine Chrome tests passed in 1.8 minutes on a fresh database after tightening the final-cost assertion to select the exact heading. Chrome against trusted local HTTPS with API and worker covers administration and disabled sessions, operator incident reporting, corrective assignment and execution, preventive generation through technician checklist and acceptance, spare parts, offline evidence and abstention, suggestion review, reporting and operator denials. Browser tests include keyboard focus, dialog dismissal and narrow navigation.
- Nine views checked at 1440×960, 768×1024, 390×844 and 320×740. Incident and work-order actions originally overflowed at 320 pixels. After wrapping actions and updating form controls all 36 checks fit the document and dialog widths. Captured 28 PNGs outside source. Coverage is Chrome emulation, without physical-device or screen-reader validation.

## Synthetic API measurements

Run node frontend/measure.mjs once on a fresh isolated trusted localhost preview before other browser fixtures. Supply FM_PREVIEW_PORT, FM_PREVIEW_PASSWORD for the disposable preview administrator, a unique FM_REVIEW_USER and disposable FM_REVIEW_PASSWORD via the environment. The script writes synthetic records. Discard that database after review.

One factory, area, line and model, 12 conveyor drives, 24 incidents, 12 orders (8 draft, 4 closed), 12 parts and two additional users. One user combines manager, supervisor and operator roles. The other is a technician. Four closed jobs each contribute one confirmed hour of labor at USD 24 and one hour of downtime. Dashboard reconciliation yielded four hours down, one-hour MTTR and USD 96.

Windows host, AMD Ryzen 7 4800H (8 cores, 16 threads), 63.4 GiB RAM. Docker reported 16 CPUs and 31.1 GiB RAM. Local Release API in Development preview mode, worker active, PostgreSQL in Docker and headless Chrome 159.0.8154.113 on the same shared machine.

One authenticated browser session, round-robin GETs with no think time, 25 warmups then 500 measured requests per concurrency level (100 per route). Lists for assets, incidents and orders use page one with 12 rows. Dashboard spans UTC calendar dates from 48 hours before setup to 24 hours after. Browser timing includes fetch through full response body, no-store, 15-second timeout. Errors include network failures and non-200 responses. Percentiles use nearest rank over successes. Throughput divides all measured requests by elapsed wall time.

| Route | 1 in flight P50 / P95 (ms) | 4 in flight P50 / P95 (ms) |
| --- | ---: | ---: |
| Assets | 15.70 / 17.80 | 17.80 / 23.00 |
| Incidents | 14.10 / 15.60 | 16.50 / 20.60 |
| Work orders | 14.00 / 16.90 | 16.10 / 20.10 |
| Parts | 14.00 / 16.30 | 16.40 / 21.00 |
| Dashboard | 26.90 / 31.30 | 30.40 / 37.20 |
| Mixed | 14.80 / 28.10 | 17.50 / 33.10 |

| Concurrency | Elapsed (ms) | Requests/s | Errors |
| ---: | ---: | ---: | ---: |
| 1 | 8558.90 | 58.42 | 0/500 |
| 4 | 2505.50 | 199.56 | 0/500 |

Single short warm runs on loopback with other processes active. These figures describe small authenticated reads only. They cannot establish production capacity, tail stability, multi-user fairness or performance for login, writes, uploads or AI. No performance threshold was assumed.
