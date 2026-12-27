# Tasks 49–50 · Local release gates

2026-12-28 · Local checks passed on the Phase 11 changes based on `3b7bb0e`. The owner accepted Tasks 46–50 for the local release candidate. Hosted CI is tracked separately in GitHub Actions.

| Gate | Result | Local evidence |
| --- | --- | --- |
| Release build and tests | Zero warnings or errors. 22 unit, 116 integration and 7 architecture tests passed. | final-build.log, final-tests.log |
| Schema | EF found no pending model changes after supplying the missing design-time connection setting. | model-recheck.log |
| Frontend | npm reported zero vulnerabilities at install. TypeScript and Vite passed. All 9 Chrome tests passed. | npm.log, web.log, chrome.log |
| Source startup | First project failed its health probe. The subsequent isolated portfolio project passed startup, seed and browser verification. Backup restarted it successfully. | init.log, portfolio.log, backup.log |
| Snapshot protection | Truncated package and wrong dump checksum rejected before restore. | failure.log |
| Recovery integrity | Before writers started, all 48 table counts and ordered row digests matched, including 2 PDFs and 2 photos with matching attachment hashes. Ledger checks passed. 14 migrations and pgvector 1.0.0 verified. | recovery.log |
| Recovered browser | Operator incident and photo control, technician assignment, restricted actions, offline answer, cited PDF page and operator audit denial passed twice in 4.2 s and 3.6 s. | recovered-verify.log, recovered-repeat.log |

The first recovery browser run timed out after the data comparison succeeded. The test now waits for the selected conversation ID to change before filling the question. TypeScript passed again. Only the recovered project received new verification logins and chat activity. The snapshot and restore were reused. Live row counts can change after startup.

Both HTTPS health probes returned 200 on localhost ports 23443 (portfolio) and 24443 (recovered). Both projects remain running. Private logs are under `%TEMP%\fmrc-23443` and may expire. Keep raw manifests and credentials out of Git.

See [recovery limits](release.md) and [security and performance findings](architecture/release-readiness.md). This assessment covers the local offline demo only.
