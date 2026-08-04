# Production incident runbook

**Verdict: declare early, mitigate before you diagnose, and never let the person diagnosing also be the person answering the stakeholders.** Most incidents get long not because the fault was hard, but because nobody was in charge and the expert kept being interrupted.

The targets below are this team's own operating targets for a reference implementation. They are not a contracted service level with any organisation.

Related: [Definition of Done](definition-of-done.md) · [RACI](raci.md) · [ALM, branching and release](../07-alm-branching-release.md)

---

## Severity

| Sev | Definition | GrantFlow examples | Response starts | Updates |
|---|---|---|---|---|
| **1** | Critical business function unavailable, **or** any suspected exposure, loss or corruption of Protected B data | Applicants cannot submit on a competition deadline day; payment file transmitted with wrong amounts; a portal page returning another applicant's record | Immediately, including outside hours during an open competition window | Every 30 min |
| **2** | Major function degraded; a workaround exists but is costly | Merit matrix failing to save for some reviewers; payment integration dead-lettering; portal login slow enough to abandon | Within one business hour | Hourly |
| **3** | Single feature broken, workaround available, no data at risk | A view sorting wrongly; an amendment form validation firing incorrectly | Next business day, triaged into the sprint | Daily |
| **4** | Cosmetic or low impact | Layout imperfection; a French string reading awkwardly | Backlog | On change |

Three rules that override the table:

- **Any suspected Protected B disclosure is Sev 1**, regardless of how few records. It is escalated to the Security Assessor immediately and is never investigated quietly.
- **An accessibility defect that prevents a user of assistive technology from completing a task is Sev 2**, not Sev 4. The user cannot do the work; the fact that it looks fine to you is irrelevant.
- **Timing changes severity.** A defect worth Sev 3 in July is Sev 1 on the last day of a competition, and again during fiscal year-end payment runs.

---

## First responder: the first 15 minutes

Work top to bottom. Do not skip ahead to the interesting part.

1. **Declare.** If you are unsure whether it qualifies, declare it. Downgrading later costs nothing; a 40-minute private investigation costs 40 minutes.
2. **Open the incident channel and name roles out loud.**

   | Role | Who | Does |
   |---|---|---|
   | Incident Commander | Development Manager, or a named delegate | Decides. Owns severity, mitigation calls and the clock. **Never has hands on a keyboard** |
   | Operations lead | On-call developer / Solution Architect | The only person making changes |
   | Communications | DM or PO | Talks to stakeholders so nobody else has to |
   | Scribe | Anyone | Timestamped log in UTC — this becomes the review, and the record if data was involved |

   One person may hold two roles on a small team. The IC and the Operations lead are never the same person.
3. **Set provisional severity.** Upgrade freely; downgrade only with the IC's agreement.
4. **Capture evidence before you change anything**: correlation IDs, timestamps in UTC, affected user count, the exact solution version installed, screenshots. Mitigation destroys evidence.
5. **Check the deployment log first** (query 5 below). Most incidents follow a change. This one question resolves more incidents than any other.
6. **Stop the bleeding, then diagnose.** Work the mitigation ladder. Root cause can wait; users cannot.
7. **Announce every production change in the channel before making it.** No silent fixes — two people mitigating in different directions is its own outage.

The person who deployed the change does not run the incident. They are needed as the person who knows what changed, and that is a full-time job during the first hour.

---

## Application Insights queries

