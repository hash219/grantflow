# Integration architecture and catalogue

**Verdict: nothing calls out of a synchronous plugin, every consumer is safe to run twice, every message carries the correlation ID it was born with, and every integration is written down here with its failure mode before it is built. Asynchronous is the default; synchronous is an exception that has to be argued.**

Grants systems fail at their edges. The application form is the easy part; the expensive incidents are a payment file that went out twice, a submission the institution swears it sent, and an identifier lookup that took a dependency's outage and turned it into a submission outage on deadline day. The principles below exist to make each of those structurally hard.

Reference implementation. External systems are modelled against publicly documented interfaces and standards; no agency system is connected, and no production endpoint appears here.

---

## Integration principles

| Principle | Rule | Why it exists |
|---|---|---|
| **Sync vs async decision rule** | Synchronous *only if* the user cannot take their next action without the answer **and** the dependency responds in well under a human's patience **and** its unavailability may legitimately block the user. Everything else is asynchronous. | Most "we need it now" requirements are actually "we need it before the deadline". Async converts a dependency outage into a delay instead of an outage |
| **No external HTTP from synchronous plugins** | A plugin registered synchronously never calls an external service. Outbound calls live in Azure Functions. If the user needs an answer immediately, the **client** calls the Function through API Management — the plugin is not in the path | Sandboxed plugin execution is capped at two minutes, and a synchronous step runs inside the platform's transaction. Every second waiting on a third party holds locks open and blocks the user's save. A slow dependency becomes row contention, retried saves, and a support queue. Asynchronous steps carry the same execution ceiling, so they *enqueue* work rather than perform it |
| **Idempotency** | Every consumer is safe to process the same message twice. Each integration names its idempotency key and enforces it — natural key plus a processed-message record, or an upsert on an alternate key. Broker duplicate detection is a helper, never the guarantee | Service Bus is at-least-once. Retries, redeliveries and replays are normal operation, not incidents |
| **Retry with backoff, then dead letter** | Transient failures retry with exponential backoff and jitter, bounded. Non-transient failures (schema, authorisation, business rejection) do not retry at all — they dead-letter immediately with a reason | Retrying a malformed message forever is how a queue becomes a landfill. Retrying a rate-limited dependency without backoff is how you stay rate-limited |
| **Contract first** | The schema exists before the code: OpenAPI for HTTP, JSON Schema for every message body, committed to this repository. Clients and message types are generated from it, and the boundary validates against it | A contract that lives in someone's Postman collection is not a contract |
| **Correlation ID end to end** | The plugin execution context's correlation identifier is carried onto the Service Bus message, propagated as `x-correlation-id` on every HTTP hop, and set as the Application Insights operation identifier. It is shown to the user in any error message | One identifier turns "a user saw an error at about 2pm" into a single query across Dataverse, Service Bus, Functions and the downstream call |
| **Thin edges, pure core** | Integration code maps and transports. Decisions — is this eligible, what does this instalment pay, is this identifier well-formed — live in `GrantFlow.Domain` and are unit tested without a network | Same reason the plugins are thin: the logic worth testing should not require a dependency to test it. See [ADR-0002](adr/0002-thin-plugins-pure-domain.md) |
| **No Protected B in transit metadata** | Message bodies carry identifiers and the minimum payload; telemetry carries identifiers only. Never a narrative, a score, a reviewer name, or personal contact information in a log, a queue property, or a URL | See [Security and privacy design](05-security-itsg33.md) |
| **Batch over chatty** | Bulk interactions (payments, analytics, reporting) move as batches on a schedule with control totals; per-record chatter is reserved for genuinely per-record events | Control totals make a partial failure detectable. A thousand individual calls make it invisible |

---

## Catalogue

