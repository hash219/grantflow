# First week on the team

**Verdict: a new developer merges a real pull request by Day 3.** Not a documentation typo — a small change with a test, through the real pipeline, into `main`. Everything in this plan exists to make that possible, because the fastest way to learn a codebase is to change it, and the fastest way to lose two weeks is to spend them reading.

The Development Manager owns this week. It is scheduled work, not something absorbed between meetings.

Related: [Definition of Done](definition-of-done.md) · [Code review checklist](code-review-checklist.md) · [Mentoring ladder](mentoring-ladder.md)

---

## Before Day 1 (the manager's job, not the new hire's)

| Item | Raised when | Fallback if it is late |
|---|---|---|
| Network account, mailbox, laptop | On offer acceptance | Nothing works without this — escalate on Day 1 if missing |
| Source control org + repository access | Week before start | Read-only fork on Day 1, write access chased |
| Power Platform **developer environment**, provisioned and named for them | Week before start | Pair on a buddy's environment for Day 2 |
| Application Insights reader on Dev/Test | Week before start | Buddy shares query results |
| Access to the shared team channel and calendar invites for all ceremonies | Week before start | — |
| Buddy assigned, and told they are the buddy | Week before start | Manager takes the role personally |
| A `good-first-pr` item sitting ready in the backlog | Week before start | Manager writes one that morning |
| Security briefing booked; clearance status confirmed | Week before start | No Protected B data access until confirmed |

Access requests in a federal environment take time and are not always predictable. The plan is deliberately structured so Days 1–3 need only source control and a local machine — nothing on the critical path waits on an environment.

---

## Day by day

| Day | Morning | Afternoon | Done when |
|---|---|---|---|
| **1** | Welcome, team intros, security and data-handling briefing. Laptop and account checks. | Clone the repo. Read `README.md`, then [ADR-0002](../adr/0002-thin-plugins-pure-domain.md). Run `dotnet test` and the PCF suite locally. | The full test suite is green on their machine before they leave. Nothing else on Day 1 matters as much. |
| **2** | Solution Architect walks the domain layer live: eligibility, conflict of interest, merit scoring, payment scheduling — 60 minutes, code open, no slides. | Build and run the PCF control in the harness. Deploy the solution to their own dev environment. Pick up the `good-first-pr` item with the buddy. | They can explain, unprompted, why business rules are not in the plugin. Solution imported into their own environment. |
| **3** | Write the change and its tests. Buddy pairs for the first hour, then leaves them to it. | Raise the PR. Full review against the [checklist](code-review-checklist.md) — no leniency, generous explanation. Merge. | Merged to `main`, pipeline green. They have now seen every gate in the [Definition of Done](definition-of-done.md) apply to their own code. |
| **4** | Shadow QA for a session: how acceptance criteria become tests, how bilingual and accessibility verification is actually performed. | Portal and Power Pages tour (table permissions, web roles, anonymous surface). Attend backlog refinement as an observer. | They know where the Protected B boundary sits and which surface is public. |
| **5** | Second item — a thin plugin adapter or a PCF change. Slower on purpose; this is where the platform tooling gets learned. | Read the [incident runbook](incident-runbook.md), then a 30-minute tabletop on a past-style Sev2. First 1:1 with the Development Manager. | They know what to do at 09:00 on a competition deadline day when the portal is slow. |

**Friday 1:1 agenda** (30 minutes, and the manager talks less than half the time): what was confusing, what was wrong in the docs, what they want to be good at, [ladder](mentoring-ladder.md) level and what the next one looks like, 1:1 cadence agreed.

**Last task of the week:** the new developer updates this document with what was wrong or missing. That is the ritual that keeps it true — the only person who can see the gaps is someone who just walked through them.

---

## Week one is not

- Not a reading week. Documentation is read in the gaps around a change, not front-loaded.
- Not a training course. There is no certification to complete before contributing.
- Not full velocity. A new developer counts as zero capacity in the sprint plan for their first sprint, and their buddy at roughly 60 %. Pretending otherwise makes the sprint late and the new hire feel like the reason.

---

## Who to ask about what

