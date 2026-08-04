# GrantFlow

**A reference implementation of a modern grants management solution on Microsoft Power Platform, Dynamics 365, Dataverse and Azure — built the way a delivery team should be asked to build it.**

[English](README.md) · [Français](README.fr.md)

---

## What this is (and what it isn't)

This is a **portfolio reference implementation**, not a production system and not affiliated with any federal agency. It exists to answer one question concretely rather than in prose:

> *When a Development Manager says "I'll establish development best practices, coding standards, branching strategies and DevOps pipelines" — what does that actually look like in a repository?*

Everything here builds and every test runs. There is no pseudocode, no `TODO: implement`, and no screenshots standing in for code.

| | |
|---|---|
| **Domain** | Research grants & contributions — competitions, applications, eligibility, peer review, merit ranking, awards, payments |
| **Platform** | Dataverse, Model-driven apps, Power Pages, Power Automate, Azure Functions, Azure Service Bus, Application Insights |
| **Languages** | C# (.NET Standard 2.0 / .NET Framework 4.6.2 / .NET 8), TypeScript |
| **Tests** | 3,589 C# tests and 53 TypeScript tests. No mocking framework. Whole suite under a second |
| **Bilingual** | Data model, UI, portal, validation messages and documentation in English and French |
| **Accessibility** | WCAG 2.1 AA as a build gate, not a review comment |

---

## The one architectural idea worth stealing

Most Dynamics 365 plugin code is untestable, and everybody has quietly agreed to pretend that's normal. Business rules get welded directly to `IOrganizationService`, so the only way to exercise them is to deploy to an environment and click. Teams then compensate with manual regression scripts, and velocity collapses somewhere around sprint nine.

GrantFlow inverts it:

```
┌──────────────────────────────────────────────────────────────┐
│  GrantFlow.Domain            netstandard2.0                  │
│  Pure business rules. Zero Dataverse references.             │
│  Eligibility · Conflict of interest · Merit normalisation    │
│  Ranking · Fiscal-year payment scheduling                    │
│                                                              │
│  ✔ 3,589 tests, no mocks, ~250 ms                            │
└───────────────▲──────────────────▲───────────────▲───────────┘
                │                  │               │
    ┌───────────┴──────┐  ┌────────┴───────┐  ┌────┴──────────┐
    │ GrantFlow        │  │ GrantFlow      │  │ merit-score-  │
    │ .Plugins         │  │ .Integrations  │  │ matrix (PCF)  │
    │ net462           │  │ .NET 8 isolated│  │ TypeScript    │
    │                  │  │                │  │               │
    │ Thin adapters.   │  │ ORCID, CRA BN, │  │ Reviewer UI.  │
    │ Map context in,  │  │ ISO 20022      │  │ Scoring math  │
    │ map result out.  │  │ payments       │  │ contract-     │
    │ ~40 lines each.  │  │                │  │ tested against│
    │                  │  │                │  │ the C# side   │
    └──────────────────┘  └────────────────┘  └───────────────┘
```

A plugin becomes an adapter, not a place where logic lives:

```csharp
protected override void Execute(IPluginContext ctx)
{
    var application = _mapper.ToApplication(ctx.Target, ctx.PreImage);
    var competition = _competitions.GetById(application.CompetitionId);

    var outcome = new EligibilityRuleEngine().Evaluate(application, competition);

    if (outcome.HasBlockingFailures)
        throw new InvalidPluginExecutionException(outcome.ToUserMessage(ctx.UserLanguage));

    _mapper.WriteOutcome(ctx.Target, outcome);
}
```

The rule engine that decides *what is eligible* has never heard of Dataverse. It can be unit tested exhaustively, reasoned about by a policy analyst, and reused unchanged by an Azure Function, a Power Pages portal API, or a batch reconciliation job.

**Consequence for a delivery manager:** the expensive-to-test surface shrinks to a handful of thin adapters, and the part that changes every sprint — policy — is the part that is cheapest to test.

→ [ADR-0002: Thin plugins, pure domain](docs/adr/0002-thin-plugins-pure-domain.md)

---

## Three problems it solves properly

Grants management looks like CRUD until you meet the parts that aren't. These three are implemented in full, with tests, because they're where real programs get into trouble.

