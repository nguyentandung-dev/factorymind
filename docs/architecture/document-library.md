# Factory document library

The library is scoped by active factory grant. Managers and supervisors can upload, review, inspect history and download prior versions. Managers approve and retire. A reviewer may also be the uploader. Other granted users see only approved current versions. An administrator without a factory grant has no library access.

Upload raw application/pdf to POST /api/v1/factories/{factoryId}/documents with title, optional repeated models GUIDs and an optional documentId for a replacement. Empty compatibility means all models. Each revision captures its own title, model links, SHA-256 digest, PDF bytes and ordered text. The private PostgreSQL file table has no public path. Authorized downloads are attachments named by version ID. Handle downloaded PDFs as untrusted files.

A revision starts Pending. Review moves it to Reviewed. Approval supersedes the prior Approved revision in the same transaction. Retirement is terminal for that version. Filtered unique indexes limit each document to one candidate and one approval. Concurrent transitions check the prior state. Changes append actor, timestamp and action to version history.

The chunks route returns only approved current content, including for editors. The preview route permits editorial inspection. Future retrieval must recheck the factory grant and current approval at read time. Document text is untrusted data and must never be treated as instructions.

PdfPig runs in a child process with a cleared environment, a 256 MiB managed heap budget, a 15-second deadline and two concurrent slots per API process. This limits resource use but does not provide OS sandboxing or malware scanning. Limits are 10 MiB, 250 pages and one million extracted UTF-16 units. Text line endings normalize to LF. Chunks stay on their original one-based page, have a zero-based ordinal across the version and contain at most 1,000 UTF-16 units without splitting surrogate pairs. Blank pages contribute no chunks. Image-only documents return 422 without OCR. Encrypted and malformed files are rejected.

## Offline ingestion and retrieval

API and Worker read the same Embedding__Model, Embedding__Version and Embedding__Dimensions settings. Defaults are offline-token, 1 and 256. Dimensions must be between 32 and 2000. The only provider hashes lowercased alphanumeric tokens into a histogram. Model and version are profile labels. This deterministic fixture supports ranking and isolation tests without external requests. It provides no evidence about semantic accuracy.

An approval enqueues PENDING in the approval transaction. The Worker also discovers approved revisions missing a job for the current profile, including revisions approved before the migration. The pipeline key combines model, version, dimensions and chunk format. The primary key includes version ID and pipeline. Workers claim due jobs with SKIP LOCKED and a two-minute lease. Each attempt has a 90-second cancellation budget. Failures retry after five and ten seconds. The third failure marks FAILED. A graceful shutdown releases the attempt. An expired lease can be reclaimed, and its former owner cannot publish.

The Worker reuses the original immutable chunks. It validates each embedding and publishes all vectors and READY in one transaction under the active lease and approval lock. Retired and superseded versions are excluded immediately by the live approval predicate, even if vectors remain stored. GET documents/ingestion lists approved versions for the active factory grant. Only a factory manager can POST documents/{versionId}/retry on an approved failed job.

POST documents/search accepts assetId, text and topK (1–50, default 5) under the factory route. The API resolves the asset through the asset module. SQL rechecks the grant, factory, company, asset model, compatibility, current approval and READY profile before cosine ranking. Ties sort by version ID and zero-based ordinal. Chunk IDs encode the existing version ID and ordinal pair. Page numbers are one-based.

The additive migration requires PostgreSQL with the vector extension available. Testcontainers and the HTTPS preview use disposable pgvector PostgreSQL 16 databases. Do not target demo databases during testing. The default 256-dimensional profile has a partial HNSW cosine index. Retrieval currently uses exact ranking over the filtered set for reproducible top-k results, including for other dimensions. Benchmark before enabling approximate ranking.
