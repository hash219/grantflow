<#
.SYNOPSIS
    Exports the GrantFlow solution from a Dataverse environment and unpacks it
    into source control, normalised so that diffs show real changes only.

.DESCRIPTION
    This is the bridge between "a maker changed something in Dev" and "the
    change is in Git and can be reviewed". It:

      1. Publishes customisations, because unpublished changes are invisible to
         an export and produce a silently incomplete commit.
      2. Exports both the unmanaged and the managed solution. Both are needed:
         SolutionPackager cannot synthesise a managed solution from unmanaged
         source, so if the managed half is never unpacked the CI build can never
         produce the artifact that ships downstream.
      3. Unpacks over src/solutions/GrantFlow.Core with --allowDelete, so
         components deleted in the environment are deleted in source too.
      4. Normalises the result. Dataverse exports carry churn that has nothing
         to do with the change being made - a version number that increments on
         every export, root components emitted in non-deterministic order, and
         inconsistent line endings. Left alone, that churn produces 400-line
         diffs for a one-field change and code review stops happening.

    Run this, review the diff, then commit on a short-lived feature branch.
    The nightly drift check in ci-build.yml runs the same normalisation and
    fails the build if what is in Dev is not what is in Git.

.PARAMETER EnvironmentUrl
    URL of the Dataverse environment to export from. Only ever a development
    environment - exporting from Test or Prod would capture whatever was
    hand-edited there and legitimise it.

.PARAMETER SolutionName
    Unique name of the solution to export. Defaults to GrantFlow.Core.

.PARAMETER SolutionSourcePath
    Folder the solution is unpacked into. Defaults to
    src/solutions/GrantFlow.Core relative to the repository root.

.PARAMETER WorkingPath
    Scratch folder for the exported .zip files. Defaults to a temporary folder
    that is removed on completion unless -KeepArtifacts is supplied.

.PARAMETER PlaceholderVersion
    Four-part version parked in Other/Solution.xml after unpacking. The real
    version is stamped by the CI build; keeping a constant here stops every
    export from producing a version-only diff and stops two feature branches
    from conflicting purely because both were exported.

.PARAMETER SkipPublish
    Skip publishing customisations before export. Only safe when you have just
    published manually; otherwise the export will silently omit your changes.

.PARAMETER KeepArtifacts
    Keep the exported .zip files after unpacking, for inspection.

.PARAMETER NormaliseOnly
    Apply the normalisation rules to solution source that has already been
    unpacked, without contacting an environment. Used by the drift check in
    ci-build.yml so that pipeline and developer normalise identically.

.EXAMPLE
    ./build/scripts/Sync-Solution.ps1 -EnvironmentUrl 'https://grantflow-dev.crm3.dynamics.com'

    Publishes, exports both solution types, unpacks over source and normalises.

.EXAMPLE
    ./build/scripts/Sync-Solution.ps1 -EnvironmentUrl 'https://grantflow-dev.crm3.dynamics.com' -KeepArtifacts -Verbose

    Same, keeping the exported zips and reporting every normalisation applied.

.EXAMPLE
    ./build/scripts/Sync-Solution.ps1 -NormaliseOnly

    Re-applies normalisation to the committed solution source. Useful after a
    manual unpack or a merge that reintroduced export churn.

.NOTES
    Requires the Power Platform CLI (pac) and an authenticated profile.
        dotnet tool install --global Microsoft.PowerApps.CLI.Tool
        pac auth create --environment https://grantflow-dev.crm3.dynamics.com
    Written for Windows PowerShell 5.1 and PowerShell 7+.