| Ask | Role | Typical questions |
|---|---|---|
| **Buddy** (a Developer II or Senior) | Peer | Anything, first. Local build, conventions, "is this normal", where a thing lives. Deliberately not the manager — the first questions should be cheap to ask. |
| **Development Manager** | Manager | Priorities, blockers older than a day, access and tooling, career and growth, anything about how the team works, anything uncomfortable |
| **Solution Architect** | Architecture | Layering, whether logic belongs in domain vs plugin vs Function, ADRs, platform capability trade-offs, integration patterns |
| **Data Architect** | Data model | Table and column design, relationships, choice vs lookup, alternate keys, retention, reporting and dataflows, migration |
| **Product Owner** | Product | What the business actually needs, priority, scope questions, "should this be two items" |
| **Business Analyst** | Requirements | Grants domain rules, current-state process, bilingual content and terminology, acceptance criteria wording |
| **QA** | Quality | How something will be tested, test data, environment state, reproduction steps, accessibility verification technique |
| **Security Assessor** | Security | Data classification, new outbound flows, logging and telemetry boundaries, control questions, anything Protected B |
| **Platform / environment admin** | Operations | Environment provisioning, capacity, connection references, service accounts, DLP policy |

Two standing rules: **ask after 30 minutes stuck, not two hours** — nobody on this team is impressed by someone who burned a day alone. And **if you cannot tell who to ask, ask the buddy** — routing is their job, not yours.

---

## Grants domain glossary

The vocabulary is more of an obstacle than the technology. Terms as used in this reference implementation.

| Term | Means |
|---|---|
| **Competition** / *concours* | A funding opportunity with a budget, eligibility rules, deadlines and a review process. Sometimes called a call for proposals |
| **Notice of intent (NOI)** | Early lightweight submission signalling an application is coming; used to plan review capacity |
| **Application** | A submission to a competition by an applicant and their institution |
| **Applicant** / **nominated principal applicant** | The individual responsible for the proposed research and accountable for the award |
| **Co-applicant / collaborator** | Named contributors; co-applicants carry accountability, collaborators generally do not |
| **Administering institution** | The organisation that receives and administers the funds. The award is usually held by the institution, not the individual |
| **Eligibility** | Rules deciding whether an application may be reviewed at all — deadline, institution status, applicant status, budget limits, duplication |
| **Adjudication** | The end-to-end decision process: eligibility, review, ranking, funding decision |
| **Peer review committee** | The panel that assesses merit. Members are external experts |
| **External referee** | An expert providing a written assessment without sitting on the committee |
| **Rubric** | The scored criteria a reviewer applies — excellence, feasibility, impact, training |
| **Merit score** | A reviewer's score against the rubric |
| **Normalisation** | Adjusting scores for reviewer severity so a harsh scorer does not systematically sink every application they touch |
| **Dispersion** | How far reviewers disagree on one application. High dispersion earns committee discussion time |
| **Ranking / cut-line** | The ordered list and the point at which the budget runs out |
| **Conflict of interest** | A relationship that compromises a reviewer's independence. **Absolute** = reviewer removed; **manageable** = declared, recused, or noted by the chair |
| **Recusal** | A reviewer withdrawing from a specific discussion or vote |
| **Grant vs contribution** | Both are transfer payments; contributions carry conditions and are monitored, grants generally are not |
| **Notice of decision** | The formal communication of the funding outcome to the applicant |
| **Award** | A funded application: amount, term, conditions, payment schedule |
| **Instalment** | One scheduled disbursement of an award |
| **Holdback** | A portion withheld until a condition — typically a final report — is met |
| **Amendment** | A change to a live award (extension, budget change, transfer). Re-plans only unpaid instalments |
| **Carry-forward** | Unspent funds moved into the next fiscal year, subject to conditions |
| **Fiscal year** | 1 April – 31 March. Not the calendar year, and this is why payment scheduling is non-trivial |
| **Clawback / recovery** | Recovering funds already disbursed |
| **Tri-agency** | Common shorthand for the three federal research granting agencies. Used here as domain vocabulary only — GrantFlow is not affiliated with them |
| **ORCID** | A persistent identifier for researchers; used to disambiguate people across institutions and publications |
| **CRA business number** | Federal business identifier used to validate an institution |
| **ISO 20022** | The international financial messaging standard used for payment instructions |
| **Protected B** | Government of Canada information classification applied here to applicant and reviewer content |
| **WCAG 2.1 AA** | The accessibility conformance level this solution is built and gated against |

---

## Week two, briefly

Ownership of a small slice end to end — a rule, its plugin adapter, its tests, its French, its accessibility, its telemetry — demonstrated at sprint review by the person who wrote it. First on-call shadow rotation. Contribution to a refinement session as a participant, not an observer.
