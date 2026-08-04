# C# coding standards

**Verdict: the compiler and the analyzers enforce these, not the reviewer.** Anything in this document that can be a build error is a build error. What remains is judgement, and judgement is what code review is for.

Scope: `GrantFlow.Domain` (netstandard2.0), `GrantFlow.Plugins` (net462), `GrantFlow.Integrations` (.NET 8 isolated worker).

Related: [Code review checklist](code-review-checklist.md) · [ADR-0002](../adr/0002-thin-plugins-pure-domain.md)

---

## Naming

| Element | Convention | Example |
|---|---|---|
| Namespace | `GrantFlow.<Assembly>.<Area>` | `GrantFlow.Domain.PeerReview` |
| Type | PascalCase, no `I` except interfaces, no `Helper`/`Manager`/`Util` | `ConflictOfInterestDetector` |
| Interface | `I` + capability | `IClock`, `ICompetitionRepository` |
| Method | Verb phrase; predicates read as questions | `Evaluate`, `IsEligible` |
| Private field | `_camelCase` | `_competitions` |
| Constant | PascalCase | `MaxReviewersPerApplication` |
| Async method | `Async` suffix — only where it is genuinely async | `SubmitPaymentFileAsync` |
| Test | `Method_condition_expectedOutcome` | `Schedule_when_award_spans_four_fiscal_years_sums_to_total` |
| Dataverse logical name constant | Grouped in a generated `Columns`/`Tables` class | `Tables.Application.SubmittedOn` |

Domain types use domain vocabulary. If a policy analyst would not recognise the class name, it is the wrong name. `MeritScoringService`, not `ScoreCalcEngine2`.

---

## Project settings

`Directory.Build.props` at the repository root applies to every project:

```xml
<Project>
  <PropertyGroup>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
    <AnalysisLevel>latest-recommended</AnalysisLevel>
    <AnalysisMode>All</AnalysisMode>
    <Deterministic>true</Deterministic>
    <ContinuousIntegrationBuild
        Condition="'$(TF_BUILD)' == 'true'">true</ContinuousIntegrationBuild>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
  </PropertyGroup>
</Project>
```

Warnings are errors from day one. Retrofitting that decision later never happens, because by then there are four hundred warnings and no appetite.

---

## Nullable reference types

- `Nullable` is `enable` in every project. `#nullable disable` is not permitted; suppressing a specific warning with a written reason is.
- `netstandard2.0` and `net462` do not ship the nullable attributes. The repo carries a small internal `NullableAttributes.cs` polyfill so plugin and domain code annotate identically to .NET 8 code.
- The null-forgiving operator `!` requires a comment stating why null is impossible. If you cannot state it, it is possible.
- Public domain entry points validate arguments and throw `ArgumentNullException`; the type system does not cross the Dataverse boundary, where everything arrives as `object`.
- Prefer making null unrepresentable: an empty collection over `null`, a `Result` type over a nullable return, `LocalizedText.Empty` over `null`.

---

## Immutability and domain modelling

- Domain types are immutable. Construct valid or do not construct.
- Validate in the constructor and throw; a `LocalizedText` missing French should not exist in memory, let alone in a database.
- Money is `decimal`. Never `double`, never `float`, anywhere, for any reason.
- Rounding is explicit: `Math.Round(value, 2, MidpointRounding.AwayFromZero)` or a named domain method. Never rely on a default.
- Dates that represent a business day are `DateOnly` (or a domain `FiscalDate` on netstandard2.0); timestamps are `DateTimeOffset` in UTC.
- Fiscal-year logic goes through the shared fiscal calendar type. `DateTime.Year` is wrong for nine months of every year.

---

## Async

| Context | Rule |
|---|---|
| `GrantFlow.Domain` | No async at all. The domain does no I/O — that is the whole point |
| `GrantFlow.Plugins` | **No async.** The sandbox executes synchronously; `.Result` risks deadlock and burns the execution budget. If you need I/O, publish a message and let a Function do it |
| `GrantFlow.Integrations` | Async all the way down |

