<#
.SYNOPSIS
    Runs the same quality gates locally that the pull request pipeline runs, so
    a developer finds out before pushing rather than after.

.DESCRIPTION
    Every gate enforced in build/azure-pipelines/pr-validation.yml is reachable
    from this one script. That is deliberate: a gate that only exists in YAML
    teaches the team that the pipeline is an obstacle rather than a tool, and
    the feedback arrives at the most expensive possible moment - after the push,
    in front of the reviewer.

    The pipeline calls this script for the coverage gate specifically, so the
    threshold is defined once and applied identically in both places.

    Gates:

      Format          dotnet format --verify-no-changes against the .editorconfig
      Build           dotnet build with warnings as errors
      Test            all unit test projects, collecting coverage
      Coverage        line coverage at or above the threshold
      Pcf             npm ci, lint, typecheck, test for the PCF control
      French          every user-facing string has a French value
      SolutionChecker pack the solution and run Power Platform Solution Checker

    SolutionChecker needs a Dataverse environment and an authenticated pac
    profile. It is skipped with a clear message when -EnvironmentUrl is absent,
    rather than failing, so the script stays useful offline.

.PARAMETER Task
    Which gates to run. 'All' runs everything. Multiple values are allowed and
    run in dependency order regardless of the order supplied.

.PARAMETER Configuration
    Build configuration. Release by default, matching the pipeline - Debug can
    pass gates that Release fails.

.PARAMETER CoverageThreshold
    Minimum line coverage percentage. 80 by default. This is the number the
    pipeline enforces; changing it here without changing the pipeline variable
    will produce a green local run and a red build.

.PARAMETER CoverageReportPath
    Cobertura file, or a directory containing Cobertura files to aggregate. When
    omitted, the Test gate's own output is used.

.PARAMETER SolutionFile
    The .NET solution to build and test. Defaults to GrantFlow.sln at the root.

.PARAMETER SolutionSourcePath
    Unpacked Dataverse solution source. Defaults to src/solutions/GrantFlow.Core.

.PARAMETER EnvironmentUrl
    Dataverse environment used by Solution Checker for the analysis call.

.PARAMETER RepositoryRoot
    Repository root. Defaults to two levels above this script.

.EXAMPLE
    ./build/scripts/Invoke-QualityGate.ps1

    Everything the PR pipeline will run, except Solution Checker. Run this
    before pushing.

.EXAMPLE
    ./build/scripts/Invoke-QualityGate.ps1 -Task Format, Build, Test

    The fast inner loop while working on domain logic.

.EXAMPLE
    ./build/scripts/Invoke-QualityGate.ps1 -Task Coverage -CoverageThreshold 80 -CoverageReportPath ./artifacts/coverage/Cobertura.xml

    How the pipeline invokes the coverage gate against a merged report.

.EXAMPLE
    ./build/scripts/Invoke-QualityGate.ps1 -Task SolutionChecker -EnvironmentUrl 'https://grantflow-dev.crm3.dynamics.com'

    Run Solution Checker before pushing a solution change, so a High-severity
    finding is not discovered by the PR build.

.NOTES
    Written for Windows PowerShell 5.1 and PowerShell 7+.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [ValidateSet('All', 'Format', 'Build', 'Test', 'Coverage', 'Pcf', 'French', 'SolutionChecker')]
    [string[]]$Task = @('All'),

    [Parameter(Mandatory = $false)]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [Parameter(Mandatory = $false)]
    [ValidateRange(0, 100)]
    [int]$CoverageThreshold = 80,

    [Parameter(Mandatory = $false)]
    [string]$CoverageReportPath,

    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$SolutionFile = 'GrantFlow.sln',

    [Parameter(Mandatory = $false)]
    [string]$SolutionSourcePath,

    [Parameter(Mandatory = $false)]
    [ValidatePattern('^https://[A-Za-z0-9\-]+\.(crm\d*)\.dynamics\.com/?$')]
    [string]$EnvironmentUrl,

    [Parameter(Mandatory = $false)]
    [string]$RepositoryRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

$script:Results = New-Object System.Collections.Generic.List[psobject]

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

