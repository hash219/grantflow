# Security and privacy design

**Verdict: the data is Protected B, so the design starts from residency, least privilege and auditability — not from features. Two separate authorisation models are in play (Dataverse security roles for staff, Power Pages table permissions and web roles for external applicants), and confusing them is the single most common way a government portal leaks. Secrets never exist in source or in the solution. Reviewer identity is protected from applicants by field-level security and portal scoping while remaining fully attributable to programme staff.**

This is a reference implementation. It is **not** an accredited system, has **no** authority to operate, and carries **no** agency affiliation. ITSG-33 is referenced by family name to show how the design maps onto the control catalogue a real assessment would use — it is not a control assessment, and no control identifiers are quoted.

---

## Data classification and what it constrains

| Data | Classification | Why |
|---|---|---|
| Application narrative, budget, CV, institutional context | Protected B | Unpublished research direction; injury from disclosure is real and personal |
| Researcher personal information (contact, demographics, self-identification) | Protected B | Personal information under federal privacy law; equity self-identification is especially sensitive |
| Peer reviewer identity linked to a specific review | Protected B | Disclosure damages the individual and the integrity of the peer review system itself |
| Review text and merit scores | Protected B | Adverse decisions with career consequences |
| Payment and banking coordinates held by the institution | Protected B | Financial harm |
| Competition definitions, deadlines, published results | Unclassified | Public by design |

**What Protected B constrains in this design**

| Constraint | Implementation |
|---|---|
| Data residency | Power Platform environment created in a Canadian region; every Azure resource (Functions, Service Bus, Key Vault, Storage, Application Insights, API Management) deployed to Canada Central with Canada East as the paired region. Region is asserted by policy, not by convention — an infrastructure deployment outside those regions fails |
| Encryption at rest | Dataverse encrypts at rest by default. Where departmental policy requires customer-managed keys, Dataverse supports a customer key held in Azure Key Vault; Azure Storage and Service Bus use CMK the same way |
| Encryption in transit | TLS on every hop, including the Function-to-financial-system drop. No plaintext protocol anywhere, including internal integrations |
| Key management | Azure Key Vault with RBAC, purge protection and soft delete on. Keys and secrets rotate on a schedule; rotation does not require a code change because nothing references a literal |
| No Protected B in telemetry | Application Insights receives record **identifiers**, correlation IDs, table names, message names, durations and outcomes. It never receives narrative text, personal information, scores or reviewer names. A telemetry helper takes a typed event, not a free-form string, so "just log the payload" is not reachable from the call site |
| No Protected B in logs or errors | Plugin exceptions surface a bilingual message and a correlation ID; the detail lands in trace logs scoped to the environment, not in a user-visible string. Function logs redact by allow-list, not by blocklist |
| Endpoint and administrative access | Assumed to be departmental managed devices with conditional access. Out of scope for the repository, in scope for the assessment |

---

## Two authorisation models, and why that matters

```mermaid
flowchart LR
    subgraph EXT["External users — no Dataverse licence"]
        A["Applicant / Institutional Administrator"]
        PP["Power Pages site"]
        WRL["Web role"]
        TPM["Table permissions<br/>(scope: Global / Contact / Account / Parent / Self)"]
    end
    subgraph INT["Internal users — licensed Dataverse users"]
        S["Programme Officer / Reviewer / Chair / Finance"]
        MDA["Model-driven app"]
        SRL["Security role x Business unit x Teams<br/>+ field-level security"]
    end
    APPU[["Portal application user<br/>(one Dataverse identity)"]]
    DV[("Dataverse")]

    A --> PP --> WRL --> TPM --> APPU --> DV
    S --> MDA --> SRL --> DV
```

**The distinction that gets missed.** An applicant is a Dataverse **contact**, not a Dataverse **user**. They hold no security role. Every portal request reaches Dataverse through a single portal application user whose privileges are broad by necessity. The thing that stops applicant A from reading applicant B's proposal is **not** the model-driven security role model — it is the portal's **table permissions**, granted to a **web role**, and evaluated against the signed-in contact.

Consequences the team is held to:

1. Tightening a security role does nothing to the portal. Tightening a table permission does nothing to the model-driven app. Both changes ship, and both are reviewed, on every story that touches access.
2. A table with no table permission granted to the applicant web role is invisible to the portal — that is the correct default, and new tables inherit it by getting no grant.
3. Server-side Liquid data access is not automatically filtered. A `fetchxml` block in a web template runs with the portal application user's reach unless permissions are explicitly enabled on the query (`enable-entity-permissions="true"`). Any Liquid query without it is a review rejection.
4. Portal access scopes are relationship-based, not role-based: **Contact** (records owned by the signed-in contact), **Account** (records of the contact's parent institution), **Parent** (records reachable through a named relationship from an already-permitted record), **Self** (the contact's own record), **Global** (everything — used only for genuinely public reference data).

### Dataverse security model design (internal)

| Mechanism | Use in GrantFlow |
|---|---|
| **Business units** | Root (agency) → one BU per granting **programme area**. A programme officer's default scope is their own BU, which keeps a health-sciences officer out of an engineering competition without writing a single rule |
| **Security roles** | Composed, not monolithic: a small base role (read reference data, own records) plus additive role(s) per function. Privilege depth is chosen deliberately per table — User, Business Unit, Parent:Child Business Unit, Organisation |
| **Owner teams** | Adjudication committees. The committee owns its meeting and ranking records, so membership changes do not require re-owning rows |
| **Access teams** | Reviewer assignment. When a reviewer is assigned to an application, an access-team template grants read on that record only — no role change, no ownership change, and access is revocable by removing the assignment |
| **Field-level security** | Applied to columns, not tables: reviewer identity lookup on the review record, applicant self-identification fields, banking coordinates, and personal contact details. A field security profile grants read/update per column, and this is the only mechanism that hides a column from a user who can otherwise read the row |
| **Hierarchy security** | Manager hierarchy enabled for programme management so a director can see their officers' portfolios without an organisation-wide role, with the depth limited rather than unbounded |
| **Sharing** | Used for exceptions (a genuine one-off escalation), never as a substitute for design. Shares are audited and reviewed — an access model that drifts into thousands of ad hoc shares has failed |

---

## Security role matrix

Legend — privileges: **C** Create · **R** Read · **W** Write · **D** Delete · **A** Append (attach this record to another) · **AT** AppendTo (allow records to be attached to this one).
Scopes: **U** User/own · **BU** Business unit · **DP** Parent:Child business unit (deep) · **O** Organisation. `—` = no access.
The first two columns are **portal web roles enforced by table permissions**; the rest are **Dataverse security roles**. They are different mechanisms shown together deliberately.

| Table | Applicant (portal) | Institutional Admin (portal) | Programme Officer | Peer Reviewer | Committee Chair | Finance Officer | System Administrator |
|---|---|---|---|---|---|---|---|
| `gf_competition` | R:Global (published only) | R:Global (published only) | CRWD:BU · AT:BU | R:O | R:BU | R:O | CRWD:O |
| `gf_application` | CRW:Contact (pre-submission) · A:Contact | R:Account · W:Account (institutional attestation only) | CRW:BU · D:— · AT:BU | R:U (via access team) | R:BU | R:BU | CRWD:O |
| `gf_applicationbudgetline` | CRWD:Parent | R:Parent | CRW:BU | R:U | R:BU | RW:BU | CRWD:O |
| `contact` (researcher profile) | RW:Self | R:Account | RW:BU | R:U (redacted by FLS) | R:BU | R:BU | CRWD:O |
| `account` (institution) | R:Account | RW:Account | R:O · W:BU | — | R:BU | R:O | CRWD:O |
| `gf_reviewerassignment` | — | — | CRWD:BU · A:BU | RW:U (accept/decline only) | R:BU · W:BU | — | CRWD:O |
| `gf_review` | R:Parent (anonymised view, post-decision) | — | R:BU · W:— | CRW:U | R:BU · W:U | — | CRWD:O |
| `gf_conflictdeclaration` | — | — | CRW:BU | CR:U · R:U | CRW:BU | — | CRWD:O |
| `gf_committeemeeting` | — | — | CRW:BU | R:U (own meetings) | CRW:BU · AT:BU | — | CRWD:O |
| `gf_award` | R:Contact | R:Account | CRW:BU | — | R:BU | RW:BU · AT:BU | CRWD:O |
| `gf_paymentinstalment` | R:Parent | R:Account | R:BU | — | — | CRW:BU | CRWD:O |
| `gf_paymentbatch` | — | — | — | — | R:BU | CRW:BU · A:BU | CRWD:O |
| `gf_document` / attachments | CRD:Contact (pre-submission) | R:Account | CR:BU | R:U | R:BU | R:BU | CRWD:O |
| `gf_accessevent` (read audit) | — | — | R:BU | — | R:BU | — | R:O |