Function rules:

- `CancellationToken` on every entry point, passed to every awaited call.
- No `async void` — ever, except a genuine event handler, of which there are none here.
- No `.Result`, `.Wait()`, `.GetAwaiter().GetResult()`.
- `ValueTask` only when a benchmark justified it.
- Parallelism is bounded — `Task.WhenAll` over an unbounded collection is an outage waiting for a busy day.
- `ConfigureAwait` is not required in the isolated worker (no synchronisation context); CA2007 is disabled deliberately, and that decision is recorded below rather than argued in each PR.

---

## Exception handling

| Layer | Catch | Throw | Log |
|---|---|---|---|
| Domain | Never catch to hide a bug | `ArgumentException` for programmer error; return a `Result`/outcome for business rejection | Nothing — the domain has no logger |
| Plugin | Catch only to add context, then rethrow | `InvalidPluginExecutionException` **only** for messages a user should read, in their language | `ITracingService`, with correlation ID |
| Function | Catch at the boundary | Never leak an internal exception to a caller; return a sanitised problem response | `ILogger`, structured, with correlation ID |

Rules that matter in practice:

- A business rejection is not an exception in the domain. `EligibilityOutcome` carries findings; the plugin decides whether to throw.
- `InvalidPluginExecutionException` message text is user-visible. No stack traces, no record IDs, no internal names.
- Never `catch (Exception) { }`. CA1031 is set to error; a deliberate catch-all at a boundary needs a suppression with a reason.
- Never catch to log-and-continue in a pre-operation plugin: continuing means writing data the rule rejected.

---

## Dependency injection

Plugins cannot use a container — the sandbox constructs them. They use constructor composition instead, with a parameterless production constructor and an internal test constructor:

```csharp
public sealed class ValidateApplicationEligibility : PluginBase
{
    private readonly IEligibilityRuleEngine _rules;

    public ValidateApplicationEligibility() : this(new EligibilityRuleEngine()) { }

    internal ValidateApplicationEligibility(IEligibilityRuleEngine rules) => _rules = rules;
}
```

Functions use the isolated worker container:

```csharp
var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices(services =>
    {
        services.AddSingleton<IClock, SystemClock>();
        services.AddHttpClient<IOrcidClient, OrcidClient>()
                .AddStandardResilienceHandler();
        services.AddApplicationInsightsTelemetryWorkerService();
    })
    .Build();
```

- Register interfaces, not concretions, for anything a test needs to control — clock, HTTP, message publishing.
- Service lifetimes are deliberate: singleton for stateless clients, scoped for per-invocation context. A singleton holding request state is a cross-tenant data bug.
- No service locator, no static `Container.Resolve`.

---

## Logging and correlation

