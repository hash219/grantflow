# Sprint cadence

**Verdict: two-week sprints, roughly nine hours of ceremony per sprint, and one protected half-day a week where the only permitted work is finishing.** The Development Manager's job in every ceremony below is the same — remove the reason the team cannot do what it already knows how to do.

The sprint runs **Wednesday to Tuesday**. Deliberately: planning is not on a Monday when people are away, review and retro are not on a Friday when people have left, and no deployment lands within a day of a weekend.

Related: [Definition of Ready](definition-of-ready.md) · [Definition of Done](definition-of-done.md) · [RACI](raci.md) · [Mentoring ladder](mentoring-ladder.md)

---

## Ceremonies

| Ceremony | When | Time-box | Attends | Output |
|---|---|---|---|---|
| Backlog refinement | Thursdays, weekly | 60 min | Team, PO, BA; SA/DA on demand | Items Ready — or refused, with the reason named |
| Sprint planning | Day 1 (Wed) 09:30 | 90 min | Team, PO | Sprint goal, committed items, capacity, one named risk |
| Daily stand-up | Daily 09:15 | 15 min | Team | Blockers with an owner |
| Technical design session | Mondays 14:00 | 60 min | Team, SA; DA/SEC as topic requires | A decision, an ADR, or a named follow-up owner |
| Ship-only block | Thursdays 13:00–17:00 | 4 h | Team | Things finished. No new work started |
| Release readiness | Day 9 (Mon) 15:00 | 30 min | DM, QA, PO, SA | Go / no-go, rollback plan, release notes |
| Sprint review | Day 10 (Tue) 13:30 | 45 min | Team, PO, stakeholders | Working software seen, in both languages |
| Retrospective | Day 10 (Tue) 15:00 | 45 min | Team | At most two actions, each with an owner |

---

## The Development Manager's role in each

### Backlog refinement — 60 min, weekly

Not a design session and not a status meeting. Items are read, questioned, and either made [Ready](definition-of-ready.md) or refused.

**The DM does:** enforce the Definition of Ready, out loud, in front of everyone — including refusing an item the PO wants. Watch for the item nobody asks a question about; that is usually the item nobody understands. Flag capacity and skill risk early ("only one person has touched payments — pair it"). Time-box the discussion and park the design.

**The DM does not:** set priority (Product Owner), decide the design (Solution Architect), or answer the domain questions (Business Analyst).

### Sprint planning — 90 min, Day 1

**The DM does:** bring capacity honestly and in writing — leave, on-call rotation, onboarding load, the mentoring budget, the ship-only block. Protect the ship block from being planned over. Ask the one question that matters at the end: *"what would make this sprint a failure?"* and write the answer on the board. Ensure at least one item is deliberately a stretch for someone growing into it.

**The DM does not:** commit on the team's behalf, adjust an estimate, or negotiate scope with the PO in front of the team instead of with the team.

Capacity model: plan to roughly **70 % of nominal** capacity. The remaining 30 % is ceremony (~11 %), mentoring (~10 %), and support and incidents (~9 %). A team planned at 100 % is a team that is late every sprint and does not know why.

### Daily stand-up — 15 min

Fifteen minutes, standing, same time, three questions, no laptops.

**The DM does:** attend, and let a rotating facilitator run it. Listen for two signals — a blocker mentioned twice, and the person who has said "still working on it" for three days. Take both out of the meeting and into a conversation. Remove obstacles the same day.

**The DM does not:** ask for status. The moment stand-up becomes a report to the manager, the team starts optimising the report instead of the work. If the DM needs status, the board has it.

### Weekly technical design session — 60 min

One or two real, upcoming designs. Code and diagrams open, no slides. This is the team's main teaching venue as well as its main design venue.

**The DM does:** schedule it, protect it (it is the ceremony most often sacrificed and the one that costs most when it is), ensure a junior presents at least monthly with a rehearsal beforehand, and make sure any real decision becomes an [ADR](../adr/0002-thin-plugins-pure-domain.md) rather than tribal memory.

**The DM does not:** decide the design. The Solution Architect is accountable ([RACI](raci.md)).

### Sprint review — 45 min, Day 10

Working software in the Test environment. Not slides, not a screenshot, not a recording.

**The DM does:** insist the person who built it demonstrates it. Ensure the demo is run in **both official languages** and that at least one flow is walked keyboard-only — because a review is the cheapest place for a stakeholder to see that accessibility and French are real here, not a phase. Keep it from decaying into a status meeting.

**The DM does not:** speak for the team's work.

### Retrospective — 45 min, Day 10

Rotating facilitator. At most two actions, each with an owner, each appearing in the next sprint's plan. A retro that produces five actions produces zero.