#>
[CmdletBinding(SupportsShouldProcess = $true, DefaultParameterSetName = 'Export')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Export')]
    [ValidateNotNullOrEmpty()]
    [ValidatePattern('^https://[A-Za-z0-9\-]+\.(crm\d*)\.dynamics\.com/?$')]
    [string]$EnvironmentUrl,

    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$SolutionName = 'GrantFlow.Core',

    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$SolutionSourcePath,

    [Parameter(Mandatory = $false, ParameterSetName = 'Export')]
    [string]$WorkingPath,

    [Parameter(Mandatory = $false)]
    [ValidatePattern('^\d+\.\d+\.\d+\.\d+$')]
    [string]$PlaceholderVersion = '1.0.0.0',

    [Parameter(Mandatory = $false, ParameterSetName = 'Export')]
    [switch]$SkipPublish,

    [Parameter(Mandatory = $false, ParameterSetName = 'Export')]
    [switch]$KeepArtifacts,

    [Parameter(Mandatory = $true, ParameterSetName = 'Normalise')]
    [switch]$NormaliseOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

function Get-RepositoryRoot {
    # Script lives at <root>/build/scripts, so the root is two levels up.
    return (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..' | Join-Path -ChildPath '..')).Path
}

function Assert-PacCli {
    $pac = Get-Command -Name 'pac' -CommandType Application -ErrorAction SilentlyContinue
    if (-not $pac) {
        throw @'
Power Platform CLI ('pac') was not found on PATH.

Install it and authenticate, then run this script again:
    dotnet tool install --global Microsoft.PowerApps.CLI.Tool
    pac auth create --environment https://grantflow-dev.crm3.dynamics.com
'@
    }
    Write-Verbose "Using pac at $($pac.Source)"
}

function Invoke-Pac {
    <#
        Runs pac and converts a non-zero exit code into a terminating error that
        names the command. Without this, a failed export leaves the script
        cheerfully unpacking a stale zip from a previous run.
    #>
    param(
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$Activity
    )

    Write-Verbose "pac $($Arguments -join ' ')"
    & pac @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Activity failed. 'pac $($Arguments -join ' ')' exited with code $LASTEXITCODE."
    }
}

function Set-SolutionVersionPlaceholder {
    <#
        WHY: Dataverse increments the solution version on the maker's behalf.
        Committing that value means every export is a diff, and two feature
        branches exported on the same day always conflict on the same line. The
        version that matters is stamped by the CI build from the build number.
    #>
    param(
        [Parameter(Mandatory = $true)][string]$SolutionSourcePath,
        [Parameter(Mandatory = $true)][string]$Version
    )

    $solutionXmlPath = Join-Path $SolutionSourcePath 'Other/Solution.xml'
    if (-not (Test-Path -LiteralPath $solutionXmlPath)) {
        throw "Expected '$solutionXmlPath' after unpacking. The unpack did not produce a valid solution manifest."
    }

    [xml]$document = Get-Content -LiteralPath $solutionXmlPath -Raw
    $versionNode = $document.SelectSingleNode('/ImportExportXml/SolutionManifest/Version')
    if ($null -eq $versionNode) {
        throw "No <Version> element found in '$solutionXmlPath'."
    }

    if ($versionNode.InnerText -ne $Version) {
        Write-Verbose "Normalising solution version $($versionNode.InnerText) -> $Version"
        $versionNode.InnerText = $Version
        $document.Save((Resolve-Path -LiteralPath $solutionXmlPath).Path)
        return $true
    }

    return $false
}

function Sort-RootComponents {
    <#
        WHY: the platform emits <RootComponents> in whatever order the service
        happened to enumerate them. The set is identical between exports; the
        order is not. Sorting deterministically turns a 300-line reordering
        diff into no diff at all.
    #>
    param(
        [Parameter(Mandatory = $true)][string]$SolutionSourcePath
    )

    $solutionXmlPath = Join-Path $SolutionSourcePath 'Other/Solution.xml'
    [xml]$document = Get-Content -LiteralPath $solutionXmlPath -Raw

    $rootComponents = $document.SelectSingleNode('/ImportExportXml/SolutionManifest/RootComponents')
    if ($null -eq $rootComponents) {
        Write-Verbose 'No <RootComponents> element; nothing to sort.'
        return $false
    }

    $children = @($rootComponents.SelectNodes('RootComponent'))
    if ($children.Count -le 1) { return $false }

    $sorted = $children | Sort-Object -Property `
        @{ Expression = { [int]$_.GetAttribute('type') } },
        @{ Expression = { $_.GetAttribute('schemaName') } },
        @{ Expression = { $_.GetAttribute('id') } }

    $originalOrder = ($children | ForEach-Object { "$($_.GetAttribute('type')):$($_.GetAttribute('schemaName'))$($_.GetAttribute('id'))" }) -join '|'
    $sortedOrder = ($sorted | ForEach-Object { "$($_.GetAttribute('type')):$($_.GetAttribute('schemaName'))$($_.GetAttribute('id'))" }) -join '|'
    if ($originalOrder -eq $sortedOrder) { return $false }

    foreach ($child in $children) { [void]$rootComponents.RemoveChild($child) }
    foreach ($child in $sorted) { [void]$rootComponents.AppendChild($child) }

    $document.Save((Resolve-Path -LiteralPath $solutionXmlPath).Path)
    Write-Verbose "Sorted $($children.Count) root components into a deterministic order."
    return $true
}

function Repair-TextFormatting {
    <#
        WHY: different pac CLI versions, and Windows versus Linux agents, write
        different line endings and leave trailing whitespace behind. Both show
        up in Git as changes to lines nobody touched. .gitattributes handles the
        checkout side; this handles the tool-output side.
    #>
    param(
        [Parameter(Mandatory = $true)][string]$SolutionSourcePath
    )

    $changed = 0
    $files = Get-ChildItem -LiteralPath $SolutionSourcePath -Recurse -File `
                           -Include '*.xml', '*.json', '*.resx', '*.js', '*.css', '*.html' `
                           -ErrorAction SilentlyContinue

    foreach ($file in $files) {
        $original = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
        if ([string]::IsNullOrEmpty($original)) { continue }

        $normalised = $original -replace "`r`n", "`n"
        $normalised = $normalised -replace "[ `t]+`n", "`n"
        $normalised = $normalised.TrimEnd() + "`n"
        $normalised = $normalised -replace "`n", "`r`n"

        if ($normalised -ne $original) {
            # UTF-8 with BOM: SolutionPackager writes BOMs and will not
            # round-trip cleanly if we quietly strip them.
            $encoding = New-Object System.Text.UTF8Encoding($true)
            [System.IO.File]::WriteAllText($file.FullName, $normalised, $encoding)
            $changed++
            Write-Verbose "Reformatted $($file.FullName.Substring($SolutionSourcePath.Length).TrimStart('\', '/'))"
        }
    }

    return $changed
}

