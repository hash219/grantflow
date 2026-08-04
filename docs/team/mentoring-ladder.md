# Mentoring ladder

**Verdict: you are promoted for what you are already doing, not for what you promise to do.** Two sprints of observable behaviour at the next level is the bar. That makes promotion boring, predictable and arguable with evidence — which is the only kind worth having.

Four levels. Nobody is required to climb them. A Developer II who is excellent, steady and happy is not a problem to be solved.

Related: [Onboarding](onboarding-first-week.md) · [Code review checklist](code-review-checklist.md) · [Sprint cadence](sprint-cadence.md)

---

## Levels by observable behaviour

Behaviours, not adjectives. Each cell describes something a colleague could witness in a sprint.

| Dimension | Developer I | Developer II | Senior | Lead |
|---|---|---|---|---|
| **Scope** | One item at a time, defined by someone else | An item end to end, including its French, tests and telemetry | A feature across layers; spots the item that should have been three | A quarter's worth of technical direction; sequences work so the team is not blocked |
| **Design** | Follows the existing pattern | Recognises which pattern applies and why | Chooses between patterns and writes the ADR; says no to a design that will be expensive later | Sets the patterns; changes them deliberately and migrates what exists |
| **Domain** | Knows the vocabulary | Can explain eligibility and merit scoring to a new hire | Can challenge a business rule because they understand the policy intent behind it | Trusted by the PO and BA as a thinking partner on the programme, not just the build |
| **Code** | Small, clean, reviewed changes | Handles error paths, boundaries and rollback without being asked | Their code is the code others copy; refactors as a side effect of delivering | Improves the codebase in ways that reduce what future developers must know |
| **Testing** | Writes tests when asked | Writes the test that would have caught the bug | Designs testability into the change — that is the whole point of the domain layer | Owns why the suite stays fast and trusted |
| **Review** | Receives review well; asks why | Reviews peers usefully; catches real defects | Reviews for consequence, not correctness; teaches through the comment | Sets the standard; calms review conflict without deciding it by rank |
| **Bilingual & accessibility** | Follows the checklist | Catches French and a11y gaps in their own work before review | Catches them in others' work; improves the gate itself | Makes the gate cheaper so nobody is tempted to skip it |
| **Operations** | Shadows incidents | Takes a rotation; can read Application Insights | Diagnoses under pressure; leads a Sev 2 | Reduces the class of incident, not the instance |
| **Communication** | Says when stuck, same day | Explains a technical trade-off to the PO without jargon | Writes the document that stops the same discussion recurring | Represents the team's technical position outside the team |
| **Effect on others** | Learns fast | Reliable — work does not come back | People are better after working with them | People choose to stay on the team |

Two honest notes. **Lead is not a manager.** Nobody reports to a Lead; they set technical direction while the Development Manager owns people, priorities and protection. And **the ladder is not a queue** — there is no fixed number of Senior slots on this team, so nobody's progression is blocked by a peer's.

---

## What the Development Manager actually does per level

| Level | The manager's job |
|---|---|
| **Developer I** | Guarantee a good buddy and a steady stream of small, complete items. Protect them from the item nobody understands. Review their PRs personally in month one — not to gatekeep, to signal the standard is real |
| **Developer II** | Widen scope deliberately: give them a feature with a French dependency and an accessibility requirement, and let them own it. Start giving them review responsibility for Developer I work |
| **Senior** | Hand over things the manager currently owns — a technical decision, a refinement session, an incident. Say out loud "this is yours now" so it is not ambiguous. Give them air cover to say no |
| **Lead** | Get out of the way on technical direction, stay firmly in the way of organisational noise. Bring them into planning, capacity and hiring conversations. Ensure their name is on the work in front of people who decide budgets |

The manager's failure mode at every level is the same: rescuing. Taking the hard item back is fast this sprint and costly for two years.

---

## 1:1 cadence

