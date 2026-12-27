# Spare parts and maintenance costs

## Permissions and closure

The API uses the authenticated HTTPS principal and current factory grants. An inactive factory or company, a missing grant, and an out-of-scope resource do not expose inventory. Roles combine only within one factory.

| Factory role | Inventory | Order materials |
| --- | --- | --- |
| Manager | Manage parts, prices, minimums, compatible models and labor rates. Adjust stock with a reason. View the ledger. | No order access from this role alone. |
| Supervisor | Read catalog, rates and ledger. | Inspect all local orders, see cost breakdowns, issue and return during IN_PROGRESS, and return unused stock in COMPLETED before closure. |
| Technician | No factory inventory administration or pricing. | Only currently assigned orders. During IN_PROGRESS, see available compatible stock, issue and return. Movement quantities and reasons are visible, prices and totals are hidden. |
| Admin or Operator alone | None | None |

No movements are allowed on draft, approved, assigned, held, in-review, rework or closed orders. Resume or restart before continuing execution. A return must identify the original issue for the same order, factory and part. It cannot exceed the outstanding quantity. A Supervisor should reconcile unused parts before closing. A later stock count adjustment never alters a closed order's cost. Replaying an already committed request after closure is a read of its original receipt, subject to current access.

## Catalog and ledger

The factory route is `/api/v1/factories/{factoryId}/parts`. GET lists parts and the rate history. POST creates a part at zero stock. PUT on `/{id}` requires the current version. Codes are trimmed, uppercase and unique per factory. Code and unit remain fixed for historical reconciliation. Quantities support three decimal places, prices and hourly rates four, each from zero through 999,999,999. A balance strictly below its minimum is flagged. An empty model list means all models. Selected model references must be active and local. Model restrictions apply to new issues. A later mapping or price change cannot invalidate the return of an earlier issue.

Use GET or POST on `/{id}/movements`. Every movement requires a reason and an Idempotency-Key of 1–128 ASCII letters, digits, dots, colons, underscores or hyphens. ADJUST accepts a nonzero signed difference. ISSUE and RETURN accept positive quantities and require the work order ID and version. RETURN also requires the issue ID. The server determines the stock direction and prices. The ledger stores the actor, UTC time, reason, signed quantity, resulting balance, unit cost, currency, movement ID and applicable order and issue references.

PostgreSQL serializes identical factory/actor/key requests, then locks the order and stock row in that order. The movement itself is the receipt. The same payload returns the original ID. A changed payload conflicts. A failed transaction consumes no key. An accepted movement rotates the stock version and, for order movements, rotates the order version and appends to its history. A deferred trigger checks the prior ledger balance plus the signed movement against the stored balance. All changes commit together. Updates, deletes and truncation of movements and rates are rejected by database triggers. To correct a count, post a new adjustment.

## Historical valuation

A Manager posts a new factory rate to `/rates`. Labor snapshots the latest recorded rate ID at logging time, including for retrospective entries. Later rates never backfill earlier time. An entry made before rates existed, or before a rate was configured, stays unpriced. The report flags those confirmed entries and labels totals partial. An explicit zero rate is a priced entry. Only labor confirmed through acceptance contributes to costs. Pending labor, downtime and stock adjustments are excluded.

GET `/orders/{orderId}` reads movements, order state and labor in one repeatable-read transaction. The Supervisor view computes each currency separately using decimal arithmetic. Currency is an uppercase three-letter code. There is no currency conversion.

- Net parts cost is issued quantity times the issue price minus returned quantity times that same price. Returns also inherit the original currency.
- Labor cost uses elapsed ticks multiplied by the captured hourly rate, divided by ticks per hour. Round once per interval to seven fractional digits, ties to even. Parts retain all seven digits of the quantity and price product.
- Totals sum confirmed labor and net parts. Monetary totals travel as decimal strings to avoid browser rounding. The order is final at CLOSED. Its immutable valuation inputs allow recalculation without consulting current prices.

## Verification

Apply the additive SparePartsAndCosts migration after PreventiveMaintenance. Follow the [local checks](../../README.md#continuous-integration) and [trusted preview](administration.md). PostgreSQL tests cover stock races, authorization, scope, mapping restrictions, partial and excessive returns, concurrent retries, deferred failure and historical multi-currency totals. The Chrome test uses synthetic roles and checks the mobile workflow through closure and stock reconciliation.
