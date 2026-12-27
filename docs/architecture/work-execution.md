# Corrective work execution

## Task 23 · Execution

The existing DRAFT → APPROVED → ASSIGNED flow stays in place. A factory Supervisor can add required or optional checklist items before work starts. Two required checks (carry out the corrective work and verify the result) are included at start, including for orders created before this upgrade. Technicians cannot remove or waive required checks.

Only the active assigned Technician at the same active factory may start, update progress (0–100), mark checks, add notes, log time, pause, resume or submit. Starting changes ASSIGNED → IN_PROGRESS. Hold requires a reason and changes IN_PROGRESS → ON_HOLD. Resume requires a reason and returns to IN_PROGRESS. Execution edits are allowed only in progress. Submit requires all mandatory checks and a work summary, sets progress to 100 and enters IN_REVIEW. Reassignment remains limited to ASSIGNED. Invalid transitions and stale versions return 409.

## Task 24 · Time

Record labor and downtime independently. Each interval needs explicit UTC or offset timestamps, normalized to UTC. Intervals are half-open, positive, no longer than 24 hours each, and cannot end in the future. Longer spans can be split at adjacent boundaries. Retrospective entries are allowed for field work recorded later. Labor cannot overlap for one technician across any orders. Downtime cannot overlap within one order but may overlap across orders. A technician may remove an incorrect unconfirmed interval during execution. Changes are audited.

Supervisor acceptance confirms the order's intervals together. Order totals show confirmed time separately from pending entries. The Supervisor's asset totals sum confirmed labor and merge confirmed downtime on that factory's asset across orders. Adjacent, nested or partially overlapping outages count each instant once. Technicians cannot query other orders through these totals.

## Task 25 · Review and closure

Only a different factory Supervisor may reject, accept or close. A dual-role user cannot review their own execution. A rejection requires a reason, returns IN_REVIEW → REWORK and clears required checks for fresh verification. The assigned technician restarts REWORK → IN_PROGRESS and submits again. Acceptance requires a confirmed outcome and root cause and changes IN_REVIEW → COMPLETED. A Supervisor closes COMPLETED → CLOSED with a reason. Closed work is read-only.

Completion and closure append immutable asset maintenance events without changing machine status. An incident remains LINKED_TO_WORK_ORDER until all its orders are COMPLETED or CLOSED, then becomes RESOLVED. Only the final closure advances RESOLVED → CLOSED. Standalone orders do not affect incidents. No work begins, holds or closes automatically based on equipment status.

## Task 26 · Commands and consistency

POST execution commands relative to the order URL. Every command requires a current version. Include an Idempotency-Key for retries. Execution commands require the key. Existing approval and assignment requests without a key retain their original optimistic-concurrency behavior. A matching committed retry by an authorized actor returns success without additional changes. Reusing a key with a different command or payload returns 409. Failed commands consume no key.

Each write rotates the order version and appends an actor and UTC timestamp to the history. Order, audit, receipt, time confirmation, incident and asset history changes commit or roll back together. Incident row locking serializes new links and sibling decisions before checking unfinished work. Labor writes serialize by technician. Authentication and current factory grants apply even on retries.