Design notes that the matrix encodes:

- **Applicants cannot delete a submitted application.** Write on `gf_application` is additionally gated by state: a plugin blocks modification once the status leaves *Draft*. Permissions alone are never trusted to carry a state rule.
- **Programme officers cannot delete applications or write reviews.** Separation of duties: the people who administer the competition do not author merit.
- **Reviewers see only their assignments,** through an access team created at assignment time, and only the redacted applicant profile because field-level security removes personal contact and self-identification columns.
- **Finance cannot see review content.** They receive the award and the schedule, not the reasons.
- **System Administrator is an emergency role,** assigned to named individuals, monitored, and reviewed. Day-to-day platform work uses a scoped customiser role instead.

---

## Reviewer anonymity

Single-blind review means the applicant must never learn who reviewed them, while the agency must be able to prove exactly who said what, years later, if a decision is challenged.

| Layer | Mechanism |
|---|---|
| Data model | Reviewer identity lives on `gf_review` as a lookup, never denormalised into review text. A separate anonymised label (`Reviewer A`, `Reviewer B`) is generated per application and is what appears in any applicant-facing artefact |
| Field-level security | The reviewer lookup, and any column that could identify a reviewer, sit in a field security profile granted to programme staff and the chair. Removed from the profile, the column is not readable even by a user who can read the row |
| Portal | The applicant web role's table permission on `gf_review` is scoped through the application relationship and grants read on the redacted view only. The reviewer lookup is not exposed in any portal form, list or Liquid query — and the permission scope means a hand-crafted request cannot reach it either |
| Feedback text | Reviewer comments released to applicants pass a release step: the chair marks each comment released or withheld, and the released text is copied to a separate applicant-facing column. Raw reviewer text is never rendered through the portal |
| Free-text leakage | The genuine residual risk: a reviewer writes "as I told you at the conference in Halifax". Mitigated by guidance in the reviewer interface and a chair release step — a control, not a guarantee. Stated here rather than pretended away |
| Auditability | Full attribution is retained permanently in Dataverse and in audit history. Programme staff can answer "who reviewed this and when" without any redaction. Every read of an unredacted review by staff writes a `gf_accessevent` row |
| Conflict of interest | The conflict detector runs on the reviewer/applicant relationship graph server-side. Findings shown to the applicant name the *rule*, never the reviewer |

---

## ITSG-33 control families mapped to implementation

Families are named as ITSG-33 names them. No control identifiers are cited, and nothing here is an assessment result.

