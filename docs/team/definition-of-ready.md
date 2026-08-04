# Definition of Ready

**Verdict: an item is Ready when a developer who missed the refinement conversation could start it Monday morning and not hit a blocking question in the first two hours.** Anything short of that is a conversation, not a backlog item.

Ready is checked twice — at refinement, and again as the first two minutes of sprint planning. The Product Owner owns the item. The Development Manager owns the gate and is the one who says "not this sprint."

Related: [Definition of Done](definition-of-done.md) · [Sprint cadence](sprint-cadence.md) · [RACI](raci.md)

---

## The gate

Every gate must be met before an item enters a sprint. No partial credit.

| # | Gate | What "met" looks like | Confirmed by |
|---|---|---|---|
| 1 | **Problem stated** | Who is blocked today, and what they do instead. Not a solution description. | PO |
| 2 | **Acceptance criteria** | Testable, numbered, written so QA can turn each into a test without asking. | PO + QA |
| 3 | **Sliced** | Fits comfortably inside one sprint with room to fail once. If it can only fit exactly, it's too big. | Team |
| 4 | **Layer identified** | Named: domain rule / plugin adapter / PCF / portal / integration / solution metadata. Drives who picks it up. | Solution Architect |
| 5 | **Bilingual content** | See below — content supplied, not promised. | BA + PO |
| 6 | **Accessibility criteria** | See below — written as AC, not as a reminder. | BA + QA |
| 7 | **Data classification** | See below — classified, with handling stated. | Data Architect + Security Assessor |
| 8 | **Integration contract** | See below — contract in the repo, not in an email. | Solution Architect |
| 9 | **Dependencies clear** | Blocking items are done, or the dependency is stubbed behind an agreed interface. | Team |
| 10 | **Estimated by the team** | The people who will do it sized it, after the nine gates above were satisfied. | Developers |

---

## Bilingual content

French is a modelling constraint here, not a translation pass ([bilingual strategy](../03-bilingual-strategy.md)). An item that adds or changes user-facing text is Ready only when:

| Requirement | Why it blocks |
|---|---|
| Both EN and FR strings are attached to the item, final | A developer inventing French in a PR is how untranslated strings reach production |
| French was written or reviewed by a French-language reader, not pasted from a machine translator unchecked | Machine output is a starting draft; the build test only proves a string exists, not that it's correct |
| Terminology matches the existing glossary (`competition`, `concours`; `merit`, `mérite`) | Inconsistent domain vocabulary is a defect users report as confusion, not as a bug |
| Longest-string impact considered for UI (French typically runs longer than English) | Fixed-width layouts truncate French and nothing else |
| Message **codes** specified for anything a rule emits | Codes are the stable contract; text is not |

If the French is genuinely not available yet, the item is not Ready. Split it: the rule and its code can ship; the user-facing surface waits.

---

## Accessibility acceptance criteria

Accessibility is a build gate ([code review checklist](code-review-checklist.md#accessibility)). It has to be specified before it can be built.

For any item that touches UI, the AC must state:

- Keyboard path: what a keyboard-only user presses to complete the task, start to finish.
- Focus behaviour: where focus goes on open, on close, on validation failure.
- Programmatic names: the accessible name for every new control, in both languages.
- Announcement: what a screen reader announces on state change (e.g. a recalculated merit score).
- Non-colour signalling: how severity/status is conveyed without relying on colour.
- Target: WCAG 2.1 AA. If an exception is being requested, the item is not Ready — it goes to design.

"Must be accessible" is not an acceptance criterion. It is a wish.

---

## Data classification check

Every item is classified before it is estimated. GrantFlow's reference posture treats applicant and reviewer content as **Protected B**.

| Question | Must be answered on the item |
|---|---|
| Classification | Unclassified / Protected A / Protected B — for the data the item reads *and* the data it writes |
| Personal information | Does it touch applicant identity, reviewer identity, CV content, salary, health, or conflict declarations? |
| Where it lands | Which Dataverse tables, telemetry fields, portal pages, exports, or files |
| Who can read it | Named security role and — if portal-facing — the table permission and web role |
| Retention | Does this create a new record type that needs a retention answer? |
| Log/telemetry rule | Confirmed: identifiers only, never content ([C# standards](coding-standards-csharp.md#logging-and-correlation)) |

If the item introduces a new data flow leaving Dataverse, the Security Assessor is consulted **at refinement**, not at release. That single rule removes most late-stage release surprises.

---

## Integration contract availability

An item that calls anything outside Dataverse is Ready only when all of the following exist in the repository, not in a conversation:

| Artifact | Location | Note |
|---|---|---|
| Contract | `src/functions/contracts/<system>/<version>/` | OpenAPI or JSON Schema, versioned, committed |
| Sample payloads | Same folder | At least one success, one business rejection, one malformed |
| Error taxonomy | Same folder | Which failures are retryable, which are terminal, which need a human |
| Non-functionals | On the item | Timeout, retry policy, idempotency key, expected volume |
| Test double | `tests/` fixtures or a sandbox endpoint | Recorded fixtures are acceptable; "we'll test in the environment" is not |
| Upstream owner | On the item | A named person who answers when the contract is wrong |

Reference integrations in this repo — ORCID, CRA business number validation, ISO 20022 payment messaging — each carry this set. New ones match it.

---

## Ready is not

| Situation | Treatment |
|---|---|
| **Spike / research** | Exempt from gates 5–8. Must instead carry a question, a time-box, and the artifact it will produce. A spike that produces code produces a throwaway branch, never a merge. |
| **Defect** | Exempt from gate 3. Must carry reproduction steps, environment, correlation ID, expected vs actual, and severity ([incident runbook](incident-runbook.md)). |
| **Chore / tech debt** | Full gates apply except 5–6 if no user-facing surface changes. Must state the risk it retires. |
| **Emergency fix** | Bypasses Ready entirely, by the Development Manager's decision, and is logged as such. If this happens more than once a sprint, the intake process is the problem. |

---

## Item template

```markdown
## <Verb + outcome>

**Problem** — <who is blocked, what they do today instead>
**Layer** — domain | plugin | PCF | portal | integration | solution metadata
**Classification** — Protected B · personal information: yes/no · new outbound flow: yes/no

### Acceptance criteria
1. Given <state>, when <action>, then <observable outcome>.
2. ...

### Bilingual
| Code | EN | FR |
|---|---|---|
| ELIG_INSTITUTION_NOT_ELIGIBLE | ... | ... |

### Accessibility
- Keyboard path: ...
- Focus on validation failure: ...
- Announced on change: ...

### Integration
Contract: `src/functions/contracts/<system>/v1/` · Fixtures: yes · Upstream owner: <name>

### Out of scope
- ...
```

---

## Why the gate holds

A Definition of Ready is worth having only if items get refused. The Development Manager refuses items in refinement, in front of the team, with the reason named — because the cost of a half-ready item is not paid in refinement, it is paid mid-sprint by a developer who cannot finish and will not say so for three days.