- One correlation ID per business operation, created at the first entry point and propagated: plugin → Service Bus message property → Function → downstream call header (`x-grantflow-correlation-id`).
- In plugins, `context.CorrelationId` from the execution context is the seed; do not invent a second one.
- Structured logging only. `_logger.LogInformation("Schedule generated for {AwardId} with {InstalmentCount} instalments", awardId, count)` — never string interpolation into the template, which destroys the ability to aggregate.
- **Log identifiers, never content.** No applicant names, no reviewer names, no CV text, no institution-identifying free text, no scores. Telemetry has a wider access boundary than Dataverse; Protected B content must not cross it.
- Log levels: `Error` = a human must act; `Warning` = degraded but handled; `Information` = business milestones only; `Debug` = off in shared environments.
- Every log line that is worth writing is worth being queryable. If it cannot be found by the [runbook queries](incident-runbook.md#application-insights-queries), it is decoration.

---

## Forbidden patterns

| Pattern | Why it is banned | Instead |
|---|---|---|
| `RetrieveMultiple` / `Retrieve` inside a loop | N+1 against Dataverse; passes UAT, dies on deadline day | One query with a link-entity or `In` filter |
| Business logic in a plugin | Only testable by deploying and clicking | Domain project ([ADR-0002](../adr/0002-thin-plugins-pure-domain.md)) |
| Hardcoded GUIDs | Works in exactly one environment | Environment variables, connection references, lookup by alternate key |
| `new ColumnSet(true)` | Throughput cost, and drags Protected B columns into memory | Explicit column list |
| Mutable `static` / `[ThreadStatic]` in a plugin | The sandbox reuses instances across threads and users; state leaks between them | Local variables; pass state explicitly |
| Synchronous HTTP in a plugin | Sandbox execution limit; a slow endpoint becomes a write timeout for every user | Publish to Service Bus, handle in a Function |
| `ExecuteMultiple` without inspecting `Responses` | Fails item by item, silently | Inspect every fault; batch in bounded chunks; honour throttling |
| `ExecuteMultiple` for one or two records | Overhead with no benefit, and hides the failure | Call the request directly |
| `DateTime.Now` / `DateTime.UtcNow` | Untestable, and server time zone is not user time zone | Injected `IClock` |
| `catch (Exception) { }` | Converts a defect into wrong data | Catch specific, or let it propagate |
| `Thread.Sleep`, `Task.Run`, `.Result` in a plugin | No reliable thread pool or context in the sandbox | Do not do I/O in a plugin |
| `double` for money | Cannot represent a cent; schedules stop summing to the award | `decimal` |
| String literals shown to a user | A literal is a string that will never be translated | Resources / `LocalizedText` |
| `#region` | Hides length instead of fixing it | Smaller types |

---

## Analyzer configuration

Banned APIs are enforced by `Microsoft.CodeAnalysis.BannedApiAnalyzers` — `BannedSymbols.txt`:

```
M:System.DateTime.get_Now;Use IClock.UtcNow so tests can control time
M:System.DateTime.get_UtcNow;Use IClock.UtcNow so tests can control time
M:System.Threading.Thread.Sleep(System.Int32);Never block a sandbox worker
T:System.Text.Json.JsonSerializer;Use the configured serializer with our options
```

`.editorconfig` — the rules the team argues about, settled once:

```ini
[*.cs]
dotnet_diagnostic.CA1031.severity = error   # do not catch general exception types
dotnet_diagnostic.CA1062.severity = error   # validate arguments of public methods
dotnet_diagnostic.CA2007.severity = none    # ConfigureAwait: no sync context in isolated worker
dotnet_diagnostic.CA1848.severity = warning # prefer LoggerMessage delegates on hot paths
dotnet_diagnostic.CA1707.severity = none    # underscores in test names are the convention
dotnet_diagnostic.RS0030.severity = error   # banned API used

csharp_style_namespace_declarations = file_scoped:error
csharp_prefer_braces = true:error
dotnet_style_readonly_field = true:error
csharp_style_var_when_type_is_apparent = true:suggestion
```

Plugin projects add `ILMerge`/`ILRepack` constraints: a plugin assembly is signed, self-contained, and takes no third-party dependency that is not merged. Assembly bloat is a deployment cost paid on every import.

---

## Formatting and tooling

| Tool | Role |
|---|---|
| `dotnet format` | Runs in the pipeline; formatting failures fail the build, so formatting never appears in review comments |
| `.editorconfig` | Single source of style truth; IDE settings are not shared, `.editorconfig` is |
| Analyzers | `Microsoft.CodeAnalysis.NetAnalyzers`, `BannedApiAnalyzers`, `Roslynator` |
| Test framework | xUnit. No mocking framework — the domain is pure and does not need one. If a test needs a mocking framework, the design is wrong |
| Coverage | Reported on `GrantFlow.Domain`; used as a signal, never as a target. Chasing a coverage number produces tests that assert nothing |
