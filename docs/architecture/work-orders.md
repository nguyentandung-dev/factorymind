# Corrective work orders

## Scope and permissions

The service uses the actor from the authenticated HTTPS session and live role grants at the requested active factory. An inactive company or a missing factory grant hides the factory. A role in another factory grants no rights here.

| Role at the factory | Access |
| --- | --- |
| Supervisor | List and inspect all orders, create drafts, approve, assign and reassign. The creator may approve their own draft. |
| Technician | Read currently assigned orders and their history in My Work. No access to other orders or the assignment directory. |
| Operator | Track the order code in their own incident history. No work order detail access. |
| Manager or Admin alone | No work order permissions. |

Roles combine only at the same factory. A dual-role Supervisor and Technician can open either list. An assignment does not grant incident details, photos, account administration or permission to change equipment state.

## Task 20 · Incident lookup

The incident list accepts q, status, priority, assetId, from, to, asOf, page and size. Search matches report or order code, asset code or name, location, reporter and description. Priority includes Unrated. The dates are inclusive UTC calendar dates based on detection time. GET `/incidents/assets` under the factory returns only assets from visible reports, including historical equipment.

Results sort by reported time descending then incident UUID ascending. The response includes a server asOf timestamp. Send it back when paging to exclude newer reports. Filters and refresh start a new window. Current permissions and state are always re-evaluated, so grant or status changes may change the results. The newest history entry appears first. Supervisors can open each linked order from the timeline.

## Task 21 · Creation and retries

Use the HTTPS collection `/api/v1/factories/{factoryId}/work-orders`. GET lists orders by due time then UUID. Supply mine=true for My Work. Paging starts at 1 with default size 20 and maximum 100. GET `/{id}` returns order details, version and history.

POST a title (1–160 characters), description (1–4000), assetId, priority (Low, Medium, High or Critical), dueAt (future timestamp with explicit offset), and optionally incidentId. A non-retired asset with active location ancestors is required. For linked work, the incident must reference that asset in that factory and already be triaged. The form copies its priority and description as editable defaults. The due date is independent of the incident SLA.

Use a fresh Idempotency-Key header for each intended creation. Keys are case-sensitive, 1–128 ASCII letters, digits or `-_.:`. The client keeps the key for the lifetime of one creation form, including session refresh and submission retries. A failed database transaction does not consume the key.

The database scopes a key to factory and creator. A transaction-scoped PostgreSQL advisory lock serializes matching requests. A unique index enforces the key constraint. The service compares a fingerprint of the typed payload, independent of JSON property order. A successful creation returns 201. A matching retry returns 200 with the same order ID and its current state, without another event. A changed payload under that key returns 409. A different key permits a distinct order, even for the same incident.

The first linked draft advances TRIAGED to LINKED_TO_WORK_ORDER. Additional orders retain that status and append their own links. The incident module locks the source row and stages the change. One transaction commits the order, key, order audit, incident change and timeline event. A standalone order has no incident reference. Neither path writes to equipment status.

## Task 22 · Approval and assignment

POST `/{id}/approve` with version for DRAFT → APPROVED. GET `/technicians` returns eligible technicians for this factory. POST `/{id}/assign` with version and technicianId for APPROVED → ASSIGNED. Reassignment retains ASSIGNED, requires a different eligible technician and a reason of 1–1000 characters. Disabled, locked and out-of-factory accounts are ineligible. The target account is locked during assignment to coordinate with grant changes. Revocation removes access without rewriting history.

Every write rotates the order version. A stale, repeated or out-of-sequence decision returns 409. Reload and review before making a new decision. History retains the authenticated actor ID and username, server UTC time, old and new states, prior and new technician identity and reason. A database trigger rejects edits, deletion and truncation. See [work execution](work-execution.md) for time tracking, review, closure and idempotent retries.

## Verification

Run the [local CI checks](../../README.md#continuous-integration) and [trusted Chrome preview](administration.md). Migrate the disposable PostgreSQL database through IncidentManagement and CorrectiveWorkOrders to WorkExecution. The tests exercise concurrent retries, a forced commit failure, duplicate payload conflicts, scoped pagination, competing approvals and assignments, revocation and mobile My Work.