function Invoke-Gate {
    <#
        Runs one gate, records the outcome, and keeps going. Stopping at the
        first failure means three pushes to find three problems; running all of
        them means one.
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][scriptblock]$Action
    )

    Write-Host ''
    Write-Host ("---- {0} " -f $Name).PadRight(78, '-') -ForegroundColor Cyan
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

    try {
        $detail = & $Action
        $stopwatch.Stop()

        $detailText = ''
        if ($null -ne $detail) { $detailText = [string]($detail | Select-Object -Last 1) }

        $script:Results.Add([pscustomobject]@{
                Gate    = $Name
                Status  = 'PASS'
                Seconds = [math]::Round($stopwatch.Elapsed.TotalSeconds, 1)
                Detail  = $detailText
            })
        Write-Host "$Name : PASS" -ForegroundColor Green
    }
    catch {
        $stopwatch.Stop()
        $message = $_.Exception.Message
        $script:Results.Add([pscustomobject]@{
                Gate    = $Name
                Status  = 'FAIL'
                Seconds = [math]::Round($stopwatch.Elapsed.TotalSeconds, 1)
                Detail  = $message
            })
        Write-Host "$Name : FAIL - $message" -ForegroundColor Red
    }
}

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$Executable,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$Activity,
        [Parameter(Mandatory = $false)][string]$WorkingDirectory
    )

    $previousLocation = $null
    if (-not [string]::IsNullOrWhiteSpace($WorkingDirectory)) {
        $previousLocation = (Get-Location).Path
        Set-Location -LiteralPath $WorkingDirectory
    }

    try {
        Write-Verbose "$Executable $($Arguments -join ' ')"
        # Out-Host, not plain invocation: the caller captures this scriptblock's
        # output, and swallowing compiler and test output would leave a developer
        # staring at "Build : FAIL" with nothing to act on.
        & $Executable @Arguments | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw "$Activity failed ('$Executable $($Arguments -join ' ')' exited with code $LASTEXITCODE)."
        }
    }
    finally {
        if ($null -ne $previousLocation) { Set-Location -LiteralPath $previousLocation }
    }
}

function Assert-Command {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string]$InstallHint
    )

    if (-not (Get-Command -Name $Name -CommandType Application -ErrorAction SilentlyContinue)) {
        throw "'$Name' was not found on PATH. $InstallHint"
    }
}

function Get-CoverageSummary {
    <#
        Reads one Cobertura file, or aggregates every Cobertura file in a
        directory. Aggregation sums the raw counters rather than averaging the
        rates - averaging a 100%-covered 3-line project against a 40%-covered
        3,000-line project produces a number that means nothing.
    #>
    param([Parameter(Mandatory = $true)][string]$Path)

    $files = @()
    if (Test-Path -LiteralPath $Path -PathType Container) {
        $files = @(Get-ChildItem -LiteralPath $Path -Recurse -File -Filter '*.xml' -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '(?i)cobertura' })
    }
    elseif (Test-Path -LiteralPath $Path -PathType Leaf) {
        $files = @(Get-Item -LiteralPath $Path)
    }

    if ($files.Count -eq 0) {
        throw "No Cobertura coverage report found at '$Path'. Run the Test gate first, or point -CoverageReportPath at the merged report."
    }

    $linesCovered = 0
    $linesValid = 0
    $branchesCovered = 0
    $branchesValid = 0

    foreach ($file in $files) {
        [xml]$document = Get-Content -LiteralPath $file.FullName -Raw
        $root = $document.SelectSingleNode('/coverage')
        if ($null -eq $root) {
            Write-Verbose "Skipping '$($file.FullName)' - not a Cobertura report."
            continue
        }

        $linesCovered += [int]([double]$root.GetAttribute('lines-covered'))
        $linesValid += [int]([double]$root.GetAttribute('lines-valid'))
        $branchesCovered += [int]([double]$root.GetAttribute('branches-covered'))
        $branchesValid += [int]([double]$root.GetAttribute('branches-valid'))
    }

    if ($linesValid -eq 0) {
        throw "Coverage reports at '$Path' record zero coverable lines. The test run almost certainly did not instrument anything."
    }

    $branchPercent = 0
    if ($branchesValid -gt 0) {
        $branchPercent = [math]::Round(100.0 * $branchesCovered / $branchesValid, 2)
    }

    return [pscustomobject]@{
        Files           = $files.Count
        LinesCovered    = $linesCovered
        LinesValid      = $linesValid
        LinePercent     = [math]::Round(100.0 * $linesCovered / $linesValid, 2)
        BranchesCovered = $branchesCovered
        BranchesValid   = $branchesValid
        BranchPercent   = $branchPercent
    }
}