| Integration | Direction | Pattern | Trigger | Failure mode | Idempotency key |
|---|---|---|---|---|---|
| **ORCID researcher identifier lookup** | Outbound | Synchronous request/response, on demand, via Azure Function behind API Management, with a short-lived cache | Researcher clicks *Verify* on the portal profile or a staff member clicks it on the model-driven form | Degrade, do not block: profile is saved as *Unverified*, the user proceeds, a background job retries later. Timeout is short and enforced client-side | ORCID iD (checksum-validated locally first); the Dataverse write is an upsert on the ORCID alternate key |
| **CRA Business Number validation** | Outbound (optional) | Local checksum first; external lookup only where an authoritative service is available to the department | Institution registration or update of institutional details | Local validation always available; if the lookup is unavailable, the record is flagged *Format valid, not verified* and queued for verification. Never blocks registration | Nine-digit business number root; verification record upserts on it |
| **Institutional identity / SSO federation** | Inbound (authentication) | Federated sign-in — Entra ID External Identities, with OpenID Connect or SAML federation to the institution where supported | User sign-in | Fall back to a directly registered external identity with MFA; sign-in failures alert on rate, not on individual events | Issuer + subject claim pair, mapped once to a contact; re-authentication never creates a second contact |
| **Financial system payment file export** | Outbound | Asynchronous batch: Dataverse → Service Bus → Azure Function → ISO 20022 `pain.001` file drop → acknowledgement written back to Dataverse | Finance officer approves a payment batch | Message dead-letters after bounded retries; the batch is set to *Export failed* with a reason code; nothing is marked paid without an acknowledgement. Replay is explicit and safe | Payment batch identifier — used as the Service Bus `MessageId`, as the file's message identification, and as the guard on the acknowledgement write |
| **Notification and correspondence** | Outbound | Asynchronous event-driven — Power Automate with Exchange, using bilingual templates selected from the recipient's language preference | Dataverse state changes: submission received, review assigned, decision issued, instalment paid | Flow retries; persistent failure writes a notification-failure record and raises a daily digest to programme staff. A failed email never rolls back the business transaction that caused it | Notification key = source record + event type + recipient + template version. A duplicate key is dropped, not resent |
| **Document storage** | Bidirectional | Portal uploads to Azure Blob quarantine → scan → promote to the served container; staff working documents in SharePoint via the Dataverse document integration | File upload; document creation on a case | Upload is accepted but not retrievable until a scan result exists; an infected file is quarantined, the record flagged, and the uploader notified. Storage unavailability blocks upload with a clear retry message, never a silent loss | Content hash + owning record identifier; re-uploading the same file does not create a second document |
| **Reporting and analytics export** | Outbound | Continuous replication via Azure Synapse Link for Dataverse into a Canadian-region Data Lake, de-identified downstream | Platform-managed change feed | Replication lag alerts on threshold; no manual reprocessing needed because the feed is platform-managed and resumable. Analytics staleness never affects the transactional system | Dataverse row identifier plus row version, managed by the link |
| **Institutional research administration submission** | Inbound | Asynchronous accept: API Management → Service Bus → Azure Function → Dataverse. `202 Accepted` with a status resource | Institution's research administration system posts an application on the researcher's behalf | Schema failures rejected synchronously with a field-level error body; downstream failures dead-letter and surface on the status resource; the institution polls status rather than assuming success | Client-supplied `Idempotency-Key` header (submission identifier), stored on first accept; a repeat returns the original status resource instead of creating a second application |

---

## Asynchronous payment export

```mermaid
sequenceDiagram
    autonumber
    participant FO as Finance Officer
    participant DV as Dataverse
    participant SB as Service Bus queue
    participant FN as Azure Function PaymentExporter
    participant FS as Financial system drop
    participant AI as Application Insights

    FO->>DV: Approve payment batch
    DV->>DV: Async step validates control totals and batch state
    DV->>SB: Enqueue BatchReadyForExport
    Note over DV,SB: MessageId = batch id. CorrelationId = plugin context correlation id. User is not waiting.
    DV-->>FO: Batch marked Queued for export

    SB->>FN: Deliver (peek-lock)
    FN->>DV: Read batch and instalments (minimal projection)
    FN->>FN: Check processed-message store for batch id
    alt Already exported
        FN->>AI: Duplicate delivery, no-op
        FN-->>SB: Complete
    else Not yet exported
        FN->>FN: Build ISO 20022 pain.001, assert sum equals batch total
        alt Totals match
            FN->>FS: Write file over TLS
            FS-->>FN: Transfer acknowledged
            FN->>DV: Batch to Exported, store file hash, message id, correlation id
            FN->>AI: Dependency and custom event, no payment detail
            FN-->>SB: Complete
        else Totals mismatch or schema invalid
            FN->>DV: Batch to Export failed with reason code
            FN-->>SB: Dead-letter immediately, no retry
            SB->>AI: Dead-letter depth alert
        end
    end

    opt Transient failure at any point
        FN-->>SB: Abandon, redelivered with exponential backoff
    end

    FS->>DV: Settlement acknowledgement ingested, instalments to Paid
```

