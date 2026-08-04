# RACI

**Verdict: one accountable person per activity, named in advance.** Most delivery arguments are not disagreements about the answer — they are disagreements about whose answer it is. This table settles that once, in writing, so it is not relitigated at 16:00 on a release day.

| Letter | Means | Practical test |
|---|---|---|
| **R** | Does the work | More than one R is normal |
| **A** | Accountable — owns the outcome, breaks ties, signs off | **Exactly one per row.** If nobody can name the A, the activity has no owner |
| **C** | Consulted **before** the decision | Their objection must be answered, not necessarily accepted |
| **I** | Informed **after** | No veto. Being surprised is the failure mode this prevents |

Roles: **DM** Development Manager · **SA** Solution Architect · **DA** Data Architect · **PO** Product Owner · **Dev** Developers · **QA** Quality Assurance · **SEC** Security Assessor · **BA** Business Analyst

---

## Build and design

| Activity | DM | SA | DA | PO | Dev | QA | SEC | BA |
|---|:--:|:--:|:--:|:--:|:--:|:--:|:--:|:--:|
| Solution architecture and layering | C | **A** | C | I | R | I | C | I |
| Architecture decision record (ADR) | C | **A** | C | I | R | I | C | I |
| Feature technical design | C | **A** | C | I | R | C | I | C |
| Data model change (table, column, relationship, key) | I | C | **A** | I | R | I | C | C |
| Data migration and retention design | I | C | **A** | C | R | C | C | C |
| Integration contract definition | C | **A** | C | I | R | C | C | C |
| Integration implementation | C | C | I | I | **R/A**† | C | I | I |
| Requirements and acceptance criteria | I | I | I | **A** | C | C | I | R |
| Bilingual content and terminology | I | I | I | **A** | C | C | I | R |
| Backlog prioritisation and scope | C | C | I | **A** | C | I | C | R |
| Definition of Ready enforcement | **A** | C | C | R | C | R | I | R |
| Estimation | C | C | I | I | **R/A**† | C | I | I |
| Coding standards and review policy | **A** | C | I | I | R | C | C | I |
| Definition of Done enforcement | **A** | I | I | C | R | R | I | I |
| Test strategy and automation | C | C | I | I | R | **A** | I | C |

† The team is collectively accountable; the DM is accountable for the team having the capability and the time.

---

## Operate, govern and grow

| Activity | DM | SA | DA | PO | Dev | QA | SEC | BA |
|---|:--:|:--:|:--:|:--:|:--:|:--:|:--:|:--:|
| Data classification of a backlog item | C | C | R | I | I | I | **A** | R |
| Security assessment and control mapping | C | R | C | I | R | I | **A** | I |
| Threat modelling of a new external flow | C | R | C | I | R | I | **A** | I |
| Accessibility conformance (WCAG 2.1 AA) | **A** | C | I | C | R | R | I | C |
| Privacy and personal information handling | C | C | R | C | I | I | **A** | C |
| ALM pipeline and branch policy | **A** | C | I | I | R | C | C | I |
| Environment provisioning and capacity | **A** | C | C | I | C | C | C | I |
| Release readiness (regression, notes, rollback plan) | R | C | I | C | R | **A** | C | I |
| Release approval to Production | R | C | I | **A** | I | C | C | I |
| Deployment execution | **A** | I | I | I | R | C | I | I |
| Defect triage (severity, priority, assignment) | R | C | I | **A** | C | R | I | C |
| Incident command (Sev 1 / Sev 2) | **A** | R | C | I | R | C | C | I |
| Post-incident review | **A** | R | C | C | R | R | C | I |
| Performance tuning | **A** | R | C | I | R | R | I | I |
| Technical debt intake and scheduling | **A** | R | C | C | R | C | I | I |
| Hiring, interviewing, onboarding | **A** | C | C | I | R | C | I | I |
| Mentoring, progression, performance | **A** | C | I | I | R | I | I | I |
| Third-party component and licence approval | **A** | R | I | I | R | I | C | I |

---

## The rows worth explaining

| Row | Why it lands where it does |
|---|---|
| **Data model change → DA accountable** | Schema outlives every feature that motivated it. A column added under sprint pressure is a data-quality problem for years. The DA can be overruled by the SA on architecture grounds, in writing |
| **Release approval → PO accountable** | Whether the organisation is ready to receive a change is a business judgement. The DM is accountable for it being *technically* safe to deploy, which is a different question |
| **Deployment execution → DM accountable** | Someone must own the pipeline running, in order, from source control. This is the row that prevents hand-deployment from a maker environment |
| **Security assessment → SEC accountable** | The assessor's independence is the point. A DM who can overrule the assessor has an assessment in name only. Escalation goes above the team, not around it |
| **Accessibility → DM accountable** | Deliberate. Accessibility fails when it is assigned to QA at the end. Making the DM accountable puts it in planning, capacity and the build gate ([Definition of Done](definition-of-done.md)) |
| **Incident command → DM accountable** | During an incident the DM commands and the SA diagnoses. Splitting those two jobs is what stops the most knowledgeable person from being interrupted every ninety seconds ([runbook](incident-runbook.md)) |
| **Defect triage → PO accountable** | Severity is technical, priority is business. QA proposes severity, the PO decides what gets fixed and when |
| **Estimation → team accountable** | Nobody estimates on behalf of someone else. A manager's estimate is a target wearing a disguise |

---

## Rules of use

1. **One A per row.** If two people believe they are accountable, the row is wrong — fix the row, not the argument.
2. **C means before.** Consulting someone after the decision is informing them, and they will notice.
3. **If you are not on the row, you do not have a veto.** You have an opinion, and it is welcome in the design session.
4. **Absence does not block indefinitely.** If an A is unavailable, their delegate is named in advance; if there is no delegate, the DM decides and the A can reverse it on return, recorded.
5. **Escalation path:** disagreement → 15 minutes with both parties and the DM → decision recorded in the PR or the item → ADR if it sets precedent. Escalation above the DM is normal and not a failure; escalating without first having the 15-minute conversation is.
6. **This matrix is reviewed each quarter** and after any incident where the question "who decides this?" cost time. That review is the only thing that keeps a RACI from being decoration.

---

## What this is not

It is not the org chart. Several of these roles may be one person on a small team, or shared across teams, or held by a contractor. The point is that each activity has a named owner **before** it is needed — the matrix survives, the names change.

It is also not a routing table for questions. New developers ask their buddy first ([onboarding](onboarding-first-week.md#who-to-ask-about-what)); this table is for decisions, not for help.
