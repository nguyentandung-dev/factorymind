# Incident management

## Phase 04 decisions

These defaults cover business rules left open for owner review. No incident operation changes equipment status. Only [corrective work order creation](work-orders.md) can link a report. No AI decision or public transition endpoint is available.

### 16 · Reporting and visibility

Use the authenticated HTTPS session and a live matching role grant at an active factory under an active company. Grants at different factories do not combine. Operators report and track their own incidents only. Supervisors read all incidents in their granted factory and perform manual triage and dispositions. Other roles, including Admin, have no implicit access. When both roles apply at one site their permissions combine there. Inaccessible factories, records and photos return 404. Missing authentication returns 401 and a disallowed operation within an accessible factory returns 403.

An active asset means a non-retired machine on an active line and area in the selected factory. Stopped machines and machines in maintenance can have incidents. Historical reports remain visible after an asset moves or retires. Capture the asset code, name and location at report time. Require a description of 1–4000 trimmed characters, explicit production stoppage (yes or no), and detected time with a UTC offset, no later than server time. No automatic backdating cutoff. Store times in UTC. Generate a globally unique INC-prefixed identifier, start in REPORTED and record the authenticated reporter. No edits or deletion of submitted reports.

### 17 · Photos

The reporting Operator may attach up to five photos while REPORTED. Upload a single raw JPEG or PNG per request, at most 5 MiB, 8192 pixels per side and 16 megapixels. No multipart filenames, paths or remote URLs. Validate the declared type, signature, dimensions and complete decode. Re-encode the decoded pixels as JPEG without embedded metadata. Store only the normalized bytes in PostgreSQL under a generated UUID, outside the public web root. Downloads require access to the exact factory, incident and photo, use an attachment disposition and disable caching and MIME sniffing. No direct static links or overwrite/delete paths.

### 18 · Manual triage

A Supervisor may triage a REPORTED incident once. Supply a category (Mechanical, Electrical, Controls, Safety, Quality or Other), priority (Low, Medium, High or Critical), notes of 1–2000 characters and an explicit future SLA target with UTC offset. This is a manual deadline without automatic scheduling or escalation. Triage notes are visible to the reporter and serve as the transition reason.

### 19 · Lifecycle

The normal path is REPORTED → TRIAGED → LINKED_TO_WORK_ORDER → RESOLVED → CLOSED. Manual triage and linkage to a real corrective order are enabled. The last outstanding order acceptance resolves the incident. Closing the last linked order closes the incident. See [work execution](work-execution.md). A Supervisor may instead mark a REPORTED or TRIAGED incident REJECTED or DUPLICATE with a mandatory reason of 1–1000 characters. Both outcomes are terminal. A duplicate must name a different open original (REPORTED or TRIAGED) for the same factory and asset. An original with incoming duplicates cannot be rejected or marked duplicate. Chains and cycles are forbidden. The original's details are never granted through the duplicate.

History includes the initial report, attachments and decisions with server-side UTC timestamps, actor IDs, username snapshots and a reason or action description. Persist events with the change in one transaction. Reject stale decisions with 409 using the version returned by the detail endpoint. Database triggers forbid history edits, deletion and truncation.

## API

All endpoints below are relative to `/api/v1/factories/{factoryId}/incidents`. Use GET on the collection for paged search by code, asset or description with [scoped filters and stable pagination](work-orders.md). POST reports to the collection. GET `/{id}` for detail, history, photo IDs and version. POST `/{id}/photos` to add a photo and GET `/{id}/photos/{photoId}` for authenticated download. POST `/{id}/triage` or `/{id}/disposition` with the current version to decide a report. Unexpected JSON properties are rejected. No client-supplied actor, code or initial state is accepted.