| Control family | What it demands | How GrantFlow implements it |
|---|---|---|
| **AC — Access Control** | Least privilege, separation of duties, account management, remote and external access control | Composed security roles with deliberate privilege depth; business units per programme area; access teams for reviewer assignment; field-level security on identifying columns; separation of duties between programme, review and finance; external access mediated entirely by web roles and table permissions with relationship-based scopes |
| **IA — Identification and Authentication** | Unique identification, strong authentication, management of identifiers, external user authentication | Staff authenticate through Entra ID with conditional access and MFA; applicants through Entra ID External Identities, with institutional federation (OpenID Connect / SAML) where the institution supports it; services authenticate with managed identity or workload identity federation — never a shared account, never a password in a config file |
| **AU — Audit and Accountability** | Auditable events, log content, protection and retention of logs, review and reporting | Dataverse auditing enabled on all Protected B tables for create, update, delete and the identified columns; sign-in and access logging surfaced through the tenant audit log; a purpose-built `gf_accessevent` table records reads of unredacted reviews; Application Insights records integration outcomes with correlation IDs and no payloads; logs are retained per the retention schedule and are not writable by application roles |
| **SC — System and Communications Protection** | Boundary protection, transmission confidentiality and integrity, cryptographic protection, denial-of-service resistance | TLS everywhere; Canadian-region deployment; Azure Front Door with WAF in front of the portal; private networking and IP restrictions between Functions, Service Bus and Storage; Key Vault for keys and secrets; API Management as the only inbound door for machine-to-machine traffic, with rate limiting and quota policies |
| **SI — System and Information Integrity** | Flaw remediation, malicious code protection, input validation, error handling, monitoring | Dependency scanning and CodeQL on every pull request; uploads scanned before they are reachable; all input validated server-side in the pure domain layer (client validation is convenience only); errors return a correlation ID and a bilingual message, never a stack trace; alerting on failure-rate and dead-letter thresholds |
| **CM — Configuration Management** | Baseline configuration, change control, least functionality, component inventory | Everything ships as an unpacked, source-controlled Dataverse solution — no manual production changes; environment-specific values are Dataverse environment variables and connection references, not edits; branch policies and a required review gate every change; solution checker runs in the pipeline; production is a managed solution and is not customisable in place |
| **RA — Risk Assessment** | Risk assessment, vulnerability scanning, remediation timelines | Threat model maintained per external interface (below); automated vulnerability and secret scanning in CI; findings triaged with severity-based service targets rather than best effort |
| **CA — Security Assessment and Authorization** | Assessment, interconnection agreements, continuous monitoring | Every integration has a documented contract, owner, data classification and failure mode in the [integration catalogue](06-integration-catalogue.md); pipeline gates act as continuous control evidence. A real deployment additionally requires a formal security assessment and authorisation — this repository cannot substitute for one |
| **CP — Contingency Planning** | Backup, recovery, alternate processing | Dataverse platform backup plus restore rehearsals against a scratch environment; Service Bus dead-letter queues preserve unprocessed work; payment batches are replayable by design so a failed cycle is re-run, not re-keyed |
| **IR — Incident Response** | Detection, handling, reporting | Alert rules on authentication anomalies, dead-letter depth and integration failure rate route to an on-call channel; correlation IDs make an incident traceable from a user's error message to the exact message and record |
| **PS — Personnel Security** | Screening, access on transfer and departure | Secret clearance assumed for staff roles handling reviewer identity and unpublished proposals; access review each cycle; joiner/mover/leaver handled through Entra ID group membership so revocation is one place, not seven |
| **AT — Awareness and Training** | Role-based security and privacy training | Reviewer onboarding covers confidentiality and conflict obligations; developer onboarding covers the two authorisation models and the "no Protected B in telemetry" rule explicitly, because those are the mistakes this stack invites |

---

## Secrets management

**Rule: if a secret can be read from the repository, the solution file, or a pipeline definition, the design is wrong.**

| Consumer | How it gets credentials | What is in source control |
|---|---|---|
| Azure Functions | System-assigned managed identity; app settings hold Key Vault **references**, so the runtime resolves the value at start-up and rotation needs no redeploy | The reference URI only |
| Dataverse plugins / flows | Dataverse **environment variables of secret type**, bound to an Azure Key Vault secret. The solution carries the pointer; the value lives in Key Vault and is granted to the Dataverse service principal | The variable definition, never a value |
| Service-to-service (Function → Service Bus → Storage) | Entra ID token via managed identity with Azure RBAC data-plane roles. No SAS tokens, no connection strings | Role assignments as infrastructure code |
| Portal → Function | Call goes through API Management; the portal presents a token, not a key | Nothing |
| Build pipeline | Azure DevOps service connection using **workload identity federation** — the pipeline exchanges a short-lived OIDC token for an Azure token. No client secret is ever stored or rotated | Service connection name only |
| Power Platform CLI in the pipeline | Service principal authentication through the same federated credential, scoped per environment, with production deployment gated by an approval | Nothing |

Additional guards: secret scanning and push protection on the repository; a pre-commit hook rejecting connection-string-shaped strings; plugin *secure configuration* is treated as configuration, not as a secret store, because it is readable by anyone who can read the plugin registration.

---

## Privacy