### 1. Conflict of interest detection for peer review

Assigning reviewers is a graph problem with legal consequences. GrantFlow models the relationship graph between reviewers and applicants and evaluates twelve conflict rules, each classified as **absolute** (reviewer must be removed) or **manageable** (declare, recuse from specific discussion, or proceed with chair's note).

Detected relationships include shared institution, co-authorship inside a configurable lookback window, supervisor/trainee history, co-investigator on an active award, shared commercial interest, and same-competition applicant status.

The output is never a boolean. It's an auditable list of findings, each with a code, a severity, a bilingual rationale, and the evidence that triggered it — because "the system said no" is not a defensible answer when a decision is challenged.

→ [`ConflictOfInterestDetector.cs`](src/domain/GrantFlow.Domain/PeerReview/ConflictOfInterestDetector.cs) · [tests](tests/GrantFlow.Domain.Tests/PeerReview/ConflictOfInterestDetectorTests.cs)

### 2. Reviewer severity normalisation

Two reviewers score the same proposal 6.0 and 8.5. That is usually not a disagreement about the proposal — it's a difference in how each reviewer uses the scale. A reviewer who marks everything 4–6 will systematically sink every application they touch if you take a naive mean.

GrantFlow standardises each reviewer's scores against their own distribution (z-score, rescaled to the rubric range), with explicit guards that matter in practice:

- fewer than *n* reviews → don't normalise, the sample can't support it
- zero variance (a reviewer who scored everything identically) → don't normalise, fall back to raw
- normalisation is **reported alongside** the raw score, never silently substituted

It also computes inter-reviewer dispersion and flags applications where reviewers genuinely diverge, so the committee spends its scarce discussion time on the contested ones instead of the unanimous ones.

→ [`MeritScoringService.cs`](src/domain/GrantFlow.Domain/PeerReview/MeritScoringService.cs) · [tests](tests/GrantFlow.Domain.Tests/PeerReview/MeritScoringServiceTests.cs)

### 3. Fiscal-year payment scheduling

A three-year award starting mid-September doesn't divide into three equal payments. It divides across **four** federal fiscal years (April 1 – March 31), pro-rated, and the cents have to land exactly — a schedule whose instalments sum to $149,999.99 against a $150,000 award is a finance ticket and an audit finding.

GrantFlow generates instalment schedules that split on fiscal-year boundaries, pro-rate by day count, apply holdback, and distribute rounding remainder deterministically so the sum equals the award to the cent. Amendments re-plan only unpaid instalments, leaving disbursed history immutable.

The property test that matters:

```csharp
[Theory]
[MemberData(nameof(AwardScenarios))]   // 500+ generated scenarios
public void Schedule_always_sums_exactly_to_award_amount(Award award)
    => Assert.Equal(award.TotalAmount, Generate(award).Sum(i => i.Amount));
```

→ [`PaymentScheduleGenerator.cs`](src/domain/GrantFlow.Domain/Awards/PaymentScheduleGenerator.cs) · [tests](tests/GrantFlow.Domain.Tests/Awards/PaymentScheduleGeneratorTests.cs)

---

## Bilingual by construction

Bilingual delivery fails when French is a translation pass at the end. GrantFlow treats both official languages as a modelling constraint from the first commit.

| Layer | How |
|---|---|
| Data model | `LocalizedText` value object — public-facing content cannot be persisted with one language missing |
| Validation | Every rule emits a code plus both messages; the UI picks a language, the rule never does |
| Portal | Power Pages templates resolve content by language, with `lang` attributes correct for screen readers |
| Errors | Plugin exceptions surface in the user's language, not the server's |
| Documentation | Architecture and operating docs maintained in both languages |
| Tests | A test fails the build if a user-facing message ships with an empty French string |

That last row is the one that actually holds the line — and it has already earned its place. It caught five conflict of interest messages shipping a literal `{0}` to reviewers, because the bilingual text had been built but never formatted. Every one of them would have passed code review; all five read perfectly in the source.

→ [`BilingualCompletenessTests.cs`](tests/GrantFlow.Domain.Tests/BilingualCompletenessTests.cs) · [Bilingual strategy](docs/03-bilingual-strategy.md) · [`LocalizedText.cs`](src/domain/GrantFlow.Domain/Common/LocalizedText.cs)

---

## One more thing worth stealing: the cross-language contract

The reviewer's weighted score is computed twice — in the browser so the number moves as they type, and on the server because a value a browser sent is not evidence of anything. That duplication cannot be removed. It is the price of a responsive form over an authoritative record.

What can be removed is the drift. [`merit-scoring-cases.json`](tests/fixtures/merit-scoring-cases.json) holds fourteen agreed cases. Both [the C# test](tests/GrantFlow.Domain.Tests/CrossLanguageContractTests.cs) and [the TypeScript test](src/pcf/merit-score-matrix/src/scoring.contract.test.ts) read it. Change either implementation in a way that moves a result and a build fails **in the other language**, on the pull request that made it.

Without that, the two agree until someone adjusts a rounding mode, and the symptom surfaces months later as a reviewer insisting the score on their screen was not the score in the file. That is a conversation about whether the system can be trusted, and it is not won by explaining floating-point arithmetic.

---

## Repository map

```
docs/            Architecture, data model, security, ALM, and team operating docs
  adr/           Numbered architecture decision records — the "why", preserved
  team/          Definition of Done, code review checklist, onboarding, RACI
src/
  domain/        Pure business rules (netstandard2.0) — the heart of the solution
  plugins/       Dataverse plugins (net462) — thin adapters over the domain
  functions/     Azure Functions (.NET 8 isolated) — external integrations
  pcf/           PowerApps Component Framework control (TypeScript)
  webresources/  Model-driven form scripts (TypeScript)
  portal/        Power Pages templates, web roles, table permissions
  solutions/     Unpacked Dataverse solution — tables, forms, views, roles
tests/           Unit and integration test projects
build/           Pipeline definitions and PowerShell automation
```

---

## Running it

No Dataverse tenant required — the domain and integration suites are self-contained.

```bash
dotnet test
```

```bash
npm --prefix src/pcf/merit-score-matrix ci && npm --prefix src/pcf/merit-score-matrix test
```

Deploying the solution to an environment requires the Power Platform CLI and a target org; see [ALM, branching and release](docs/07-alm-branching-release.md).

---

## Where to look first

If you have five minutes and want to judge the engineering rather than the README:

| Read this | Because |
|---|---|
| [`ConflictOfInterestDetector.cs`](src/domain/GrantFlow.Domain/PeerReview/ConflictOfInterestDetector.cs) | Hardest domain logic, and where auditability is designed in |
| [`PaymentScheduleGenerator.cs`](src/domain/GrantFlow.Domain/Awards/PaymentScheduleGenerator.cs) | Money, rounding and fiscal calendars done exactly |
| [`ValidateApplicationEligibility.cs`](src/plugins/GrantFlow.Plugins/ValidateApplicationEligibility.cs) | Twenty-two rules run from this file. None of them is in it |
| [ADR-0002](docs/adr/0002-thin-plugins-pure-domain.md) | The decision the rest of the codebase hangs from |
| [`ArchitectureTests.cs`](tests/GrantFlow.Domain.Tests/ArchitectureTests.cs) | That decision, enforced by the build rather than by a document |
| [Code review checklist](docs/team/code-review-checklist.md) | How the team is actually held to a standard |
| [`pr-validation.yml`](build/azure-pipelines/pr-validation.yml) | What can't merge |

## Verified state

Every number above came from a run, not an estimate. Reproduce with `dotnet test` and `npm test`.

| Check | Result |
|---|---|
| `dotnet build GrantFlow.sln` | Succeeds — 3 target frameworks, **0 warnings** with `TreatWarningsAsErrors` |
| `dotnet test` | **3,589 passed**, 0 failed, ~250 ms |
| `npm run typecheck` | Clean under `strict` + `noUncheckedIndexedAccess` |
| `npm test` | **53 passed**, 0 failed |
| Cross-language contract | 14 shared cases, C# and TypeScript agree exactly |

---

## Licence

MIT — see [LICENSE](LICENSE).

Not affiliated with, endorsed by, or derived from any federal granting agency's systems. All domain rules are modelled from publicly documented grants administration practice and are illustrative.
