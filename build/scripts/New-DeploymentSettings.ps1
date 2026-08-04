<#
.SYNOPSIS
    Generates or validates the Dataverse deployment settings file (connection
    references and environment variables) for a target environment.

.DESCRIPTION
    A managed solution import that runs with an unset connection reference does
    not fail. It succeeds, and leaves every flow that depends on that connection
    in a broken state that surfaces hours later as "applicants stopped getting
    acknowledgement emails". That failure mode is why this script exists and why
    the CD pipeline runs it in -Validate mode BEFORE touching an environment.

    Two modes:

      GENERATE  Reads the solution .zip with `pac solution create-settings` to
                discover every connection reference and environment variable the
                solution actually declares, merges values from the environment's
                committed values file, resolves #{TOKEN}# placeholders from
                process environment variables (the pipeline's variable group or
                Key Vault), and writes a deterministic settings file.

      VALIDATE  Reads an existing settings file and fails if anything is unset,
                still holds a placeholder token, or violates the secret-handling
                rule below.

    SECRET HANDLING RULE
    Environment variables whose schema name looks like a secret must NOT carry a
    literal value. Their value must be an Azure Key Vault reference, so the
    secret lives in the vault with rotation and audit, not in a JSON file in Git
    and not in pipeline logs. The script refuses to write or accept a literal.

.PARAMETER Environment
    Target environment. Determines which values file is used and which
    validation strictness applies. Prod and PreProd are validated strictly:
    every declared value must be present.

.PARAMETER SettingsPath
    Path of the deployment settings JSON. In GENERATE mode it is written; in
    VALIDATE mode it is read.

.PARAMETER SolutionZipPath
    Path to the solution .zip to discover settings from. Required in GENERATE
    mode. Use the managed zip that will actually be deployed - the unmanaged one
    can declare components the managed one does not ship.

.PARAMETER ValuesPath
    Per-environment values file. Defaults to
    build/deployment-settings/values/<environment>.values.json.

.PARAMETER Validate
    Validate an existing settings file instead of generating one.

.PARAMETER Force
    Overwrite an existing settings file in GENERATE mode.

.EXAMPLE
    ./build/scripts/New-DeploymentSettings.ps1 -Environment Test `
        -SolutionZipPath ./artifacts/GrantFlow.Core_managed.zip `
        -SettingsPath ./build/deployment-settings/test.settings.json -Force

    Regenerates the Test settings file after a new connection reference was
    added to the solution.