function Get-CheckerHighSeverityCount {
    <#
        Power Apps Checker writes SARIF. Anything Critical or High is the class
        of defect that surfaces in production as an outage, so those are counted
        separately from the advisory findings.
    #>
    param([Parameter(Mandatory = $true)][string]$OutputDirectory)

    $sarifFiles = @(Get-ChildItem -LiteralPath $OutputDirectory -Recurse -File -Include '*.sarif', '*.json' -ErrorAction SilentlyContinue)
    if ($sarifFiles.Count -eq 0) {
        throw "Solution Checker produced no results file in '$OutputDirectory'. Review the CLI output above."
    }

    $high = 0
    $total = 0

    foreach ($file in $sarifFiles) {
        try {
            $sarif = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json -ErrorAction Stop
        }
        catch { continue }

        if ($null -eq $sarif.PSObject.Properties['runs']) { continue }

        foreach ($run in @($sarif.runs)) {
            if ($null -eq $run.PSObject.Properties['results']) { continue }
            foreach ($result in @($run.results)) {
                $total++
                $severity = $null
                if ($null -ne $result.PSObject.Properties['properties'] -and
                    $null -ne $result.properties -and
                    $null -ne $result.properties.PSObject.Properties['severity']) {
                    $severity = [string]$result.properties.severity
                }
                elseif ($null -ne $result.PSObject.Properties['level']) {
                    # SARIF 'error' maps to High in the Checker's own mapping.
                    if ([string]$result.level -eq 'error') { $severity = 'High' }
                }

                if ($severity -in @('High', 'Critical')) { $high++ }
            }
        }
    }

    return [pscustomobject]@{ High = $high; Total = $total }
}

# ---------------------------------------------------------------------------
# Setup
# ---------------------------------------------------------------------------

if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) {
    $RepositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..' | Join-Path -ChildPath '..')).Path
}
$RepositoryRoot = (Resolve-Path -LiteralPath $RepositoryRoot).Path

if ([string]::IsNullOrWhiteSpace($SolutionSourcePath)) {
    $SolutionSourcePath = Join-Path $RepositoryRoot 'src/solutions/GrantFlow.Core'
}

$solutionFullPath = $SolutionFile
if (-not [System.IO.Path]::IsPathRooted($solutionFullPath)) {
    $solutionFullPath = Join-Path $RepositoryRoot $SolutionFile
}

$pcfPath = Join-Path $RepositoryRoot 'src/pcf/merit-score-matrix'
$artifactsPath = Join-Path $RepositoryRoot 'artifacts/quality-gate'
$testResultsPath = Join-Path $artifactsPath 'test-results'

$runAll = $Task -contains 'All'
function Test-ShouldRun { param([string]$Name) return ($runAll -or ($Task -contains $Name)) }

Write-Host ''
Write-Host 'GrantFlow - local quality gate' -ForegroundColor Cyan
Write-Host "  Repository:    $RepositoryRoot"
Write-Host "  Configuration: $Configuration"
Write-Host "  Gates:         $($Task -join ', ')"

# ---------------------------------------------------------------------------
# Gates, in dependency order
# ---------------------------------------------------------------------------

if (Test-ShouldRun 'Format') {
    Invoke-Gate -Name 'Format' -Action {
        Assert-Command -Name 'dotnet' -InstallHint 'Install the .NET 8 SDK from https://dotnet.microsoft.com/download.'
        Invoke-Native -Executable 'dotnet' -Activity 'Style check' -Arguments @(
            'format', $solutionFullPath, '--verify-no-changes', '--severity', 'warn'
        )
        return 'Matches .editorconfig'
    }
}

if (Test-ShouldRun 'Build') {
    Invoke-Gate -Name 'Build' -Action {
        Assert-Command -Name 'dotnet' -InstallHint 'Install the .NET 8 SDK.'
        Invoke-Native -Executable 'dotnet' -Activity 'Build' -Arguments @(
            'build', $solutionFullPath, '--configuration', $Configuration, '-warnaserror'
        )
        return "Built $Configuration with warnings as errors"
    }
}

if (Test-ShouldRun 'Test') {
    Invoke-Gate -Name 'Test' -Action {
        Assert-Command -Name 'dotnet' -InstallHint 'Install the .NET 8 SDK.'

        if (Test-Path -LiteralPath $testResultsPath) {
            # Stale coverage from a previous run would be aggregated into this
            # one and quietly inflate the number.
            Remove-Item -LiteralPath $testResultsPath -Recurse -Force
        }
        New-Item -ItemType Directory -Path $testResultsPath -Force | Out-Null

        Invoke-Native -Executable 'dotnet' -Activity 'Unit tests' -Arguments @(
            'test', $solutionFullPath,
            '--configuration', $Configuration,
            '--logger', 'trx',
            '--collect:XPlat Code Coverage',
            '--results-directory', $testResultsPath
        )
        return "Results in $testResultsPath"
    }
}

if (Test-ShouldRun 'Coverage') {
    Invoke-Gate -Name 'Coverage' -Action {
        $path = $CoverageReportPath
        if ([string]::IsNullOrWhiteSpace($path)) { $path = $testResultsPath }

        $summary = Get-CoverageSummary -Path $path
        $message = "line $($summary.LinePercent)% ($($summary.LinesCovered)/$($summary.LinesValid)), branch $($summary.BranchPercent)%, from $($summary.Files) report(s)"
        Write-Host $message

        if ($summary.LinePercent -lt $CoverageThreshold) {
            throw "Line coverage $($summary.LinePercent)% is below the $CoverageThreshold% threshold. $message"
        }

        return $message
    }
}

