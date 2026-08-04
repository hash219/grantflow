# Definition of Done

**Verdict: done means merged to `main`, deployed to Test, and provable by someone who did not write it.** A developer saying "it works on my machine" is a status update, not a state.

The Definition of Done is one list for the whole team. It does not vary by developer, by seniority, or by how close the sprint end is. Most of it is enforced by the pipeline ([`pr-validation.yml`](../../build/azure-pipelines/pr-validation.yml)) precisely so that it does not have to be enforced by argument.

Related: [Definition of Ready](definition-of-ready.md) · [Code review checklist](code-review-checklist.md) · [ALM, branching and release](../07-alm-branching-release.md)

---

## The gates

| # | Gate | Enforced by | Evidence |
|---|---|---|---|
| 1 | Unit tests cover the domain logic added or changed | Pipeline | Test names describe behaviour; new rule has boundary cases |
| 2 | Full suite green, no skipped or quarantined tests | Pipeline | `dotnet test` + PCF `npm test` |
| 3 | Solution checker clean at the configured severity | Pipeline | Checker report artifact attached to the build |
| 4 | Both official languages present for every user-facing string | Pipeline + review | Bilingual completeness test; French reviewed by a French reader |
| 5 | WCAG 2.1 AA verified on changed UI | Pipeline + manual | Automated scan clean, plus keyboard and screen-reader pass |
| 6 | ALM artifacts updated | Review | Solution version bumped, `CHANGELOG.md` entry, ADR if a decision was made |
| 7 | Telemetry emitted with a correlation ID | Review | The new path is traceable end to end in Application Insights |
| 8 | Documentation updated | Review | Whatever a reader would now find wrong — README, ADR, runbook, glossary |
| 9 | Reviewed and approved by someone other than the author | Branch policy | At least one approval; author cannot approve their own PR |
| 10 | Deployed to Test and exercised against the acceptance criteria | QA | AC walked through in both languages, in the target app or portal |

An item that meets nine of ten is not 90 % done. It is not done.

---

## Gate detail

### 1–2 · Tests

| Rule | Reason |
|---|---|
| Business logic lives in `GrantFlow.Domain` and is tested there, without Dataverse | The domain suite runs in under a second; a Dataverse round-trip does not. Test cost drives test count ([ADR-0002](../adr/0002-thin-plugins-pure-domain.md)) |
| A plugin change with no domain change still needs a mapper test | Mapping bugs — wrong attribute, missing pre-image — are the most common plugin defect |
| Boundary cases named explicitly: zero, one, fiscal-year boundary, leap day, empty French string, single reviewer, zero variance | These are where GrantFlow's real defects live |
| No new mocking framework, no test that reaches the network | A suite people are afraid to run is a suite that stops running |
| Time comes from an injected clock, never `DateTime.Now` | A test that fails on 31 March is a test the team learns to ignore |

### 3 · Solution checker

| Setting | Value |
|---|---|
| Build fails on | High and Critical |
| Triaged, not blocking | Medium |
| Waivers | `build/solution-checker-waivers.json` — each entry needs a rule ID, a reason, a named owner and an expiry date |
| Expired waiver | Fails the build. Deliberately. |

A waiver with no expiry is a permanent exception nobody re-reads. Expiry forces the conversation again in six months, when it is cheap.

### 4 · Both official languages

- The bilingual completeness test fails the build if any user-facing message ships with an empty or whitespace French string.
- The test proves presence. A human proves correctness — French is reviewed by a French-language reader before merge.
- Message codes are stable; message text is not. Never key logic, tests, or integrations off display text.
- Dates, numbers and currency are formatted from the user's language, not the server's.

### 5 · WCAG 2.1 AA

| Check | How |
|---|---|
| Automated scan | axe run against the changed model-driven form, PCF harness, and portal page — zero serious or critical findings |
| Keyboard only | The AC's stated keyboard path completed with no mouse, visible focus throughout |
| Screen reader | One pass on changed UI, with the pairing recorded in the PR (results differ by pairing, so naming it matters) |
| Contrast | 4.5:1 text, 3:1 UI components and meaningful graphics |
| Both languages | The accessible name is checked in French too — an untranslated `aria-label` is an accessibility defect, not just a translation gap |

Automated scanning catches only a fraction of WCAG failures. The manual pass is not optional and is not "when there's time."

### 6 · ALM artifacts

- Solution version bumped per the scheme in [ALM, branching and release](../07-alm-branching-release.md); an unversioned solution import is untraceable in an incident.
- `CHANGELOG.md` entry written for a reader who was not in the sprint.
- New table, column, relationship, security role or table permission is in the unpacked solution in source control — never hand-made in an environment.
- A decision that constrains future work gets an ADR. If two people argued about it, it was a decision.

### 7 · Telemetry and correlation

- The new path emits a correlation ID at its entry point and propagates it: plugin → Service Bus → Function → back.
- Logged as a structured field, not concatenated into a message string.
- Identifiers only. No applicant names, no reviewer names, no CV text, no scores in telemetry ([Protected B rules](code-review-checklist.md#security-and-privacy)).
- Test: pick the correlation ID out of the Test environment and reconstruct the operation in Application Insights ([queries](incident-runbook.md#application-insights-queries)). If you cannot, telemetry is not done.

### 8 · Documentation

Update what is now wrong. In practice that is: the ADR if the decision changed, the runbook if the failure mode changed, the glossary if a new domain term appeared, and the README only if the architecture actually moved.

### 9 · Review

- One approval minimum, from someone other than the author, against the [code review checklist](code-review-checklist.md).
- PRs over roughly 400 changed lines get a walkthrough before review, or get split.
- Author responds to every comment — resolving silently is not a response.
- Approval is a signature. The reviewer shares the defect.

### 10 · Deployed and exercised

Deployed to Test as a managed solution through the pipeline — never by hand from a maker's environment. QA walks the acceptance criteria in both languages, in the surface the user actually uses.

---

## Done is not released

| State | Meaning |
|---|---|
| **Done** | Meets the ten gates. In Test. Demonstrable. |
| **Release candidate** | Regression pass complete, release notes drafted, deployment window agreed |
| **Released** | Approved by the release authority ([RACI](raci.md)) and imported to Production |

Done is a team standard. Released is a business decision. Keeping them separate is what allows the team to finish work in a sprint that the organisation is not ready to deploy.

---

## Variants by work type

| Work type | Gates that change |
|---|---|
| Domain rule | All ten. Gate 1 is the heaviest — exhaustive cases expected, since they cost milliseconds |
| Plugin adapter | Gate 1 covers mapping and registration; the rule itself is tested in the domain |
| PCF control | Gate 5 is the heaviest; bundle budget check applies ([TypeScript standards](coding-standards-typescript.md#bundle-budget)) |
| Portal page | Gates 4, 5 and the table-permission check are the heaviest — the portal is the anonymous-facing surface |
| Integration | Gate 7 is the heaviest; contract tests run against committed fixtures |
| Spike | Exempt. Output is a written recommendation, not merged code |

---

## Carrying work

Unfinished work does not roll into the next sprint quietly. At sprint end it is re-estimated for what actually remains and re-entered through [Ready](definition-of-ready.md). The reason is arithmetic: an item carried three times at its original estimate makes every forecast after it fiction.
