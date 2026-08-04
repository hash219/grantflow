# ADR-0002 — Thin plugins over a pure domain layer

| | |
|---|---|
| **Status** | Accepted |
| **Decided** | At project inception, before the first table was created |
| **Supersedes** | — |
| **Related** | [ADR-0003 Dataverse as system of record](0003-dataverse-as-system-of-record.md) · [Testing strategy](../08-testing-strategy.md) · [C# coding standards](../team/coding-standards-csharp.md) |

---

## Decision

Business rules live in `GrantFlow.Domain`, a `netstandard2.0` library with **no reference to the Dataverse SDK, to Azure, or to anything that performs I/O**. Plugins are adapters: they read the execution context, load what the rules need, call the rules, and write the answer back. Nothing decides anything inside a plugin.

The constraint is enforced by a test, not by a convention — [`ArchitectureTests.cs`](../../tests/GrantFlow.Domain.Tests/ArchitectureTests.cs) fails the build if a forbidden reference appears.

## Context

Dynamics 365 plugin code is, by default, untestable, and the industry has quietly agreed to treat that as normal.

The default shape welds the decision to the platform:

```csharp
public void Execute(IServiceProvider serviceProvider)
{
    var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
    var factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
    var service = factory.CreateOrganizationService(context.UserId);

    var target = (Entity)context.InputParameters["Target"];
    var competition = service.Retrieve("grf_competition", /* … */);

    if (target.GetAttributeValue<Money>("grf_total").Value > competition.GetAttributeValue<Money>("grf_max").Value)
    {
        throw new InvalidPluginExecutionException("Budget exceeds the maximum.");
    }
    // …twenty more rules, interleaved with twenty more retrieves
}
```

Every rule in that method needs an organisation to exercise. So it is exercised by deploying and clicking.

The consequences compound in a predictable order:

1. **Feedback moves from seconds to minutes.** Verifying a rule change means importing a solution and reproducing a scenario in a browser.
2. **Coverage becomes aspirational.** Nobody clicks through the leap-year case, the applicant with two co-applicants at the same affiliated hospital, or the budget whose lines sum to a cent under the total.
3. **A manual regression script appears**, then grows, then stops being run in full.
4. **Refactoring stops.** With no safety net, the safe move is always to add a branch rather than restructure. The method reaches four hundred lines.
5. **Velocity collapses around sprint nine**, and the diagnosis offered is usually "the platform is slow to develop on."

The platform is not the problem. The coupling is.

Worth naming plainly: the rules in this domain are not incidental complexity. Reviewer conflict of interest, severity normalisation and fiscal-year payment splitting are decisions that get audited, challenged, and occasionally litigated. They are the last logic in the system that should be verifiable only by clicking.

## Options considered

| Option | Verdict |
|---|---|
| **Logic in plugins, integration-tested against a Dev environment** | Rejected. Needs a live organisation, runs in minutes, and shares mutable state between tests. The suite becomes flaky, then ignored. |
| **Logic in plugins, unit-tested with a mocking framework** | Rejected. Tests assert that the SDK was called in a particular order, so they break on refactors that change nothing and pass on changes that break behaviour. It also imports a commercial licence into the build. |
| **Logic in Power Automate / low-code** | Rejected for rules of this weight. Not diff-reviewable, not unit-testable, and merit normalisation is not expressible. Retained for orchestration and notification, where it is the right tool. |
| **Logic in a pure domain library; plugins as adapters** | **Accepted.** |

## Consequences

**What this buys**

- The expensive-to-test surface shrinks to a handful of adapters. The part that changes every sprint — policy — is the part that is cheapest to test.
- 3,589 tests run in about 250 ms, with no organisation, no mocking framework, and no shared state. Developers run them before every commit because doing so costs nothing.
- One compiled implementation of each rule is loaded by the plugin, by the Azure Functions, and by the test suite. Three copies cannot drift because there are not three copies.
- Rules read as policy. A programme officer can be walked through `ConflictOfInterestDetector` and follow it. That has already caught two misunderstandings that would otherwise have reached a committee.
- Onboarding shortens. A new developer is productive in the domain layer on day two, before they understand the plugin pipeline.

**What this costs**

- A mapping layer exists that would not otherwise. It is real code and it needs maintaining.
- Two hops to follow a rule end to end: plugin, then domain. Mitigated by keeping adapters short enough to read whole.
- `netstandard2.0` gives up newer language and BCL features. Records need a six-line `IsExternalInit` polyfill; `Math.Clamp` and `HashCode.Combine` are unavailable. Small, and paid once.
- The discipline is easy to breach. One developer needing a single value from Dataverse inside a rule adds the SDK reference and ships; nothing breaks that day. That is why the constraint is a test rather than a paragraph in a standards document.

## How it looks in practice

The whole of the eligibility plugin, minus its comments:

```csharp
protected override void ExecuteCore(IPluginContext context)
{
    RequireStage(context, PreOperationStage);
    RequireSynchronous(context);

    var repository = new ApplicationRepository(context.UserService, context.OperationCreatedOn);

    var application = repository.GetApplication(context.Target.Id, context.Target, context.PreImage);
    var competition = repository.GetCompetition(application.CompetitionId);
    var institution = repository.GetInstitution(application.AdministeringInstitutionId);

    var duplicate = repository.HasAnotherLiveApplication(
        application.CompetitionId, application.PrincipalInvestigator.Id, application.Id);

    var outcome = new EligibilityRuleEngine().Evaluate(new EligibilityContext(
        application, competition, institution,
        context.OperationCreatedOn, EligibilityStage.Submission, duplicate));

    context.Target[SchemaOutcome] = outcome.ToAuditString(Language.English);
    context.Target[SchemaCheckedOn] = context.OperationCreatedOn;

    if (outcome.HasBlockingFailures)
    {
        throw new InvalidPluginExecutionException(outcome.ToUserMessage(context.UserLanguage));
    }
}
```

Twenty-two eligibility rules run in that call. None of them is in this file, and none of them has heard of Dataverse.

## Rules that follow from this

These are enforced in [code review](../team/code-review-checklist.md):

1. A plugin that contains a comparison against a policy value has business logic in it. Move it.
2. `GrantFlow.Domain` acquires no package references without an ADR superseding this one.
3. Time is an input. Rules receive an evaluation date; they do not read the clock. `ArchitectureTests` enforces this too.
4. Adapters map and delegate. If an adapter needs a branch, the branch is probably a rule.

## Revisit if

- The mapping layer grows large enough that its own defect rate becomes material. That would suggest the domain model has drifted from the storage model far enough to warrant reshaping one of them.
- Microsoft ships a plugin runtime targeting modern .NET, at which point `netstandard2.0` stops being necessary and the polyfills can go.