| Level | Frequency | Length | Default agenda |
|---|---|---|---|
| Developer I | Weekly | 30 min | Blockers, confidence, what was confusing this week |
| Developer II | Weekly | 30 min | Growth and ownership; delivery only if it is in the way |
| Senior | Biweekly, weekly on request | 45 min | Direction, influence, what they want next |
| Lead | Weekly | 45 min | Technical strategy, team health, the manager's own blind spots |

Rules that make 1:1s worth the hour:

- **It is their meeting.** They set the agenda; the manager brings at most one item.
- **It is not a status update.** Status lives in the board. If a 1:1 becomes standup, it dies within a month.
- **Not cancelled — moved.** A cancelled 1:1 tells someone their development is the first thing to go under pressure, which is exactly the message a manager cannot afford to send.
- **Written next steps, both directions.** Including the manager's, and the manager's get reported back first.
- **Quarterly, one question:** *what would make you leave, and what would make you stay?* Asked before it is urgent.

---

## Progression mechanics

1. **Named early.** The level and the specific gap are named at the start, not revealed at review time. Nobody should learn in a promotion conversation what they should have been doing for six months.
2. **Evidence pack.** Three to five concrete artifacts: a PR that raised the bar, an ADR, an incident they led, a design they changed someone's mind about, a person they visibly grew. Written by the developer, edited with the manager.
3. **Two-sprint rule.** Sustained behaviour at the next level for at least two sprints. Once is a good week.
4. **Peer input, three names, chosen by the developer.** Not anonymous. Anonymous feedback is either kind and useless or unkind and unaccountable.
5. **No surprises, either way.** A promotion should be a formality by the time it happens. So should a "not yet", and a "not yet" comes with two named, specific things and a date to revisit.
6. **Lateral is real progression.** A developer who moves into deep Dataverse platform work, or into data modelling, is not standing still. Depth is a direction.

---

## Mentoring against delivery pressure

Mentoring loses to delivery whenever it is unbudgeted. So it is budgeted.

| Mechanism | Detail |
|---|---|
| **Capacity, not slack** | Roughly 10 % of sprint capacity is planned for pairing and mentoring, taken off the top before commitment. It appears in the plan. Work that fits only when mentoring is skipped was overcommitted |
| **Pairing block** | Two hours a week, scheduled, paired deliberately — not always Senior/Junior. A Developer II teaching a Senior the portal is normal |
| **Weekly technical design session** | The team's main teaching venue: a real upcoming design, discussed in front of everyone ([cadence](sprint-cadence.md)). Juniors present sometimes, with a rehearsal beforehand |
| **Review as teaching** | Review comments explain the consequence, not just the fix. "This N+1 will pass UAT and fail on deadline day" teaches; "use a link-entity" does not |
| **Rotation** | Nobody owns a component permanently. The person who has never touched payments takes the next payments item, paired. Single-owner components are a delivery risk before they are a growth problem |
| **Ship-only block** | The weekly finishing block is also where a junior learns what "finished" costs — changelog, French, telemetry, waiver expiry |

**What gets cut when the sprint is genuinely on fire**: the pairing block shrinks to one hour, and the design session is skipped once. **What is never cut**: 1:1s, the [Definition of Done](definition-of-done.md), and review depth. Those three are the ones whose absence is invisible this month and expensive next quarter.

---

## The humane part

- **Growth is not linear.** People plateau, have hard quarters, care about things outside work. A flat six months after a strong year is a normal shape, not a warning sign.
- **Life comes first, and the schedule bends for it.** Leave, illness, caregiving, prayer times, second-language training, a bad week. A manager who protects the ceremony over the person will get the ceremony and lose the person.
- **On-call and incident load is work.** It comes out of capacity, not out of evenings, and it counts as evidence in a promotion pack.
- **Say the good thing in public, specifically, close to when it happened.** "Good job" is noise. "You caught the fiscal-year rounding case nobody else saw, and it would have been a finance ticket" is a thing someone remembers for a year.
- **Say the hard thing in private, early, once.** Then help. A concern held for three months is a manager's failure before it is a performance problem.
- **When someone outgrows the team, help them leave well.** The reputation of being a team people grow out of successfully is how the next hire gets made.