A real deployment requires a **Privacy Impact Assessment** before go-live, and this repository does not stand in for one. What the design does is make the PIA answerable.

| Question the PIA asks | The design's answer |
|---|---|
| What personal information is collected, and is each element necessary? | Every personal column carries a documented purpose in the data dictionary. Columns without one are removed. Equity self-identification is optional, separately consented, and excluded from the merit assessment path — it is never joined to a review |
| Who can see it? | The matrix above, plus field-level security profiles. Access is answerable per column, not just per table |
| Who *did* see it? | Dataverse auditing for changes and sign-in; the `gf_accessevent` table for reads of the most sensitive records. Record-level read logging on the platform is licence-gated and off by default — a deliberate decision to enable, budget for, and monitor |
| How long is it kept? | Retention is per record type: draft applications purged after a defined dormancy; unsuccessful applications retained for the appeal and reporting period; award records retained per the financial retention schedule; review text retained with the decision it supports. Implemented with Dataverse long-term retention and scheduled bulk deletion, not manual clean-up |
| Where does it go? | The integration catalogue lists every outbound flow, its classification, and what fields leave. Nothing leaves that is not on that list |
| Can it be corrected? | Applicants maintain their own profile; correction requests on decided records go through a documented staff process that preserves the original in audit history |
| Is it used for anything secondary? | Analytics receives a de-identified extract; the analytics data lake never receives narrative text, contact details, or reviewer identity |

---

## Threat considerations for the applicant portal

The portal is the internet-facing surface holding Protected B data, operated for users the agency does not manage. It gets its own threat model.

| Threat | Vector | Control |
|---|---|---|
| **Broken object-level access (IDOR)** | A record identifier in a query string or Liquid parameter, swapped for another | Table permissions scoped through Contact/Account/Parent relationships, so an unrelated identifier resolves to nothing regardless of what is requested. Identifiers are never treated as secrets. Automated test: authenticate as applicant A, request applicant B's records across every portal route, expect failure |
| **Over-broad server-side queries** | Liquid `fetchxml` or list configuration without permission enforcement | `enable-entity-permissions="true"` mandatory on Liquid queries; no query is built by concatenating a request parameter into FetchXML or an OData filter; template review is a named item on the code review checklist |
| **Injection through Liquid / stored XSS** | Applicant-supplied text rendered into a template and read by a staff user | Treat Liquid output as unescaped unless escaped; escape all Dataverse-sourced strings at render; no raw HTML input accepted anywhere; a strict Content-Security-Policy so an injected script has nowhere to call |
| **Malicious file upload** | Proposal PDFs, CVs, letters of support | Allow-list of extensions and content types with a size ceiling; uploads land in a quarantine container and are scanned before being made retrievable; files are served through a redirect with content-disposition set, never executed or rendered inline from the application origin. Uploads are treated as unscanned until a scan result exists |
| **Account takeover** | Weak or reused credentials on external identities | Entra ID External Identities with MFA; institutional federation preferred over local accounts; lockout and anomalous sign-in alerting |
| **Enumeration and scraping** | Automated probing of competitions, contacts, or identifiers | WAF with rate-limiting and bot rules at the edge; per-identity throttling on expensive routes; sign-in and lookup endpoints rate-limited separately from browsing |
| **Denial of service at deadline** | Legitimate load spike hours before a competition closes, indistinguishable from attack | Capacity tested against deadline-shaped load; heavy work (validation, eligibility, document processing) is asynchronous so a queue absorbs the spike; WAF rules tuned so genuine last-minute applicants are not rate-limited out of submitting |
| **Privilege escalation through the portal application user** | A flaw in a web template reaching data the applicant should not see | The portal application user's role is scoped to the tables the portal genuinely needs — it is not a system administrator. Defence in depth behind table permissions |
| **Insider misuse** | A staff account browsing applications out of curiosity | Business-unit scoping limits reach by default; read events on sensitive records are recorded; access reviews each competition cycle |

---

## Related

- [ALM, branching and release](07-alm-branching-release.md) — how solution changes reach production without a manual edit
- [Integration catalogue](06-integration-catalogue.md) — every outbound and inbound flow, with its classification
- [Code review checklist](team/code-review-checklist.md) — where these rules are actually enforced on a pull request
