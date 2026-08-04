# Build, release and environment strategy

**Three pipelines, four scripts, four environments. Build once on merge to main, promote the same artifact downstream, and let nothing through a gate that a human would have to catch in review.**

Azure DevOps is the delivery pipeline of record. GitHub Actions mirrors the tenant-independent gates so the public repository builds green without a Dataverse environment. Where the two differ, Azure DevOps is authoritative and this document says so.

---

## Pipelines

| File | Trigger | What it gates | Fails when |
|---|---|---|---|
| [`azure-pipelines/pr-validation.yml`](azure-pipelines/pr-validation.yml) | PR into `main` | Build, unit tests, coverage, style, PCF lint/typecheck/test, solution pack, Solution Checker, accessibility smoke, French completeness | Any test fails · line coverage under 80% · `dotnet format` finds a deviation · any **High** Solution Checker finding · any serious/critical axe violation · any user-facing string with no French value |
| [`azure-pipelines/ci-build.yml`](azure-pipelines/ci-build.yml) | Merge to `main`; weekday 06:00 UTC schedule | Version stamping, build, test, pack managed **and** unmanaged, publish artifacts, release manifest, stamp Dev solution version, nightly Dev drift check | Any PR gate regresses on the merge commit · the Dev environment holds customisations that are not committed |
| [`azure-pipelines/cd-release.yml`](azure-pipelines/cd-release.yml) | Completion of `GrantFlow-CI` on `main`; manual for rollback | Deployment settings validation, solution import, function deployment, post-deployment smoke tests | A connection reference or environment variable is unset · the installed solution version does not match the release · a health endpoint is unhealthy · the portal is unreachable |
| [`azure-pipelines/templates/dotnet-build.yml`](azure-pipelines/templates/dotnet-build.yml) | Consumed by PR + CI | Restore, style, build, test, coverage, optional artifact publish | Consumed as a steps template; parameterised on version, format check, coverage threshold, artifact publishing |
| [`azure-pipelines/templates/solution-package.yml`](azure-pipelines/templates/solution-package.yml) | Consumed by PR + CI | Version stamp into `Solution.xml`, pack, Solution Checker, artifact publish | Consumed as a steps template; parameterised on `Unmanaged` / `Managed` / `Both` and checker severity |
| [`../.github/workflows/build.yml`](../.github/workflows/build.yml) | PR into `main`, push to `main` | Same gates minus the tenant-dependent ones; adds a Linux portability matrix | Same as PR validation. Solution Checker runs for visibility only and is skipped on forks (no secrets) |
| [`../.github/workflows/codeql.yml`](../.github/workflows/codeql.yml) | PR, push to `main`, weekly Monday 09:00 UTC | CodeQL `csharp` (manual build, Windows) and `javascript-typescript` | Findings land in the Security tab; triaged weekly rather than blocking a release |

### Why the templates exist

PR validation and CI must compile and test identically. When they drift, "it passed the PR build" stops meaning anything and the team loses its only pre-merge signal. Two templates, four call sites, one definition each.

---

## Scripts

All four take `[CmdletBinding()]`, typed parameters, comment-based help (`Get-Help ./build/scripts/<name>.ps1 -Full`), `$ErrorActionPreference = 'Stop'`, and are ASCII-only so Windows PowerShell 5.1 parses them regardless of encoding detection.

| Script | Does | Run by | Fails when |
|---|---|---|---|
| [`scripts/Sync-Solution.ps1`](scripts/Sync-Solution.ps1) | Publishes customisations, exports unmanaged **and** managed, unpacks with `--allowDelete`, normalises for clean diffs | Developer, after changing anything in the Dev environment. `-NormaliseOnly` is reused by the CI drift check | `pac` is absent or unauthenticated · the export produces no zip · an unexpanded `.msapp` or `.zip` is left in solution source |
| [`scripts/New-DeploymentSettings.ps1`](scripts/New-DeploymentSettings.ps1) | Discovers connection references and environment variables from the solution zip, merges per-environment values, resolves `#{TOKEN}#` placeholders, validates | CD pipeline in `-Validate` mode before **every** import; developer in generate mode when a new connection is added | Any value unset · an unresolved placeholder remains · a secret-looking key holds a literal instead of a Key Vault reference |
| [`scripts/Test-FrenchCompleteness.ps1`](scripts/Test-FrenchCompleteness.ps1) | Scans `.resx` pairs, Dataverse localised labels (`languagecode` siblings) and portal content JSON for English-only strings | PR validation (both pipelines); developer before pushing | Any user-facing string has a missing or empty French value. French identical to English is reported as a warning, not a failure |
| [`scripts/Invoke-QualityGate.ps1`](scripts/Invoke-QualityGate.ps1) | Orchestrates Format, Build, Test, Coverage, Pcf, French and SolutionChecker locally; runs every gate before reporting, so one run surfaces every problem | Developer before pushing. The pipelines call it with `-Task Coverage` so the threshold is defined once | Any gate fails. Solution Checker is *skipped with a message* when `-EnvironmentUrl` is absent, so the script stays useful offline |

### The one number that lives in two places

