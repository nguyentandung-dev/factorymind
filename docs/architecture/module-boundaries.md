# Module boundaries

The location hierarchy is **Company → Factory → Area → ProductionLine → Asset**. A single configured company contains factories. Organization manages the hierarchy through ProductionLine. Assets owns each machine record and links it to a production line.

Each row names the contracts a module may call directly. These are planned boundaries. No module may access another module's stores.

| Module | Owns | Allowed synchronous providers |
| --- | --- | --- |
| Identity | Internal accounts, sessions, profiles, roles, permissions and factory access grants | None |
| Organization | Factory, area and production line codes, parent relationships, reference checks and unit access | Identity |
| Assets | Equipment catalog, profiles, location, confirmed status changes and maintenance history | Organization |
| Incidents | Symptoms, photos, priority, manual triage, traceability and work order links | Assets, Identity |
| WorkOrders | Creation, approval, assignment, checklists, labor, downtime, acceptance and closure for incident and scheduled work | Incidents, Assets |
| Maintenance | Plans, scheduled occurrences, calendar, overdue tracking and automatic work order generation | Assets, WorkOrders |
| SpareParts | Parts catalog, factory stock, issues, returns and [actual cost per work order](spare-parts.md) | Identity, Assets, WorkOrders |
| Documents | PDF access, versions, approval, text extraction, chunking and embeddings | Assets, Identity, an AI adapter through an Application interface |
| AiCopilot | Model gateway, retrieval, cited chat, incident classification suggestions and drafts | Documents, Incidents, WorkOrders |
| Notifications | In-app reminders, assignments, document status alerts, duplicate prevention and read state | Identity for recipients, published facts for triggers |
| Reporting | Read-only factory dashboards and metrics filtered by time and status | None, consumes published facts |
| Audit | Append-only actor, action, timestamp and redacted change history with access-controlled queries | Identity for access checks |

## Communication rules

- Keep contracts in the provider's Application namespace under `<Module>/Contracts`. Exchange identifiers and immutable DTOs. Only the owner validates changes and writes its data.
- Keep synchronous calls acyclic. Maintenance requests a work order with an occurrence ID. WorkOrders ensures at most one automatically generated order per occurrence without calling Maintenance back. SpareParts validates the order through WorkOrders before recording an issue or return.
- Record mandatory changes together. For example, work order closure must commit status, costs, asset history and the audit entry atomically. After a successful change, publish facts for independent reactions such as reminders and reporting. Consumers handle duplicate delivery safely.
- Enforce factory access on every operation and omit secrets from events and logs. AiCopilot can suggest changes only. Authorized users decide whether to apply them through the owning module. Manual triage remains available if AI fails.
- Review new dependencies against this table and update contracts and tests together. The current system information endpoint requires no messaging or business adapters.