The control-total assertion is the point of the diagram. A payment file whose instalments do not sum to the approved batch is never written, and a batch is never marked paid on the strength of having sent a file — only on an acknowledgement. The generator that produces those instalments is the property-tested `PaymentScheduleGenerator` in the domain layer, so "the cents add up" is proven by unit tests long before it is asserted at the boundary.

## Synchronous ORCID lookup

```mermaid
sequenceDiagram
    autonumber
    participant U as Researcher
    participant PP as Power Pages
    participant APIM as API Management
    participant FN as Azure Function OrcidLookup
    participant CA as Cache
    participant OR as ORCID public API
    participant DV as Dataverse

    U->>PP: Enter ORCID iD, click Verify
    PP->>PP: Local checksum validation (shared domain rule)
    alt Checksum invalid
        PP-->>U: Bilingual inline error, no call made
    else Checksum valid
        PP->>APIM: GET researcher profile, x-correlation-id
        APIM->>APIM: Authenticate, rate limit, enforce quota
        APIM->>FN: Forward
        FN->>CA: Look up ORCID iD
        alt Cache hit
            CA-->>FN: Cached profile
        else Cache miss
            FN->>OR: GET public record, short timeout
            alt Responds in time
                OR-->>FN: Profile
                FN->>CA: Store with short expiry
            else Timeout or upstream error
                FN-->>APIM: 503 with retryable flag
                APIM-->>PP: 503
                PP-->>U: Saved as Unverified, verification will retry
            end
        end
        FN-->>APIM: Normalised profile
        APIM-->>PP: Profile
        PP->>DV: Upsert contact on ORCID alternate key
        PP-->>U: Verified, name and affiliation shown for confirmation
    end
```

Two design points worth naming. First, the checksum runs before any network call, in the same domain rule used by the plugin and the Function — a mistyped identifier costs nothing. Second, the failure path is *user-visible and non-blocking*: an ORCID outage on deadline day produces unverified profiles, not failed submissions.

---

## Idempotent consumer, concretely

```csharp
[Function(nameof(PaymentExporter))]
public async Task Run(
    [ServiceBusTrigger("payments-export", Connection = "ServiceBus")] ServiceBusReceivedMessage message,
    FunctionContext context)
{
    var correlationId = message.CorrelationId ?? Guid.NewGuid().ToString();
    using var scope = _telemetry.BeginOperation(nameof(PaymentExporter), correlationId);

    var batchId = Guid.Parse(message.MessageId);            // idempotency key, set by the producer

    if (await _processed.WasCompletedAsync(batchId))         // survives redelivery and manual replay
    {
        _telemetry.DuplicateDelivery(batchId, correlationId);
        return;                                             // complete, do nothing
    }

    var batch = await _dataverse.GetBatchAsync(batchId);
    var file = PaymentFileBuilder.Build(batch);             // pure domain: no I/O, fully unit tested

    if (file.ControlTotal != batch.ApprovedTotal)
        throw new NonRetryableException($"Control total mismatch for batch {batchId}");  // straight to dead letter

    await _drop.WriteAsync(file, correlationId);
    await _processed.MarkCompletedAsync(batchId, file.Hash, correlationId);
    await _dataverse.MarkExportedAsync(batchId, file.Hash, correlationId);
}
```

`NonRetryableException` is mapped to immediate dead-lettering by the host's error policy; everything else is left to bubble so the broker's backoff applies. The processed-message store is written **before** the Dataverse status update, so a crash between the two produces a duplicate delivery that is correctly recognised as already done rather than a file written twice.

---

## Error handling and observability

### What is logged

| Signal | Contents | Explicitly excluded |
|---|---|---|
| Request / dependency telemetry | Operation name, correlation ID, target system, duration, result code, retry count | URLs containing personal information; request and response bodies |
| Business events | Event type, record identifier, table, batch identifier, outcome, reason code | Narrative text, scores, reviewer identity, contact details, banking coordinates |
| Failures | Exception type, sanitised message, correlation ID, delivery count, whether retryable | Stack traces containing data values; raw message payloads |
| User-visible errors | A bilingual message and the correlation ID | Anything else |

Reason codes are a closed enumeration shared between the domain layer and the integration layer, so a support call ("code `PAY-CTL-002`, correlation `…`") resolves without a developer reading logs interactively.

