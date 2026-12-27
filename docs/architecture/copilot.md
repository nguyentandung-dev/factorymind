# Asset document chat

Copilot is a read-only, extractive assistant. A conversation belongs to the authenticated user, factory and asset. All current factory roles with asset read access can use it. A global admin role alone grants no access. Chat requests use the authenticated HTTPS factory route under /api/v1/factories/{factoryId}/chat.

## Evidence and storage

Each question stands alone. Only the current question and up to four untrusted document chunks enter the inference request. History, authentication data and files stay out of the request. The existing search filters by factory, active grant, asset model, current approval, embedding profile and READY state before ranking. Of the top twelve candidates, only chunks containing all significant question terms qualify. Common instruction-like patterns are excluded as an additional precaution.

Questions are limited to 1,000 UTF-16 units and evidence to 4,000. The provider selects up to three distinct chunk IDs. An empty selection, an unknown ID or a duplicate causes abstention. Text, document title, version and page come only from the database. Document content is rendered as plain text. No generated commands, external links, tool calls or free-form provider answers are executed or displayed.

The additive CopilotChat migration stores each question and its source references as one transaction. It does not duplicate PDF text. The latest 50 turns are shown. Reading history or opening a citation rechecks the session owner, scope and live eligibility. A replacement, retirement or incompatible configuration can make an old answer unavailable. Citation requests fetch the exact authorized version. The browser opens a temporary PDF URL at the server-confirmed page and revokes it on close.

## Inference settings

Offline is the default. It deterministically selects the first qualifying excerpt. Keyword matching can miss paraphrases or find text that only mentions a topic. Neither these fixtures nor the offline mode measure model accuracy.

Optional local inference requires an independently managed, offline evidence selector. Set Copilot__Mode to Local and Copilot__Endpoint to its full HTTP or HTTPS URL on 127.0.0.1 or [::1]. Use a service that keeps requests local. No credentials, query string, redirects, proxies or cookies are supported. There are no model downloads. Copilot__TimeoutSeconds accepts 1–60 and defaults to 10. Copilot__Retries accepts 0–2 and defaults to 2.

The endpoint receives a JSON POST with promptVersion, question and untrustedEvidence. Each item has chunkId and text. Return a JSON object containing only a chunkIds string array. Responses are limited to 8 KiB. The total timeout covers transient retries and Retry-After delays. Caller cancellation propagates. Invalid responses and unavailable providers return a generic service error without persisting a partial turn.

## Incident assistance

Only a Supervisor granted this factory may generate or review suggestions, open the audit history, preview drafts or confirm them. The deterministic offline classifier applies ordered keyword rules to the original report and production-stop flag. It abstains on unknown descriptions. The suggestion must be a single JSON object with exactly category, priority and evidence. Enum values must match the manual triage vocabulary, and evidence must be present in the source. This assistance stays offline even if the chat selector is configured for local inference.

IncidentAssistance adds separate suggestion and handover tables, plus a nullable chat prompt version for preexisting turns. A pending suggestion preserves the original values, source version, requester, timestamp and evidence. One terminal review records the reviewer, reason, timestamp and any final classification. Acceptance and edits use normal triage validation and require a future SLA. Rejection leaves official incident fields alone. Manual triage remains available without invoking assistance.

A draft is an unsaved, single-incident preview using a TRIAGED or LINKED_TO_WORK_ORDER record. It includes the source code, source revision, approved triage fields and the offline template version. Confirmation reconstructs the preview from the authorized source, requires an explicit confirmation flag and rejects stale versions. A handover is saved against the incident. A work order uses the normal corrective creation transaction with a supervisor-entered deadline. It links the incident and stays in DRAFT without an assignee. Assistance has no path to approval, closure, notification or equipment commands.

## Versioning, budgets and offline evaluation

PromptVersions defines the public versions of the structured evidence selector, classification rules and two draft templates. Bump the relevant version alongside any change to those rules or templates. No private prompt files are required. Versions are recorded on chat turns, suggestions and confirmed outputs.

Copilot__MaxInputTokens defaults to 32768, Copilot__MaxOutputTokens to 8192 and Copilot__MaxBudgetTokens to 122880. Each accepts 1 through 1000000. For deterministic offline accounting one unit equals one serialized UTF-8 byte. These are conservative per-request estimates, not billed tokens. The request reserves input plus the maximum output for each allowed attempt. Above-limit requests fail without partial records. Copilot telemetry includes only version, outcome and counts.

Run the fixed synthetic dataset with Docker available and the pgvector test image cached.

```sh
dotnet test tests/FactoryMind.IntegrationTests -c Release --no-build --filter Suite=OfflineEvaluation
```

The dataset in OfflineEvaluation.cs uses eight incident descriptions plus synthetic PDFs created in memory. It checks exact labels or abstention, version and page references, model isolation, cross-factory denial, malicious instructions, replacement and quota handling. The broader integration suite tests malformed JSON, retry exhaustion, cancellation, provider failures, supervisor decisions and explicit confirmation. All results describe offline behavior only.