.EXAMPLE
    ./build/scripts/New-DeploymentSettings.ps1 -Environment Prod `
        -SettingsPath ./build/deployment-settings/prod.settings.json -Validate

    What the CD pipeline runs before every production import. Exits non-zero and
    lists every offending key if anything is unset.

.NOTES
    Requires the Power Platform CLI (pac) in GENERATE mode only; VALIDATE mode
    is pure PowerShell so it can run on any agent.
    Written for Windows PowerShell 5.1 and PowerShell 7+.
#>
[CmdletBinding(SupportsShouldProcess = $true, DefaultParameterSetName = 'Generate')]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Dev', 'Test', 'PreProd', 'Prod')]
    [string]$Environment,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$SettingsPath,

    [Parameter(Mandatory = $true, ParameterSetName = 'Generate')]
    [ValidateNotNullOrEmpty()]
    [string]$SolutionZipPath,

    [Parameter(Mandatory = $false)]
    [string]$ValuesPath,

    [Parameter(Mandatory = $true, ParameterSetName = 'Validate')]
    [switch]$Validate,

    [Parameter(Mandatory = $false, ParameterSetName = 'Generate')]
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

# Schema names matching this pattern must resolve to a Key Vault reference,
# never to a literal. Deliberately broad: a false positive costs one line in the
# values file, a false negative costs a credential in source control.
$script:SecretNamePattern = '(?i)(secret|password|pwd|apikey|api[_-]?key|token|credential|connectionstring)'

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

function Get-RepositoryRoot {
    return (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..' | Join-Path -ChildPath '..')).Path
}

function Assert-PacCli {
    if (-not (Get-Command -Name 'pac' -CommandType Application -ErrorAction SilentlyContinue)) {
        throw @'
Power Platform CLI ('pac') was not found on PATH. It is required to discover the
settings a solution declares.

    dotnet tool install --global Microsoft.PowerApps.CLI.Tool
'@
    }
}

function Test-IsKeyVaultReference {
    param([Parameter(Mandatory = $true)][AllowEmptyString()][string]$Value)

    if ([string]::IsNullOrWhiteSpace($Value)) { return $false }

    if ($Value -match '^https://[A-Za-z0-9\-]+\.vault\.azure\.net/') { return $true }

    # Dataverse stores Secret-type environment variable values as a small JSON
    # document naming the vault and secret rather than the secret itself.
    try {
        $parsed = $Value | ConvertFrom-Json -ErrorAction Stop
        return ($null -ne $parsed.PSObject.Properties['secretStore'])
    }
    catch {
        return $false
    }
}

function Resolve-TokenValue {
    <#
        Values files carry #{PIPELINE_VARIABLE}# placeholders so that
        environment-specific identifiers can live in a variable group or Key
        Vault rather than in Git. Anything left unresolved is a hard failure -
        importing a literal "#{X}#" into Dataverse produces a broken connection
        that looks configured.
    #>
    param(
        [Parameter(Mandatory = $true)][AllowEmptyString()][string]$Value,
        [Parameter(Mandatory = $true)][string]$Key
    )

    if ([string]::IsNullOrWhiteSpace($Value)) { return $Value }

    $pattern = '#\{([A-Za-z0-9_]+)\}#'
    $resolved = [regex]::Replace($Value, $pattern, {
            param($match)
            $variableName = $match.Groups[1].Value
            $environmentValue = [Environment]::GetEnvironmentVariable($variableName)
            if ([string]::IsNullOrWhiteSpace($environmentValue)) {
                throw "Value for '$Key' references placeholder '#{$variableName}#' but no environment variable named '$variableName' is set. Add it to the variable group for $script:TargetEnvironment."
            }
            return $environmentValue
        })

    return $resolved
}

function Import-JsonFile {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Description
    )

    if (-not (Test-Path -LiteralPath $Path)) {
        throw "$Description not found at '$Path'."
    }

    try {
        return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json -ErrorAction Stop)
    }
    catch {
        throw "$Description at '$Path' is not valid JSON: $($_.Exception.Message)"
    }
}

function Get-PropertyValue {
    # Strict mode makes missing properties fatal; this keeps the intent explicit.
    param(
        [Parameter(Mandatory = $true)][psobject]$Object,
        [Parameter(Mandatory = $true)][string]$Name
    )

    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

function Test-DeploymentSettings {
    <#
        Returns a list of finding objects. Empty list means the file is fit to
        deploy with.
    #>
    param(
        [Parameter(Mandatory = $true)][psobject]$Settings,
        [Parameter(Mandatory = $true)][string]$TargetEnvironment
    )

    $findings = New-Object System.Collections.Generic.List[psobject]

    $environmentVariables = Get-PropertyValue -Object $Settings -Name 'EnvironmentVariables'
    $connectionReferences = Get-PropertyValue -Object $Settings -Name 'ConnectionReferences'

    if ($null -eq $environmentVariables -and $null -eq $connectionReferences) {
        throw "The settings file contains neither 'EnvironmentVariables' nor 'ConnectionReferences'. It is not a deployment settings file."
    }

    foreach ($variable in @($environmentVariables)) {
        if ($null -eq $variable) { continue }

        $schemaName = Get-PropertyValue -Object $variable -Name 'SchemaName'
        $value = Get-PropertyValue -Object $variable -Name 'Value'

        if ([string]::IsNullOrWhiteSpace($schemaName)) {
            $findings.Add([pscustomobject]@{ Kind = 'EnvironmentVariable'; Key = '(unnamed)'; Issue = 'Entry has no SchemaName.' })
            continue
        }

        if ([string]::IsNullOrWhiteSpace($value)) {
            $findings.Add([pscustomobject]@{ Kind = 'EnvironmentVariable'; Key = $schemaName; Issue = "No value set for $TargetEnvironment." })
            continue
        }

        if ($value -match '#\{[A-Za-z0-9_]+\}#') {
            $findings.Add([pscustomobject]@{ Kind = 'EnvironmentVariable'; Key = $schemaName; Issue = 'Unresolved placeholder token remains in the value.' })
            continue
        }

        if ($schemaName -match $script:SecretNamePattern -and -not (Test-IsKeyVaultReference -Value $value)) {
            $findings.Add([pscustomobject]@{
                    Kind  = 'EnvironmentVariable'
                    Key   = $schemaName
                    Issue = 'Looks like a secret but holds a literal value. Store it in Key Vault and reference it instead.'
                })
        }
    }

    foreach ($reference in @($connectionReferences)) {
        if ($null -eq $reference) { continue }

        $logicalName = Get-PropertyValue -Object $reference -Name 'LogicalName'
        $connectionId = Get-PropertyValue -Object $reference -Name 'ConnectionId'
        $connectorId = Get-PropertyValue -Object $reference -Name 'ConnectorId'

        if ([string]::IsNullOrWhiteSpace($logicalName)) {
            $findings.Add([pscustomobject]@{ Kind = 'ConnectionReference'; Key = '(unnamed)'; Issue = 'Entry has no LogicalName.' })
            continue
        }

        if ([string]::IsNullOrWhiteSpace($connectionId)) {
            $findings.Add([pscustomobject]@{
                    Kind  = 'ConnectionReference'
                    Key   = $logicalName
                    Issue = "No ConnectionId for $TargetEnvironment. Flows using this reference will import successfully and then fail silently at runtime."
                })
            continue
        }

        if ($connectionId -match '#\{[A-Za-z0-9_]+\}#') {
            $findings.Add([pscustomobject]@{ Kind = 'ConnectionReference'; Key = $logicalName; Issue = 'Unresolved placeholder token remains in the ConnectionId.' })
        }

        if ([string]::IsNullOrWhiteSpace($connectorId)) {
            $findings.Add([pscustomobject]@{ Kind = 'ConnectionReference'; Key = $logicalName; Issue = 'No ConnectorId. Regenerate the settings file from the solution zip.' })
        }
    }

    # Comma operator, deliberately: `return $findings` lets PowerShell unroll the
    # collection, and an EMPTY list unrolls to $null - so the one case that
    # matters most, a clean settings file, would blow up on .Count.
    return , $findings
}

function Write-Findings {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][psobject[]]$Findings,
        [Parameter(Mandatory = $true)][string]$TargetEnvironment,
        [Parameter(Mandatory = $true)][string]$Path
    )

    Write-Host ''
    Write-Host "Deployment settings for $TargetEnvironment are not fit to deploy with." -ForegroundColor Red
    Write-Host "File: $Path"
    Write-Host ''
    $Findings | Format-Table -AutoSize -Property Kind, Key, Issue | Out-String -Width 200 | Write-Host
    Write-Host 'Fix: update the environment values file or the variable group, regenerate with -SolutionZipPath, and commit.'
}

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

$script:TargetEnvironment = $Environment
$repositoryRoot = Get-RepositoryRoot

if ([string]::IsNullOrWhiteSpace($ValuesPath)) {
    $ValuesPath = Join-Path $repositoryRoot ("build/deployment-settings/values/{0}.values.json" -f $Environment.ToLowerInvariant())
}

# -------------------------------- VALIDATE ---------------------------------
if ($Validate) {
    Write-Host "Validating deployment settings for $Environment ..."

    $settings = Import-JsonFile -Path $SettingsPath -Description 'Deployment settings file'
    $findings = Test-DeploymentSettings -Settings $settings -TargetEnvironment $Environment

    if ($findings.Count -gt 0) {
        Write-Findings -Findings $findings -TargetEnvironment $Environment -Path $SettingsPath
        throw "$($findings.Count) deployment settings problem(s) found for $Environment. Refusing to deploy."
    }

    $environmentVariableCount = @(Get-PropertyValue -Object $settings -Name 'EnvironmentVariables').Count
    $connectionReferenceCount = @(Get-PropertyValue -Object $settings -Name 'ConnectionReferences').Count
    Write-Host "OK - $environmentVariableCount environment variable(s) and $connectionReferenceCount connection reference(s) are fully configured for $Environment." -ForegroundColor Green
    return
}

# -------------------------------- GENERATE ---------------------------------
Assert-PacCli

if (-not (Test-Path -LiteralPath $SolutionZipPath)) {
    throw "Solution package not found at '$SolutionZipPath'. Build the solution first, or point -SolutionZipPath at the managed zip from the release artifact."
}

if ((Test-Path -LiteralPath $SettingsPath) -and -not $Force) {
    throw "'$SettingsPath' already exists. Re-run with -Force to overwrite it, after confirming the current file is committed."
}

$scratch = Join-Path ([System.IO.Path]::GetTempPath()) ("grantflow-settings-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $scratch -Force | Out-Null
$discoveredPath = Join-Path $scratch 'discovered.json'

try {
    # Discovery comes from the solution, never from the previous settings file.
    # That is what makes a newly added connection reference show up as "unset"
    # instead of being silently absent from the deployment.
    Write-Host "Discovering settings declared by '$([System.IO.Path]::GetFileName($SolutionZipPath))' ..."
    & pac solution create-settings --solution-zip $SolutionZipPath --settings-file $discoveredPath
    if ($LASTEXITCODE -ne 0) {
        throw "'pac solution create-settings' exited with code $LASTEXITCODE. The solution package may be corrupt or the CLI out of date."
    }

    $discovered = Import-JsonFile -Path $discoveredPath -Description 'Discovered settings'

    $values = $null
    if (Test-Path -LiteralPath $ValuesPath) {
        $values = Import-JsonFile -Path $ValuesPath -Description "Values file for $Environment"
    }
    else {
        Write-Warning "No values file at '$ValuesPath'. Every value will be emitted empty and validation will fail - which is the correct outcome for a new environment."
    }

    $valueEnvironmentVariables = $null
    $valueConnectionReferences = $null
    if ($null -ne $values) {
        $valueEnvironmentVariables = Get-PropertyValue -Object $values -Name 'EnvironmentVariables'
        $valueConnectionReferences = Get-PropertyValue -Object $values -Name 'ConnectionReferences'
    }

    $mergedEnvironmentVariables = New-Object System.Collections.Generic.List[psobject]
    foreach ($variable in @(Get-PropertyValue -Object $discovered -Name 'EnvironmentVariables')) {
        if ($null -eq $variable) { continue }
        $schemaName = Get-PropertyValue -Object $variable -Name 'SchemaName'

        $value = ''
        if ($null -ne $valueEnvironmentVariables) {
            $candidate = Get-PropertyValue -Object $valueEnvironmentVariables -Name $schemaName
            if ($null -ne $candidate) {
                $value = Resolve-TokenValue -Value ([string]$candidate) -Key $schemaName
            }
        }

        $mergedEnvironmentVariables.Add([pscustomobject]@{ SchemaName = $schemaName; Value = $value })
    }

    $mergedConnectionReferences = New-Object System.Collections.Generic.List[psobject]
    foreach ($reference in @(Get-PropertyValue -Object $discovered -Name 'ConnectionReferences')) {
        if ($null -eq $reference) { continue }
        $logicalName = Get-PropertyValue -Object $reference -Name 'LogicalName'
        $connectorId = Get-PropertyValue -Object $reference -Name 'ConnectorId'

        $connectionId = ''
        if ($null -ne $valueConnectionReferences) {
            $candidate = Get-PropertyValue -Object $valueConnectionReferences -Name $logicalName
            if ($null -ne $candidate) {
                $connectionId = Resolve-TokenValue -Value ([string]$candidate) -Key $logicalName
            }
        }

        $mergedConnectionReferences.Add([pscustomobject]@{
                LogicalName  = $logicalName
                ConnectionId = $connectionId
                ConnectorId  = $connectorId
            })
    }

    # Sorted so that a regenerated file diffs against the committed one on the
    # values that changed, not on the order the CLI happened to enumerate.
    $result = [ordered]@{
        EnvironmentVariables = @($mergedEnvironmentVariables | Sort-Object -Property SchemaName)
        ConnectionReferences = @($mergedConnectionReferences | Sort-Object -Property LogicalName)
    }

    $findings = Test-DeploymentSettings -Settings ([pscustomobject]$result) -TargetEnvironment $Environment

    if ($PSCmdlet.ShouldProcess($SettingsPath, "Write deployment settings for $Environment")) {
        $parent = Split-Path -Path $SettingsPath -Parent
        if ($parent -and -not (Test-Path -LiteralPath $parent)) {
            New-Item -ItemType Directory -Path $parent -Force | Out-Null
        }

        ($result | ConvertTo-Json -Depth 6) |
            Set-Content -LiteralPath $SettingsPath -Encoding UTF8
        Write-Host "Wrote $SettingsPath"
    }

    if ($findings.Count -gt 0) {
        Write-Findings -Findings $findings -TargetEnvironment $Environment -Path $SettingsPath
        throw "$($findings.Count) value(s) still unset for $Environment. The file was written so you can see what is missing, but it must not be deployed as is."
    }

    Write-Host "OK - deployment settings for $Environment are complete." -ForegroundColor Green
}
finally {
    if (Test-Path -LiteralPath $scratch) {
        Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue
    }
}