### Alerting

Thresholds are expressed against service objectives rather than fixed numbers, because a number invented before a baseline is a number that gets muted:

| Condition | Response |
|---|---|
| Dead-letter queue depth above zero on any queue | Ticket immediately. A dead letter is never normal |
| Integration failure rate exceeding its error budget over a rolling window | Page during business hours; investigate the dependency before the volume |
| Payment export not completed within the finance cycle window | Page. This one has a business deadline attached |
| Inbound submission latency above objective, or any rejection spike from one institution | Ticket, and notify the institution's technical contact — a spike from a single source is usually their release, not ours |
| Synapse replication lag beyond threshold | Ticket. Analytics only; never escalated above transactional issues |
| Authentication anomaly (rate, geography, lockouts) | Security channel, per [Security and privacy design](05-security-itsg33.md) |

Every alert links to a runbook naming the owner, the blast radius, and whether replay is safe. An alert without a runbook is deleted rather than tolerated.

### Replaying a failed batch safely

1. **Diagnose from the dead letter.** The dead-letter reason plus the correlation ID identifies the batch and the exact failure without touching production data.
2. **Classify.** Transient (dependency down, drop unavailable) → replay unchanged. Non-transient (control total mismatch, schema break) → fix the cause first; replaying will only dead-letter again.
3. **Confirm state.** Query the processed-message store by batch identifier. If it is marked complete, the file was written — the correct action is to repair the Dataverse status, not to re-send.
4. **Replay.** Resubmit the original message with its original `MessageId` and `CorrelationId` from the dead-letter queue. Duplicate detection and the processed-message check make a mistaken replay a no-op rather than a second payment.
5. **Verify.** Batch status, file hash and control total reconcile against the approved batch; the replay is recorded with the identity of whoever ran it.
6. **Feed it back.** Any non-transient replay adds a test to the suite. A failure mode that recurs is a missing test, not bad luck.

The property that makes all of this safe is the one asserted at the top: the consumer is idempotent, so replay is a normal operation a duty officer can perform, not a change requiring a developer.

---

## API versioning and contract testing

| Concern | Approach |
|---|---|
| **Versioning scheme** | Major version in the URI at API Management (`/grants/v1/…`). Within a major version, changes are additive only: new optional fields, new enumeration members guarded by a documented default. Removing a field, renaming it, narrowing a type, or making an optional field required is a new major version |
| **Consumer expectations** | Tolerant reader: consumers must ignore unknown fields. Stated in the developer documentation and demonstrated in the sample client, because "we broke them by adding a field" is otherwise a permanent tax |
| **Deprecation** | At most two major versions live at once. A deprecated version returns standard deprecation and sunset signalling, with a notice period agreed with institutional partners before the date is set. Usage per version per consumer is monitored, so the switch-off is a fact rather than a hope |
| **Contract source of truth** | OpenAPI documents for HTTP and JSON Schema for every Service Bus message body, committed here and reviewed like code. Message types and clients are generated from them — a hand-written duplicate of a contract is a divergence waiting to happen |
| **Boundary validation** | API Management validates requests and responses against the OpenAPI schema, so a malformed request never reaches a Function. Publishers validate against the message schema before enqueueing; consumers validate on receipt and dead-letter schema failures without retry |
| **Consumer-driven contract tests** | Institutional submitters publish expectations for the inbound API; those contracts run in the pull request pipeline. A change that breaks a published expectation fails the build rather than a partner's integration |
| **Outbound contract drift** | Recorded golden responses from ORCID and the payment file schema drive offline tests in every build, and a scheduled job replays a small set of live calls to detect an upstream shape change. Discovery happens on a Tuesday morning, not during a payment run |
| **Payment file conformance** | Generated `pain.001` output is validated against the ISO 20022 message schema in the test suite, with fixtures covering multi-instalment, amendment, and rounding-remainder cases produced by the domain generator |
| **Backwards compatibility test** | The previous major version's contract tests continue to run against the current build for as long as that version is supported. Support is therefore something the pipeline enforces, not something a document asserts |

---

## Related

- [ADR-0002: Thin plugins, pure domain](adr/0002-thin-plugins-pure-domain.md) — why integration code holds no decisions
- [Security and privacy design](05-security-itsg33.md) — classification and controls for every flow listed here
- [ALM, branching and release](07-alm-branching-release.md) — how contracts and Functions are promoted between environments