function Assert-NoBinaryResidue {
    <#
        A guard rather than a fix. A .zip or .msapp left inside the solution
        source means the unpack did not fully expand a component - usually a
        canvas app unpacked without --processCanvasApps. Committing the binary
        makes every future change to that app an unreviewable blob diff.
    #>
    param(
        [Parameter(Mandatory = $true)][string]$SolutionSourcePath
    )

    $binaries = Get-ChildItem -LiteralPath $SolutionSourcePath -Recurse -File -Include '*.zip', '*.msapp' -ErrorAction SilentlyContinue
    if ($binaries) {
        $list = ($binaries | ForEach-Object { "  - $($_.FullName)" }) -join [Environment]::NewLine
        throw @"
Unexpanded binary components found in solution source:
$list

These must not be committed. Re-run the unpack with --processCanvasApps, or
remove the component from the solution.
"@
    }
}

function Invoke-Normalisation {
    param(
        [Parameter(Mandatory = $true)][string]$SolutionSourcePath,
        [Parameter(Mandatory = $true)][string]$PlaceholderVersion
    )

    Write-Host 'Normalising solution source for clean diffs...'

    $versionChanged = Set-SolutionVersionPlaceholder -SolutionSourcePath $SolutionSourcePath -Version $PlaceholderVersion
    $orderChanged = Sort-RootComponents -SolutionSourcePath $SolutionSourcePath
    $formatChanged = Repair-TextFormatting -SolutionSourcePath $SolutionSourcePath
    Assert-NoBinaryResidue -SolutionSourcePath $SolutionSourcePath

    [pscustomobject]@{
        VersionReset      = $versionChanged
        RootComponentSort = $orderChanged
        FilesReformatted  = $formatChanged
    } | Format-List | Out-String | Write-Host
}

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

$repositoryRoot = Get-RepositoryRoot

if (-not $PSBoundParameters.ContainsKey('SolutionSourcePath') -or [string]::IsNullOrWhiteSpace($SolutionSourcePath)) {
    $SolutionSourcePath = Join-Path $repositoryRoot 'src/solutions/GrantFlow.Core'
}

if (-not (Test-Path -LiteralPath $SolutionSourcePath)) {
    if ($NormaliseOnly) {
        throw "Solution source '$SolutionSourcePath' does not exist. Nothing to normalise."
    }
    Write-Verbose "Creating solution source folder '$SolutionSourcePath'."
    New-Item -ItemType Directory -Path $SolutionSourcePath -Force | Out-Null
}
$SolutionSourcePath = (Resolve-Path -LiteralPath $SolutionSourcePath).Path

