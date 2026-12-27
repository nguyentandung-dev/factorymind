# Preventive maintenance

## Plans and access

A Supervisor with a live grant at the active factory can use **Maintenance**. The HTTPS routes under `/api/v1/factories/{factoryId}/maintenance` are GET with `month=YYYY-MM-01` and optional `assetId`, POST to create, PUT on `/{id}` to replace settings with the current version, and GET on `/{id}/history`. A plan stays on its original machine. Pausing is allowed even when that machine is unavailable. Creating or activating a plan requires a non-retired asset on an active line and area at the factory. Stopped equipment and equipment under maintenance can still be serviced.

Each edit records the actor, UTC timestamp and immutable settings snapshot. A stale edit returns 409. The last editor sponsors generation. Worker execution rechecks that Supervisor's access and the asset's eligibility. A different authorized Supervisor can review and save a plan to assume responsibility. The draft history identifies the Worker and stores the sponsoring actor ID.

## Calendar rules

- Start is a local date from 2000 through 2200. Use UTC or an IANA time zone such as Asia/Ho_Chi_Minh. Specify a positive integer interval from 1 through 365. Daily and weekly intervals count calendar days and seven-day weeks from the original start.
- Monthly dates use the start day, clamped to the target month's last day. A January 31 plan runs February 28 or 29, then March 31. A February 28 start stays on the 28th.
- Generation starts at local midnight. A clock gap advances to the first valid minute. Ambiguous midnight uses its first occurrence. A deadline is the last PostgreSQL microsecond before midnight following the due date. Add 0–365 local days to the scheduled date to get the due date. Zero means the scheduled day. DST can change the elapsed hours.
- The plan date, not the viewer's time zone, selects the calendar month. Both generated and projected occurrences appear. Refresh after a Worker tick to see new orders. Open work becomes overdue strictly after its deadline. Completed, closed and cancelled statuses are exempt. Future deadlines are upcoming. This phase does not add a work-order cancellation command.
- A past start backfills missed dates in order. Pausing hides projections and invalidates outstanding claims. Already generated orders remain visible. Resuming skips dates before the local resume day, including pre-pause backlog. Today's date is eligible once. Changes retain the latest generated local date as a lower bound and never rewrite existing orders.
- Supply 1–46 distinct required checks, up to 160 characters each. The corrective defaults “Carry out corrective work” and “Verify the result” are reserved. Scheduled work uses its own checklist. The source plan revision, local day, scheduled UTC instant and deadline are frozen when the draft is created.

## Worker operations

Apply the PreventiveMaintenance migration before starting the API and Worker. Both use the same FactoryMind connection string. Without it the Worker logs a warning and disables scheduling. The Worker starts immediately and polls every 15 seconds, processing at most 32 dates per pass. It never approves, assigns or changes an asset's status.

PostgreSQL row locks with SKIP LOCKED coordinate claims. Each attempt persists a new token and a lease before generation. A second transaction locks the same active plan and checks the token. WorkOrders stages the DRAFT, checklist and audit entry. The occurrence, order and cursor commit together. The composite primary key is plan ID plus scheduled local day. Each occurrence references a unique order. The public corrective request-key alphabet excludes the Worker prefix.

Failures or shutdown leave the claim recoverable. Retries become eligible after 1, 2 and 4 minutes. After the fourth attempt its final 8-minute lease expires and the plan displays **Retry limit reached**. Check access, equipment and database health, then save the plan to reset attempts. Shutdown cancels the polling loop and propagates cancellation to the transaction. A committed occurrence is never generated again.

The MaintenanceDeadlineV1 contract provides the factory, asset, plan, local day, work order, deadline and time zone for Task 43. No notification publisher, recipient selection or delivery is included.

## Verification

Run the [local CI checks](../../README.md#continuous-integration) and [trusted HTTPS preview](administration.md). The PostgreSQL tests use independent scopes and a controllable clock. They cover a deferred commit failure, bounded retry exhaustion, fresh Worker instances, competing claims, pause and resume, immutable snapshots, role and factory isolation, and deadline indicators. The Chrome test waits for the real Worker to generate an overdue draft and checks its checklist, mobile views and history.
