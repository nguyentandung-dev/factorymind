# Notifications, factory metrics and audit

## Delivery

The worker checks committed facts every five seconds in its own database scope. A failed insert leaves those facts available for the next poll. Each sweep inserts at most 500 rows. A unique recipient and event key plus conflict handling preserve read state across duplicate deliveries, restarts and concurrent workers. There is no email sender.

- Each ASSIGN or REASSIGN history ID identifies one event for the technician named in that record.
- Each unfinished order past its deadline produces one overdue reminder per recipient. It goes to the current technician, or to the creator (plan owner for generated work) while unassigned. This is a current-state check. An order finished before a sweep needs no reminder.
- Each transition to READY or FAILED creates a separate ingestion audit ID. The uploader and approver receive the result once each, even when they are the same person. A later processing attempt can produce a new result.

GET /api/v1/notifications supports unread=true and an exclusive before ID. PUT /api/v1/notifications/{id} accepts a read boolean. Both require the signed-in recipient and active factory access. Notifications are historical and grant no access to the referenced object.

## Dashboard

GET /api/v1/factories/{factoryId}/dashboard requires a current Manager grant at that active factory. Supply from and to as inclusive UTC calendar dates (YYYY-MM-DD). The query reads one repeatable snapshot. Each metric uses its own event date. Counts can be zero. Missing measurements are null and appear as N/A.

| Metric | Definition |
| --- | --- |
| Incidents | Reports submitted during the period, including later dispositions. Detection time does not determine inclusion. |
| Work orders | Orders created during the period, including drafts and generated preventive orders. |
| Overdue | Deadlines in the period that have passed and remain unfinished now. COMPLETED and CLOSED orders are excluded. This is not a reconstruction of past backlog. |
| Confirmed downtime | Intersect downtime intervals from COMPLETED or CLOSED work with the half-open UTC window. Union the intersections per asset and sum asset-hours. No intervals gives N/A. |
| MTTR | Mean recorded repair downtime in hours per corrective order accepted in the period. Use each order's entire confirmed downtime, including portions outside the period. Preventive occurrences are excluded. No qualifying repairs or any repair lacking downtime gives N/A. This measures repairs separately even when they share an outage. |
| MTBF | Observed operating hours divided by verified failures over that exposure. The current model has no operating-time observations. Return N/A. Calendar hours minus downtime would assume continuous operation. |
| Maintenance cost | For orders accepted in the period, add confirmed labor at each interval's captured rate and issued parts less returns at the recorded issue price. Round labor per interval to seven decimal places, ties to even. Never mix currencies or apply current prices. A missing labor rate or no posted costs gives N/A. Returns may revise totals until closure. |

### Manual check

The integration fixture records three three-hour repairs. On March 2 UTC, asset A contributes midnight to 02:00 and 01:00 to 04:00, or four hours after merging. Asset B contributes 03:00 to 06:00, giving seven asset-hours. Including the previous day's 23:00 start gives eight asset-hours. The wider range includes three acceptances and MTTR is nine divided by three, or three hours. Two priced labor entries each contribute 3 × 12 in separate currencies. Issuing three USD parts and returning one adds 2 × 12.3456 USD. The result is EUR 36 and USD 60.6912. A fourth, overdue draft adds no confirmed time or cost.

## Audit access and retention

Only Admin can GET /api/v1/audit. Optional exact filters are factory, actor, entity, entityId, action, from and to. Dates use the same inclusive UTC convention. Read newest IDs first, then use the last ID as exclusive before with size 1 through 100 (default 50). A concurrent insert cannot shift older entries between pages. Global account and company events may have no factory. The zero actor UUID denotes offline provisioning or the ingestion worker. Generated orders record the plan owner.

The additive migration starts a central command history. Existing module histories remain in place. No prior event is reconstructed. Each successful business write stages metadata in its own transaction. AI suggestions record generation and Accepted, Edited or Rejected decisions. Confirmed handovers and AI work orders have distinct actions. Unsaved previews are reads. Authentication/session housekeeping and inbox read flags are outside the business history.

The only audit fields are ID, UTC time, actor UUID, optional factory UUID, entity type and UUID, and a controlled action. No request bodies, credentials, tokens, document text, prompts, chat content, notes or review reasons are copied. There are no write routes for audit records. PostgreSQL rejects update, delete and truncate operations on the central history.