if ($NormaliseOnly) {
    Invoke-Normalisation -SolutionSourcePath $SolutionSourcePath -PlaceholderVersion $PlaceholderVersion
    Write-Host 'Normalisation complete.'
    return
}

Assert-PacCli

if ([string]::IsNullOrWhiteSpace($WorkingPath)) {
    $WorkingPath = Join-Path ([System.IO.Path]::GetTempPath()) ("grantflow-sync-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
}
New-Item -ItemType Directory -Path $WorkingPath -Force | Out-Null
$WorkingPath = (Resolve-Path -LiteralPath $WorkingPath).Path

# SolutionPackager derives the managed file name from the unmanaged one when
# --packagetype Both is used, so these two names are load-bearing.
$unmanagedZip = Join-Path $WorkingPath "$SolutionName.zip"
$managedZip = Join-Path $WorkingPath "${SolutionName}_managed.zip"

try {
    Write-Host "Selecting environment $EnvironmentUrl"
    Invoke-Pac -Activity 'Selecting the target environment' -Arguments @(
        'org', 'select', '--environment', $EnvironmentUrl
    )

    if (-not $SkipPublish) {
        if ($PSCmdlet.ShouldProcess($EnvironmentUrl, 'Publish all customisations')) {
            Write-Host 'Publishing customisations (unpublished changes are invisible to an export)...'
            Invoke-Pac -Activity 'Publishing customisations' -Arguments @('solution', 'publish', '--async')
        }
    }
    else {
        Write-Warning 'Skipping publish. If anything is unpublished in the environment, this export will be incomplete.'
    }

    if ($PSCmdlet.ShouldProcess($SolutionName, "Export unmanaged and managed solution from $EnvironmentUrl")) {

        Write-Host "Exporting $SolutionName (unmanaged)..."
        Invoke-Pac -Activity 'Exporting the unmanaged solution' -Arguments @(
            'solution', 'export',
            '--name', $SolutionName,
            '--path', $unmanagedZip,
            '--managed', 'false',
            '--async',
            '--max-async-wait-time', '60',
            '--overwrite'
        )

        Write-Host "Exporting $SolutionName (managed)..."
        Invoke-Pac -Activity 'Exporting the managed solution' -Arguments @(
            'solution', 'export',
            '--name', $SolutionName,
            '--path', $managedZip,
            '--managed', 'true',
            '--async',
            '--max-async-wait-time', '60',
            '--overwrite'
        )

        foreach ($zip in @($unmanagedZip, $managedZip)) {
            if (-not (Test-Path -LiteralPath $zip)) {
                throw "Export reported success but '$zip' was not produced. Check the pac output above."
            }
        }

        # --allowDelete is the point of the exercise: a component removed in the
        # environment must be removed from source, or the next pack quietly
        # reintroduces it downstream.
        Write-Host "Unpacking into $SolutionSourcePath ..."
        Invoke-Pac -Activity 'Unpacking the solution' -Arguments @(
            'solution', 'unpack',
            '--zipfile', $unmanagedZip,
            '--folder', $SolutionSourcePath,
            '--packagetype', 'Both',
            '--allowDelete',
            '--clobber',
            '--processCanvasApps',
            '--errorlevel', 'Info'
        )

        Invoke-Normalisation -SolutionSourcePath $SolutionSourcePath -PlaceholderVersion $PlaceholderVersion
    }

    # Show the developer what they are about to commit. A sync that silently
    # rewrites 200 files is the moment to stop and look, not to `git add -A`.
    if (Get-Command -Name 'git' -CommandType Application -ErrorAction SilentlyContinue) {
        Write-Host ''
        Write-Host 'Changes to review before committing:' -ForegroundColor Cyan
        & git -C $repositoryRoot status --short -- $SolutionSourcePath
        Write-Host ''
        Write-Host 'Next: review the diff, commit on a short-lived feature branch, open a PR.'
    }
}
finally {
    if ($KeepArtifacts) {
        Write-Host "Exported solution artifacts kept at $WorkingPath"
    }
    elseif (Test-Path -LiteralPath $WorkingPath) {
        Remove-Item -LiteralPath $WorkingPath -Recurse -Force -ErrorAction SilentlyContinue
    }
}