if (Test-ShouldRun 'Pcf') {
    Invoke-Gate -Name 'Pcf' -Action {
        if (-not (Test-Path -LiteralPath $pcfPath)) {
            throw "PCF project not found at '$pcfPath'."
        }
        Assert-Command -Name 'npm' -InstallHint 'Install Node.js 20 LTS from https://nodejs.org.'

        Invoke-Native -Executable 'npm' -Activity 'npm ci' -Arguments @('ci') -WorkingDirectory $pcfPath
        Invoke-Native -Executable 'npm' -Activity 'ESLint' -Arguments @('run', 'lint') -WorkingDirectory $pcfPath
        Invoke-Native -Executable 'npm' -Activity 'TypeScript typecheck' -Arguments @('run', 'typecheck') -WorkingDirectory $pcfPath
        Invoke-Native -Executable 'npm' -Activity 'Jest tests' -Arguments @('test') -WorkingDirectory $pcfPath

        return 'lint, typecheck and tests clean'
    }
}

if (Test-ShouldRun 'French') {
    Invoke-Gate -Name 'French' -Action {
        $scriptPath = Join-Path $PSScriptRoot 'Test-FrenchCompleteness.ps1'
        if (-not (Test-Path -LiteralPath $scriptPath)) {
            throw "Test-FrenchCompleteness.ps1 not found next to this script at '$scriptPath'."
        }

        & $scriptPath -RepositoryRoot $RepositoryRoot | Out-Host
        if ($LASTEXITCODE -ne 0) {
            throw "User-facing strings are missing French values. See the listing above."
        }

        return 'Every user-facing string is bilingual'
    }
}

if (Test-ShouldRun 'SolutionChecker') {
    Invoke-Gate -Name 'SolutionChecker' -Action {
        if ([string]::IsNullOrWhiteSpace($EnvironmentUrl)) {
            # Not a failure. Solution Checker calls a tenant-hosted analysis
            # service; a developer working offline should still get every other
            # gate rather than a red run they cannot act on.
            Write-Warning 'Skipped: -EnvironmentUrl was not supplied, and Solution Checker requires a Dataverse environment to call the analysis service.'
            return 'Skipped (no -EnvironmentUrl)'
        }

        Assert-Command -Name 'pac' -InstallHint 'dotnet tool install --global Microsoft.PowerApps.CLI.Tool'

        if (-not (Test-Path -LiteralPath $SolutionSourcePath)) {
            throw "Solution source not found at '$SolutionSourcePath'."
        }

        $checkerPath = Join-Path $artifactsPath 'solution-checker'
        if (Test-Path -LiteralPath $checkerPath) { Remove-Item -LiteralPath $checkerPath -Recurse -Force }
        New-Item -ItemType Directory -Path $checkerPath -Force | Out-Null

        $zipPath = Join-Path $checkerPath 'GrantFlow.Core.zip'

        Invoke-Native -Executable 'pac' -Activity 'Packing the solution' -Arguments @(
            'solution', 'pack',
            '--zipfile', $zipPath,
            '--folder', $SolutionSourcePath,
            '--packagetype', 'Unmanaged',
            '--processCanvasApps'
        )

        Invoke-Native -Executable 'pac' -Activity 'Solution Checker' -Arguments @(
            'solution', 'check',
            '--path', $zipPath,
            '--environment', $EnvironmentUrl,
            '--outputDirectory', $checkerPath,
            '--geo', 'canada',
            '--saveResults'
        )

        $counts = Get-CheckerHighSeverityCount -OutputDirectory $checkerPath
        $message = "$($counts.High) High/Critical of $($counts.Total) finding(s); results in $checkerPath"

        if ($counts.High -gt 0) {
            throw "Solution Checker found $($counts.High) High or Critical issue(s). The PR build fails on any. $message"
        }

        return $message
    }
}

# ---------------------------------------------------------------------------
# Summary
# ---------------------------------------------------------------------------

Write-Host ''
Write-Host ''.PadRight(80, '-')
$script:Results | Format-Table -AutoSize -Property Gate, Status, Seconds, Detail | Out-String -Width 200 | Write-Host

$failed = @($script:Results | Where-Object { $_.Status -eq 'FAIL' })

if ($failed.Count -gt 0) {
    Write-Host "$($failed.Count) gate(s) failed. The pull request build will fail for the same reasons." -ForegroundColor Red
    exit 1
}

if ($script:Results.Count -eq 0) {
    Write-Warning "No gates ran. Check the -Task values supplied: $($Task -join ', ')."
    exit 1
}

Write-Host "All $($script:Results.Count) gate(s) passed. Safe to push." -ForegroundColor Green
exit 0