**The DM does:** commit to exactly one action they personally own, and report on it first at the next retro. Once a quarter, sit out entirely and receive the write-up — some things are not sayable in front of a manager, and pretending otherwise does not make them sayable.

**The DM does not:** defend decisions, or let the retro become a complaint session with no owner. Every complaint becomes an action, a decision to accept it, or an escalation.

### Release readiness — 30 min, Day 9

Regression complete, release notes drafted, rollback plan written and specific ([runbook](incident-runbook.md#mitigation-ladder)), environment variables and connection references confirmed for the target, solution version correct. Go / no-go recorded. QA is accountable for readiness; the Product Owner approves the release itself.

---

## The one ship-only block per week

**Thursday 13:00–17:00. No meetings, no new work. The only permitted activity is finishing something.**

| Permitted | Not permitted |
|---|---|
| The PR that has been open four days | Starting a new item |
| A flaky test | Refactoring "while we're here" |
| Missing French strings, changelog, solution version bump | Investigating an interesting bug that affects nobody |
| A waiver about to expire | Meetings of any kind |
| Accessibility fixes on already-built UI | Design discussion |
| Documentation that is now wrong | — |

If nothing needs finishing, the block is used to retire a known risk — a rollback rehearsal, a load test before a competition deadline, a telemetry gap. It is **never** used to start a feature.

The reason this rule exists is unglamorous: the last 10 % of a change is the part with no dopamine in it, so it loses every negotiation against starting something new. Giving it a protected block is cheaper than the alternative, which is four items at "95 % done" on the last day of the sprint.

---

## Sprint calendar

| Day | | Fixed | Notes |
|---|---|---|---|
| 1 | Wed | Planning 09:30 (90 min) | Coding starts the same day. No "planning day" |
| 2 | Thu | Refinement 10:00 · **Ship block 13:00–17:00** | |
| 3 | Fri | — | Deepest uninterrupted work day; keep it clear |
| 4 | Mon | Design session 14:00 | |
| 5 | Tue | — | Mid-sprint check: is the goal still reachable? Say so now, not on Day 10 |
| 6 | Wed | — | |
| 7 | Thu | Refinement 10:00 · **Ship block 13:00–17:00** | Next sprint's items must be Ready by end of this session |
| 8 | Fri | — | Feature-complete target. Anything not complete is a Day 9 conversation |
| 9 | Mon | Design session 14:00 · Release readiness 15:00 | |
| 10 | Tue | Review 13:30 · Retro 15:00 | Deploy Wednesday, never Friday |

---

## Ceremony load, stated honestly

| Ceremony | Per sprint |
|---|---|
| Refinement (2 × 60 min) | 2 h 00 |
| Planning | 1 h 30 |
| Daily (9 × 15 min) | 2 h 15 |
| Design session (2 × 60 min) | 2 h 00 |
| Review | 0 h 45 |
| Retro | 0 h 45 |
| **Total** | **9 h 15 — about 11 % of a 10-day sprint** |

The number is written down because a team that will not state its meeting load always underestimates it, and then blames the estimates.

---

## Fiscal and competition calendar overlay

The grants calendar constrains deployment more than the sprint calendar does.

| Window | Rule |
|---|---|
| 72 hours before a competition submission deadline, and 24 hours after | No production deployment. This is peak load and peak consequence |
| Fiscal year-end, roughly mid-February to mid-April | Changes touching payments or awards go early in the window, with PO sign-off. Nothing payment-related deploys in the last two weeks of March |
| Peer review committee meeting weeks | No deployment touching review, scoring or conflict-of-interest surfaces |
| Any Friday, and the day before a statutory holiday | No production deployment. Debugging on a Saturday is a choice, and it is a bad one |
| Declared incident open at Sev 1 or Sev 2 | No unrelated deployment until it is resolved |

Frozen windows are known months ahead. They belong in refinement, not in a Day 9 surprise.

---

## Anti-patterns this cadence is designed against

| Anti-pattern | Countermeasure |
|---|---|
| Stand-up as a status report to the manager | Rotating facilitator; the DM does not ask for status |
| Refinement turning into design | Design is parked and taken to Monday's session |
| Retro with no actions, or fifteen | Maximum two, owner named, in the next sprint's plan |
| Planning without honest capacity | Capacity written on the board before any item is picked |
| Review as a slide deck | Working software on Test, demonstrated by its author, in both languages |
| Work at "95 % done" every sprint end | The weekly ship-only block |
| Ceremonies cancelled during crunch | The design session may be skipped once; 1:1s, review depth and the Definition of Done never are |