Every query here returns identifiers, counts and timings. **If one of them starts returning applicant names, reviewer names or free-text content, telemetry is carrying Protected B data and that is itself a Sev 1** ([logging rules](coding-standards-csharp.md#logging-and-correlation)).

**1 · Blast radius — what is failing, and how much**

```kusto
requests
| where timestamp > ago(30m)
| where cloud_RoleName startswith "grantflow"
| summarize total = count(), failed = countif(success == false)
    by bin(timestamp, 5m), cloud_RoleName, operation_Name
| extend failureRatePct = round(100.0 * failed / total, 1)
| where failed > 0
| order by timestamp desc, failed desc
```

**2 · Follow one operation end to end by correlation ID**

```kusto
let corr = "PASTE-CORRELATION-ID";
union requests, dependencies, exceptions, traces
| where timestamp > ago(6h)
| where operation_Id == corr or tostring(customDimensions["CorrelationId"]) == corr
| project timestamp, itemType,
          name = coalesce(name, type, message),
          resultCode, duration, success, severityLevel,
          component = tostring(customDimensions["Component"])
| order by timestamp asc
```

This is the query that justifies the correlation-ID gate in the [Definition of Done](definition-of-done.md). Without it, a plugin → Service Bus → Function failure is three separate investigations.

**3 · Plugin exceptions, grouped by cause**

```kusto
exceptions
| where timestamp > ago(2h)
| where tostring(customDimensions["Component"]) == "Plugin"
| summarize occurrences = count(),
            distinctUsers = dcount(user_Id),
            firstSeen = min(timestamp),
            sampleCorrelationId = any(tostring(customDimensions["CorrelationId"]))
    by problemId, step = tostring(customDimensions["PluginStep"])
| order by occurrences desc
```

`firstSeen` against the deployment log tells you within a minute whether this is new.

**4 · Outbound integration health**

```kusto
dependencies
| where timestamp > ago(2h)
| where target has_any ("orcid", "cra", "payments", "servicebus")
| summarize calls = count(),
            failures = countif(success == false),
            p50 = percentile(duration, 50),
            p95 = percentile(duration, 95),
            p99 = percentile(duration, 99)
    by target, bin(timestamp, 5m)
| extend failureRatePct = round(100.0 * failures / calls, 1)
| order by timestamp desc
```

**5 · Did a deployment cause this?**

```kusto
customEvents
| where name == "SolutionImported"
| where timestamp > ago(48h)
| project timestamp,
          solution    = tostring(customDimensions["SolutionName"]),
          version     = tostring(customDimensions["SolutionVersion"]),
          environment = tostring(customDimensions["Environment"]),
          buildId     = tostring(customDimensions["BuildId"])
| order by timestamp desc
```

**6 · Portal latency — everyone, or one page?**

```kusto
requests
| where timestamp > ago(3h)
| where cloud_RoleName == "grantflow-portal"
| summarize requests = count(),
            p50 = percentile(duration, 50),
            p95 = percentile(duration, 95),
            serverErrors = countif(toint(resultCode) >= 500)
    by bin(timestamp, 5m), operation_Name
| order by p95 desc
```

**7 · Dead-lettered messages**

```kusto
traces
| where timestamp > ago(12h)
| where message has "DeadLetter" or isnotempty(tostring(customDimensions["DeadLetterReason"]))
| project timestamp,
          reason        = tostring(customDimensions["DeadLetterReason"]),
          messageId     = tostring(customDimensions["MessageId"]),
          correlationId = tostring(customDimensions["CorrelationId"])
| order by timestamp desc
```

**8 · Throttling**

```kusto
dependencies
| where timestamp > ago(2h)
| where resultCode in ("429", "503")
| summarize throttled = count() by bin(timestamp, 1m), target, resultCode
| order by timestamp desc
```

**9 · Submission volume — is this load or is this us?**

```kusto
customEvents
| where name == "ApplicationSubmitted"
| where timestamp > ago(24h)
| summarize submissions = count()
    by bin(timestamp, 15m), competition = tostring(customDimensions["CompetitionCode"])
| render timechart
```

---

## Mitigation ladder

Take the lowest rung that works. Escalate only when it does not.

| Rung | Action | Time | What it costs |
|---|---|---|---|
| 1 | **Turn the feature off** — flip the Dataverse environment variable guarding the behaviour | Minutes | Nothing, if the flag exists. Every risky behaviour is built behind one for exactly this moment |
| 2 | **Deactivate the plugin step** in the affected registration | Minutes | You also lose the validation that step performs. State in the channel what is no longer enforced |
| 3 | **Pause the integration** — stop the Function or disable the Service Bus subscription | Minutes | Messages accumulate rather than fail. Watch TTL and dead-letter depth |
| 4 | **Roll forward** with a patched build through the pipeline | Hours | The real fix. Preferred over restore in almost every case |
| 5 | **Restore the environment from backup** | Hours, plus a data-loss window | Last resort. Requires the Product Owner's decision, not the team's |

### What "rollback" actually means on Dataverse

Be precise about this before an incident, not during one:

- **You cannot import an older managed solution version over a newer one.** Dataverse rejects a lower version. "Just roll back the solution" is not an available action.
- **Uninstalling a managed solution deletes the data in the tables it introduced.** It is never a production rollback option.
- Therefore a rollback is a **roll forward**: rebuild the previous known-good source at a *higher* version number and deploy it through the pipeline.

```powershell
pac auth create --environment https://grantflow-prod.crm.dynamics.com

# What is actually installed right now — confirm before assuming
pac solution list

# Roll forward: previous known-good source, rebuilt with a higher version
pac solution import `
  --path ./artifacts/GrantFlow_1_8_3_managed.zip `
  --activate-plugins `
  --force-overwrite `
  --publish-changes `
  --max-async-wait-time 60
```

`--force-overwrite` overwrites unmanaged customisations in the target. It does **not** permit a downgrade.

```powershell
# Take a backup before any risky mitigation
pac admin backup --environment <environment-id> --label "pre-mitigation-2026-08-03"
```

Restores are performed from the Power Platform admin centre or `pac admin restore`, and always with the Product Owner's explicit decision — a restore reverses every transaction since the backup point, including legitimate ones.

---

## Communication

Stakeholders will invent a worse story than the true one if you leave a gap. Send the first message before you understand the cause.

**Initial notification — within 15 minutes of declaring**

```
[GrantFlow] Sev <n> incident — <one line, user-visible impact>

Status:   Investigating
Started:  <time, with time zone>
Impact:   <who is affected and what they cannot do>
Workaround: <what to tell users now, or "none yet">
Next update: <time — commit to it and honour it>
Incident Commander: <name>
```

**Update**

```
[GrantFlow] Sev <n> — update <time>

What we know:  <facts only>
What we've done: <mitigations applied>
Current impact:  <changed or unchanged>
Next update:   <time>
```

**Resolution**

```
[GrantFlow] Sev <n> — resolved <time>

Impact:    <what, to whom, for how long>
Cause:     <one plain sentence>
Fix:       <what was changed>
Follow-up: Post-incident review by <date>; actions tracked in the backlog
Anything users must do: <re-submit, re-check, or nothing>
```

Rules: no speculation about cause in an update; give a next-update time and honour it even when there is no news ("still investigating, next update 14:30" is a complete update); and for anything involving personal information, the Security Assessor approves the wording before it is sent.

---

## Post-incident review

Held within five business days for Sev 1 and Sev 2. Blameless: the question is what made the mistake possible, not who made it. Attendance is the responders plus anyone who wants to learn. Thirty minutes, written up in the repository.

```markdown
# PIR — <short title> — <date>

## Summary
<Three sentences. What broke, who it affected, how it was resolved.>

## Impact
| Measure | Value |
|---|---|
| Users affected | |
| Duration of impact | |
| Data affected | |
| Business consequence | |

## The three numbers
| Measure | Value | Comment |
|---|---|---|
| Time to detect | | From first user impact to someone knowing |
| Time to mitigate | | From knowing to impact stopping |
| Time to resolve | | From knowing to the real fix deployed |

## Timeline (UTC)
| Time | Event |
|---|---|

## Detection
How did we find out? If a user told us before monitoring did, that is a finding
and it gets an action item.

## Contributing factors
<Plural, deliberately. Single-cause incidents are rare; single-cause stories are common.>

## What went well
<Name it. Teams that only list failures stop volunteering for incidents.>

## Action items
| # | Action | Type (prevent / detect / mitigate) | Owner | Sprint |
|---|---|---|---|---|

## Rejected actions
<What we considered and chose not to do, and why. This is the section that
stops the same suggestion being re-raised every quarter.>
```

Two standing rules: **no action item may be "be more careful"** — if the only defence is human vigilance, the system is the problem. And **action items enter the next sprint with an owner and a number**, or they were not really agreed.
