# Asset management

All paths below are relative to `/api/v1/factories/{factoryId}/assets`. Use an authenticated HTTPS session. The service reads the live grant for the actor, role and selected active factory under an active company. A role granted elsewhere gives no authority here. Missing authentication returns 401, an inaccessible factory or record returns 404, and a denied action within a granted factory returns 403.

| Role at the selected factory | Read catalog, records and history | Manage catalog, create, edit and move | Operational changes | Retire |
| --- | --- | --- | --- | --- |
| Manager | Yes | Yes | Yes | Yes |
| Supervisor | Yes | No | Yes | No |
| Technician | Yes | No | No | No |
| Operator | Yes | No | No | No |
| Admin alone | No | No | No | No |

## Task 12 · Catalog

GET `/catalog` returns the factory’s types, manufacturers and models. POST to `/catalog/{kind}` with kind `types`, `manufacturers` or `models`. Supply code, name and active. A model also needs typeId and manufacturerId from this factory. These parent assignments are fixed. PUT or DELETE at `/catalog/{kind}/{id}`. Only inactive, unreferenced records can be deleted. Inactive catalog entries remain identifiable on existing equipment. They and models with inactive parents cannot be selected for new or updated records.

Codes accept 1–32 letters A–Z, digits, underscore and hyphen. Surrounding whitespace is removed and letters are uppercased. Catalog codes are unique per factory and kind. Equipment codes are unique per factory, including retired records.

## Task 13 · Equipment and location

POST to the collection with code, name, modelId, serial, criticality, areaId, lineId and optional metadata. The model supplies manufacturer and type. Criticality is Low, Medium, High or Critical. Metadata holds up to 32 text pairs with keys up to 64 characters and values up to 512. New assets start Operational. GET `/{id}` returns the record and its version. PUT `/{id}` requires that version and a complete profile. A changed line requires a reason. Only an active line in the specified active area of this factory is valid. Inactive organization ancestors hide equipment. Referenced lines cannot be deleted. There is no asset deletion route.

## Task 14 · Finding equipment

GET the collection with optional q, status, typeId, lineId, page and size. Search covers code, name, serial, manufacturer, type, model and line. Results are ordered by code and paged from 1 with a maximum size of 100. The Assets screen lets users switch granted factories, search and filter by status, open profiles and review history. Managers can maintain the catalog and equipment in the same workspace.

## Task 15 · Equipment state and history

POST `/{id}/status` with status, reason and current version. The status belongs to the machine, independent of work orders. Only an authorized human session can submit the change. No AI action or work-order integration changes status. The actor and UTC time come from the server.

| Current | Manager or Supervisor | Manager only |
| --- | --- | --- |
| Operational | Stopped | — |
| Stopped | Operational, Maintenance | Retired |
| Maintenance | Operational, Stopped | Retired |
| Retired | — | — |

Retired records are read-only. Stale versions, duplicate codes, invalid transitions and reference conflicts return 409. Malformed fields and missing or blank change reasons return 400. Reasons are limited to 500 characters.

GET `/{id}/history` returns newest events first. Registration, status changes and moves write an event in the same database transaction as the record. The event retains the actor ID and username, UTC time, reason, before and after status, line IDs and location name snapshots. A PostgreSQL trigger rejects updates, deletes and truncation.

## Local verification

Use the [isolated HTTPS preview](administration.md) and a disposable PostgreSQL 16 database. Upgrade through AccountDirectoryAndOrganization to AssetManagement before launching the API. Run the solution tests and the frontend build, then run `npm --prefix frontend run test:preview` with the synthetic PreviewAdmin password. Both Chrome tests use trusted HTTPS. The asset test creates its own temporary factory, lines, Manager and Technician through the existing API.