The coverage threshold is `80`. It is a pipeline variable (`coverageThreshold`) and a script default (`-CoverageThreshold`). Both pipelines pass the variable explicitly into the script, so the pipeline value wins; the script default only applies to a local run. Changing one without the other produces a green local run and a red build.

---

## Environment strategy

| | Dev (authoring) | Dev (integration) | Test | Pre-prod | Prod |
|---|---|---|---|---|---|
| **Solution form** | Unmanaged | **Unmanaged** | Managed | Managed | Managed |
| **Who changes it** | Makers and developers, directly | `cd-release.yml` only | `cd-release.yml` only | `cd-release.yml` only | `cd-release.yml` only |
| **Approval to enter** | n/a | none — automatic | none — automatic | Development Manager **+** Product Owner | Release Manager **+** Business Owner, inside the change window |
| **Import mode** | n/a | update | update | stage-and-upgrade | stage-and-upgrade |
| **Azure Functions** | direct deploy | direct deploy | direct deploy | direct deploy | staging slot, then swap |
| **Data** | synthetic | synthetic | synthetic + UAT scenarios | production-shaped volumes, de-identified | real |
| **Backup before deploy** | no | no | no | no | yes — labelled `pre-release-<version>` |
| **Purpose** | authoring surface | merge point for everyone's unmanaged changes | QA, UAT, full authenticated portal accessibility scan | performance and upgrade rehearsal at production shape | the service |

**Approvals are configured on the Azure DevOps Environment object, not in YAML.** Pipelines → Environments → `GrantFlow-Prod` → Approvals and checks. YAML that declared its own approvals would be bypassable by editing YAML, which defeats the point of an approval.

### Why unmanaged only in Dev

Makers keep authoring in the Dev environments. A managed layer sitting on top of their unmanaged customisations produces the solution-layering conflicts that consume a sprint to unpick. Downstream environments have no makers, so managed is unambiguously correct there — and only managed can be cleanly upgraded, uninstalled, or reasoned about during an incident.

### What flows between environments

Nothing is ever rebuilt per environment. `ci-build.yml` produces one set of artifacts and `cd-release.yml` promotes those exact files:

| Artifact | Contents | Consumed by |
|---|---|---|
| `solutions` | `GrantFlow.Core.zip`, `GrantFlow.Core_managed.zip` | Dev integration (unmanaged), Test / Pre-prod / Prod (managed) |
| `functions` | `GrantFlow.Integrations.zip` | All four environments |
| `plugins` | Signed plugin assemblies | Traceability during incidents; registered via the solution |
| `pcf` | Production bundle of `merit-score-matrix` | Traceability; the shipping bundle travels inside the solution |
| `tooling` | `build/scripts`, `build/deployment-settings`, `tests/accessibility` | Every deployment stage — the scripts that ship with a version are the scripts that deploy and roll back that version |
| `release` | `release-manifest.json` with SHA-256 per artifact, commit, branch, build time | Incident review, change records |

---

## Branching and promotion

Trunk-based development. Feature branches live under two days; anything longer is a scoping failure, not a branching problem.

```mermaid
flowchart TB
    DEVENV["Dev environment<br/>makers author here<br/>UNMANAGED"]

    subgraph GIT["Git - trunk-based development"]
        direction LR
        FEAT["feature/GF-142-coi-rules<br/>short-lived, under 2 days"]
        HOTFIX["hotfix/GF-151-payment-rounding"]
        MAIN["main<br/>always releasable"]
        FEAT -->|"PR - pr-validation.yml<br/>build, tests, coverage, style,<br/>PCF, Solution Checker,<br/>accessibility, French"| MAIN
        HOTFIX -->|"PR - same gates,<br/>expedited review"| MAIN
    end

    DEVENV -->|"Sync-Solution.ps1<br/>publish, export both,<br/>unpack, normalise"| FEAT
    MAIN -.->|"nightly drift check:<br/>fails if Dev holds<br/>uncommitted customisations"| DEVENV

    MAIN ==>|"ci-build.yml<br/>version from build number,<br/>pack managed + unmanaged"| ART[("Immutable artifacts<br/>+ release manifest<br/>built once")]

    ART ==>|"cd-release.yml"| E1["Dev integration<br/>UNMANAGED import"]
    E1 ==>|"automatic"| E2["Test<br/>MANAGED import<br/>full portal axe scan"]
    E2 ==>|"approval:<br/>Development Manager<br/>+ Product Owner"| E3["Pre-prod<br/>MANAGED<br/>stage-and-upgrade rehearsal"]
    E3 ==>|"approval:<br/>Release Manager<br/>+ Business Owner<br/>+ change window"| E4["Prod<br/>MANAGED, backup first,<br/>Functions slot-swapped"]

    E4 -.->|"rollback: see below"| ROLL["Forward fix<br/>Slot swap<br/>Previous managed import<br/>Restore from backup"]
```

Rules the diagram encodes:

| Rule | Enforced by |
|---|---|
| No direct commits to `main` | Branch policy on `main` (Azure Repos) / ruleset (GitHub) |
| Nothing merges without every gate green | Build validation policy referencing `pr-validation.yml` |
| Unmanaged never leaves the Dev environments | `cd-release.yml` — only the Dev stage names the unmanaged zip |
| The Dev environment cannot drift from `main` unnoticed | Nightly `DevDrift` stage in `ci-build.yml` |
| A deployed binary is traceable to a commit | Version = build number; `release-manifest.json` carries commit and SHA-256 |

---

## Rollback

Honest position: **Dataverse managed solutions have no true rollback.** Importing an older managed version is an *update* — it reverts changed components but leaves components the newer version added, and cannot restore data a newer version transformed. The runbook considers the options in this order:

| # | Option | RTO | Data loss | Reverts | Authority |
|---|---|---|---|---|---|
| 1 | **Forward fix** — hotfix branch, PR, CI, deploy | ~1 build cycle | none | everything, correctly | Release Manager |
| 2 | **Function slot swap** — automatic on stage failure | under 2 min | none | Azure Functions only | Automatic |
| 3 | **Previous managed import** — from the rollback artifact captured before the failed import | 30–60 min | none | forms, views, plugin steps, flows. **Not** newly added tables or columns | Release Manager |
| 4 | **Environment restore from backup** `pre-release-<version>` | 1–4 h | everything since the backup | everything | Business Owner, in writing |

Option 4 loses in-flight applications submitted since the backup. Export the affected records before running it.

Manual rollback run: `cd-release.yml` with `rollback = true`, `rollbackToVersion = <four-part version>`, `rollbackSourceRunId = <the cd-release run that deployed it>`. That run's Prod stage captured the then-live managed solution as a pipeline artifact; rebuilding the old version from source is **not** equivalent, because the environment may carry a hotfix that never reached `main`.

---

## Placeholders in this reference implementation

Every credential-bearing name below is a placeholder. Nothing here resolves against a real tenant.

| Placeholder | Kind | Used by |
|---|---|---|
| `GrantFlow-Dev-ServiceConnection`, `-Test-`, `-PreProd-`, `-Prod-` | Power Platform SPN service connection | All Power Platform tasks |
| `GrantFlow-Azure-Dev`, `-Test`, `-PreProd`, `-Prod` | ARM service connection | `AzureFunctionApp@2`, `AzureCLI@2`, slot swap |
| `$(DevEnvironmentUrl)`, `$(TestEnvironmentUrl)`, `$(PreProdEnvironmentUrl)`, `$(ProdEnvironmentUrl)` | Variable group value | Environment URLs |
| `$(FunctionAppName)`, `$(FunctionAppResourceGroup)`, `$(FunctionAppBaseUrl)`, `$(FunctionAppStagingBaseUrl)`, `$(PortalBaseUrl)` | Variable group value | Deployment and smoke tests |
| `GrantFlow-Common`, `GrantFlow-Dev`, `GrantFlow-Test`, `GrantFlow-PreProd`, `GrantFlow-Prod` | Variable groups | Scoped per stage |
| `GrantFlow.Plugins.snk` | Secure file | Plugin strong-name signing in `ci-build.yml` |
| `PP_DEV_ENVIRONMENT_URL`, `PP_APP_ID`, `PP_CLIENT_SECRET`, `PP_TENANT_ID` | GitHub repository secrets | Solution Checker on the mirror |
| `GrantFlow-CI` | Pipeline resource name | `cd-release.yml` artifact source |

---

## Paths the pipelines expect

| Path | Why |
|---|---|
| `GrantFlow.sln` | Single build and test entry point for both pipelines |
| `src/solutions/GrantFlow.Core/Other/Solution.xml` | Unpacked solution manifest — version stamping and root component sorting target it |
| `build/deployment-settings/{dev,test,preprod,prod}.settings.json` | Validated before every import; committed |
| `build/deployment-settings/values/<env>.values.json` | Per-environment values merged at generation, with `#{TOKEN}#` placeholders for anything that belongs in a variable group |
| `tests/accessibility/` | Playwright + `@axe-core/playwright` suite. `AXE_TARGET=harness` in PR validation, `AXE_TARGET=portal` post-deployment |
| `src/pcf/merit-score-matrix/package.json` | Must expose `lint`, `typecheck`, `test`, `build` scripts |

---

## Known limits

Stated rather than hidden — this is a reference implementation, not a running service.

| Limit | Consequence |
|---|---|
| The GitHub Actions Solution Checker step exposes fewer failure knobs than `PowerPlatformChecker@2` | Azure DevOps is the enforcing gate for High-severity findings; the Actions job is visibility only |
| PR accessibility scanning covers the PCF harness and statically rendered templates | The authenticated end-to-end portal journey is only scanned post-deployment in the Test stage |
| Solution Checker requires a tenant | `Invoke-QualityGate.ps1` skips it locally rather than failing, so an offline developer still gets six of seven gates |
| Deployment settings validation checks completeness and secret hygiene, not correctness | A syntactically valid connection id pointing at the wrong connection still imports. The Test-stage version smoke test is the compensating control |
| Coverage is measured on line coverage | Branch coverage is reported but not gated. Gating both without first baselining produces threshold theatre |
