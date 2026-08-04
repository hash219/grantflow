<#
.SYNOPSIS
    Fails the build if any user-facing string ships with an English value and no
    French one.

.DESCRIPTION
    Bilingual delivery fails when French is treated as a translation pass at the
    end of the project. By then the English string is in a form, a view, a
    plugin message, a portal template and a test fixture, and adding the French
    value means touching all five. This gate makes the missing French value a
    build failure at the moment the English one is written - the only point at
    which it is cheap to fix.

    Three sources are scanned:

      1. .NET resource files    Name.resx paired with Name.fr.resx. Reports a
                                missing sibling file, keys present in English
                                and absent in French, and keys present but empty.

      2. Dataverse solution XML Every localised element - <label>, <Description>,
                                <LocalizedName> - carries a languagecode. A base
                                language entry with no French sibling is a table,
                                column, view, form tab or option set label that
                                will render in English for a francophone user.

      3. Portal content JSON    Power Pages content in .en.json / .fr.json pairs,
                                and inline bilingual objects of the shape
                                { "en": "...", "fr": "..." }.

    Findings are split into errors (fail the build) and warnings (reported, do
    not fail). A French value byte-identical to the English one is a warning:
    sometimes correct ("Total"), often a copy-paste that never got translated.

.PARAMETER RepositoryRoot
    Repository root. Defaults to two levels above this script.

.PARAMETER Path
    Paths to scan, relative to the repository root. Defaults to the source tree.

.PARAMETER BaseLanguageCode
    LCID of the base language in the Dataverse solution. 1033 (en-US) by
    default. An organisation provisioned with Canadian English uses 4105.

.PARAMETER FrenchLanguageCode
    LCID of French. 1036 (fr-FR) by default. An organisation provisioned with
    Canadian French uses 3084.

.PARAMETER ReportPath
    Optional path for a Markdown report. The PR pipeline uploads this to the
    build summary so the author sees the exact missing keys without opening logs.

.PARAMETER WarnOnly
    Report findings without failing. For use while onboarding an existing
    codebase - never in the pipeline.

.EXAMPLE
    ./build/scripts/Test-FrenchCompleteness.ps1

    What the PR pipeline runs. Exits 0 when every user-facing string is
    bilingual, 1 with a listing otherwise.

.EXAMPLE
    ./build/scripts/Test-FrenchCompleteness.ps1 -Path 'src/domain' -Verbose

    Scan only the domain resources while adding a new rule's messages.

.EXAMPLE
    ./build/scripts/Test-FrenchCompleteness.ps1 -BaseLanguageCode 4105 -FrenchLanguageCode 3084

    For an organisation provisioned with en-CA / fr-CA rather than en-US / fr-FR.

.NOTES
    Written for Windows PowerShell 5.1 and PowerShell 7+. No modules required.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string]$RepositoryRoot,

    [Parameter(Mandatory = $false)]
    [ValidateNotNullOrEmpty()]
    [string[]]$Path = @('src', 'tests'),

    [Parameter(Mandatory = $false)]
    [ValidateRange(1, 65535)]
    [int]$BaseLanguageCode = 1033,

    [Parameter(Mandatory = $false)]
    [ValidateRange(1, 65535)]
    [int]$FrenchLanguageCode = 1036,

    [Parameter(Mandatory = $false)]
    [string]$ReportPath,

    [Parameter(Mandatory = $false)]
    [switch]$WarnOnly
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

$script:Findings = New-Object System.Collections.Generic.List[psobject]

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

function Add-Finding {
    param(
        [Parameter(Mandatory = $true)][ValidateSet('Error', 'Warning')][string]$Severity,
        [Parameter(Mandatory = $true)][string]$Area,
        [Parameter(Mandatory = $true)][string]$File,
        [Parameter(Mandatory = $true)][string]$Key,
        [Parameter(Mandatory = $true)][string]$Detail
    )

    $script:Findings.Add([pscustomobject]@{
            Severity = $Severity
            Area     = $Area
            File     = $File
            Key      = $Key
            Detail   = $Detail
        })
}

function Get-RelativePath {
    param(
        [Parameter(Mandatory = $true)][string]$FullPath,
        [Parameter(Mandatory = $true)][string]$Root
    )

    if ($FullPath.StartsWith($Root, [StringComparison]::OrdinalIgnoreCase)) {
        return $FullPath.Substring($Root.Length).TrimStart('\', '/').Replace('\', '/')
    }
    return $FullPath
}

function Get-ResxEntries {
    <#
        Returns a hashtable of resource name -> value. Comments and metadata
        elements are ignored; only <data> carries user-facing text.
    #>
    param([Parameter(Mandatory = $true)][string]$FilePath)

    $entries = @{}
    [xml]$document = Get-Content -LiteralPath $FilePath -Raw

    foreach ($node in $document.SelectNodes('/root/data')) {
        $name = $node.GetAttribute('name')
        if ([string]::IsNullOrWhiteSpace($name)) { continue }

        # Resx also stores embedded files and images; those are not translatable.
        $type = $node.GetAttribute('type')
        $mimetype = $node.GetAttribute('mimetype')
        if (-not [string]::IsNullOrWhiteSpace($type) -or -not [string]::IsNullOrWhiteSpace($mimetype)) { continue }

        $valueNode = $node.SelectSingleNode('value')
        $value = ''
        if ($null -ne $valueNode) { $value = [string]$valueNode.InnerText }
        $entries[$name] = $value
    }

    return $entries
}

function Get-ElementContext {
    <#
        Builds a short ancestor path so a developer can find the offending label
        in a 40,000-line customizations.xml without bisecting it by hand.
    #>
    param([Parameter(Mandatory = $true)][System.Xml.XmlNode]$Node)

    $segments = New-Object System.Collections.Generic.List[string]
    $current = $Node.ParentNode
    $depth = 0

    while ($null -ne $current -and $current.NodeType -eq [System.Xml.XmlNodeType]::Element -and $depth -lt 4) {
        # get_Name() rather than .Name: PowerShell's XML adapter exposes
        # attributes as properties, so an element carrying Name="grf_application"
        # returns the attribute value instead of the element name.
        $segment = $current.get_Name()
        if ($current -is [System.Xml.XmlElement]) {
            foreach ($attribute in @('name', 'Name', 'id', 'schemaName', 'PhysicalName')) {
                $value = $current.GetAttribute($attribute)
                if (-not [string]::IsNullOrWhiteSpace($value)) {
                    $segment = "$segment[$value]"
                    break
                }
            }
        }
        $segments.Insert(0, $segment)
        $current = $current.ParentNode
        $depth++
    }

    return ($segments -join '/')
}

function Get-Truncated {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyString()][string]$Text,
        [Parameter(Mandatory = $false)][int]$Length = 60
    )

    $clean = ($Text -replace '\s+', ' ').Trim()
    if ($clean.Length -le $Length) { return $clean }
    return $clean.Substring(0, $Length) + '...'
}

# ---------------------------------------------------------------------------
# Scanners
# ---------------------------------------------------------------------------

function Test-ResxFiles {
    param(
        [Parameter(Mandatory = $true)][string[]]$SearchPaths,
        [Parameter(Mandatory = $true)][string]$Root
    )

    $frenchSuffixes = @('.fr.resx', '.fr-CA.resx', '.fr-FR.resx')

    foreach ($searchPath in $SearchPaths) {
        if (-not (Test-Path -LiteralPath $searchPath)) { continue }

        $resxFiles = Get-ChildItem -LiteralPath $searchPath -Recurse -File -Filter '*.resx' -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -notmatch '\.(fr|fr-CA|fr-FR|en|en-CA|en-US)\.resx$' }

        foreach ($file in $resxFiles) {
            $relative = Get-RelativePath -FullPath $file.FullName -Root $Root
            $baseName = $file.FullName.Substring(0, $file.FullName.Length - '.resx'.Length)

            $frenchFile = $null
            foreach ($suffix in $frenchSuffixes) {
                $candidate = $baseName + $suffix
                if (Test-Path -LiteralPath $candidate) { $frenchFile = $candidate; break }
            }

            $englishEntries = Get-ResxEntries -FilePath $file.FullName
            if ($englishEntries.Count -eq 0) { continue }

            if ($null -eq $frenchFile) {
                Add-Finding -Severity 'Error' -Area 'Resx' -File $relative -Key '(whole file)' `
                    -Detail "No French resource file. Expected a sibling named '$([System.IO.Path]::GetFileNameWithoutExtension($file.Name)).fr.resx' carrying $($englishEntries.Count) key(s)."
                continue
            }

            $frenchEntries = Get-ResxEntries -FilePath $frenchFile
            $frenchRelative = Get-RelativePath -FullPath $frenchFile -Root $Root

            foreach ($key in ($englishEntries.Keys | Sort-Object)) {
                $englishValue = [string]$englishEntries[$key]
                if ([string]::IsNullOrWhiteSpace($englishValue)) { continue }

                if (-not $frenchEntries.ContainsKey($key)) {
                    Add-Finding -Severity 'Error' -Area 'Resx' -File $frenchRelative -Key $key `
                        -Detail "Key exists in English ('$(Get-Truncated $englishValue)') but not in French."
                    continue
                }

                $frenchValue = [string]$frenchEntries[$key]
                if ([string]::IsNullOrWhiteSpace($frenchValue)) {
                    Add-Finding -Severity 'Error' -Area 'Resx' -File $frenchRelative -Key $key `
                        -Detail "French value is empty. English is '$(Get-Truncated $englishValue)'."
                }
                elseif ($frenchValue -ceq $englishValue) {
                    Add-Finding -Severity 'Warning' -Area 'Resx' -File $frenchRelative -Key $key `
                        -Detail "French value is byte-identical to English ('$(Get-Truncated $englishValue)'). Confirm this is intentional."
                }
            }
        }
    }
}

function Test-SolutionXml {
    param(
        [Parameter(Mandatory = $true)][string[]]$SearchPaths,
        [Parameter(Mandatory = $true)][string]$Root,
        [Parameter(Mandatory = $true)][int]$BaseLanguageCode,
        [Parameter(Mandatory = $true)][int]$FrenchLanguageCode
    )

    foreach ($searchPath in $SearchPaths) {
        if (-not (Test-Path -LiteralPath $searchPath)) { continue }

        $xmlFiles = Get-ChildItem -LiteralPath $searchPath -Recurse -File -Filter '*.xml' -ErrorAction SilentlyContinue

        foreach ($file in $xmlFiles) {
            $relative = Get-RelativePath -FullPath $file.FullName -Root $Root

            $document = New-Object System.Xml.XmlDocument
            $document.PreserveWhitespace = $false
            try {
                $document.Load($file.FullName)
            }
            catch {
                # A malformed XML file in solution source is a separate problem;
                # do not mask it as a translation finding.
                Write-Verbose "Skipping unreadable XML '$relative': $($_.Exception.Message)"
                continue
            }

            # Localised labels are exactly the elements carrying both a language
            # code and the text itself.
            $baseNodes = $document.SelectNodes("//*[@languagecode='$BaseLanguageCode'][@description]")
            if ($null -eq $baseNodes -or $baseNodes.Count -eq 0) { continue }

            foreach ($node in $baseNodes) {
                $englishText = $node.GetAttribute('description')
                if ([string]::IsNullOrWhiteSpace($englishText)) { continue }

                $context = Get-ElementContext -Node $node
                $frenchNode = $node.ParentNode.SelectSingleNode("*[@languagecode='$FrenchLanguageCode']")

                if ($null -eq $frenchNode) {
                    Add-Finding -Severity 'Error' -Area 'Solution' -File $relative -Key $context `
                        -Detail "<$($node.get_Name())> has language $BaseLanguageCode ('$(Get-Truncated $englishText)') with no language $FrenchLanguageCode sibling."
                    continue
                }

                $frenchText = $frenchNode.GetAttribute('description')
                if ([string]::IsNullOrWhiteSpace($frenchText)) {
                    Add-Finding -Severity 'Error' -Area 'Solution' -File $relative -Key $context `
                        -Detail "French <$($frenchNode.get_Name())> exists but its description is empty. English is '$(Get-Truncated $englishText)'."
                }
                elseif ($frenchText -ceq $englishText) {
                    Add-Finding -Severity 'Warning' -Area 'Solution' -File $relative -Key $context `
                        -Detail "French label is byte-identical to English ('$(Get-Truncated $englishText)'). Confirm this is intentional."
                }
            }
        }
    }
}

function Test-BilingualJsonObject {
    <#
        Walks arbitrary JSON looking for the { "en": ..., "fr": ... } shape used
        by the Power Pages content files and the domain's seed data.
    #>
    param(
        [Parameter(Mandatory = $true)][AllowNull()]$Node,
        [Parameter(Mandatory = $true)][string]$JsonPath,
        [Parameter(Mandatory = $true)][string]$RelativeFile
    )

    if ($null -eq $Node) { return }

    if ($Node -is [System.Object[]]) {
        for ($index = 0; $index -lt $Node.Count; $index++) {
            Test-BilingualJsonObject -Node $Node[$index] -JsonPath "$JsonPath[$index]" -RelativeFile $RelativeFile
        }
        return
    }

    if ($Node -isnot [psobject] -or $Node -is [string] -or $Node -is [valuetype]) { return }

    $properties = $Node.PSObject.Properties
    $englishProperty = $properties | Where-Object { $_.Name -in @('en', 'En', 'EN', 'english', 'English') } | Select-Object -First 1

    if ($null -ne $englishProperty -and $englishProperty.Value -is [string] -and -not [string]::IsNullOrWhiteSpace($englishProperty.Value)) {
        $frenchProperty = $properties | Where-Object { $_.Name -in @('fr', 'Fr', 'FR', 'french', 'French', 'francais') } | Select-Object -First 1

        if ($null -eq $frenchProperty) {
            Add-Finding -Severity 'Error' -Area 'Content' -File $RelativeFile -Key $JsonPath `
                -Detail "Object has '$($englishProperty.Name)' ('$(Get-Truncated ([string]$englishProperty.Value))') with no French counterpart."
        }
        elseif ([string]::IsNullOrWhiteSpace([string]$frenchProperty.Value)) {
            Add-Finding -Severity 'Error' -Area 'Content' -File $RelativeFile -Key $JsonPath `
                -Detail "French value is empty. English is '$(Get-Truncated ([string]$englishProperty.Value))'."
        }
        elseif ([string]$frenchProperty.Value -ceq [string]$englishProperty.Value) {
            Add-Finding -Severity 'Warning' -Area 'Content' -File $RelativeFile -Key $JsonPath `
                -Detail "French value is byte-identical to English. Confirm this is intentional."
        }
    }

    foreach ($property in $properties) {
        if ($property.Value -is [psobject] -or $property.Value -is [System.Object[]]) {
            Test-BilingualJsonObject -Node $property.Value -JsonPath "$JsonPath.$($property.Name)" -RelativeFile $RelativeFile
        }
    }
}

function Test-ContentJson {
    param(
        [Parameter(Mandatory = $true)][string[]]$SearchPaths,
        [Parameter(Mandatory = $true)][string]$Root
    )

    foreach ($searchPath in $SearchPaths) {
        if (-not (Test-Path -LiteralPath $searchPath)) { continue }

        $jsonFiles = Get-ChildItem -LiteralPath $searchPath -Recurse -File -Filter '*.json' -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -notmatch '[\\/]node_modules[\\/]' -and $_.Name -notin @('package.json', 'package-lock.json', 'tsconfig.json') }

        foreach ($file in $jsonFiles) {
            $relative = Get-RelativePath -FullPath $file.FullName -Root $Root

            # Paired convention: content.en.json requires content.fr.json.
            if ($file.Name -match '\.en\.json$') {
                $frenchCandidate = $file.FullName -replace '\.en\.json$', '.fr.json'
                if (-not (Test-Path -LiteralPath $frenchCandidate)) {
                    Add-Finding -Severity 'Error' -Area 'Content' -File $relative -Key '(whole file)' `
                        -Detail "No French counterpart. Expected '$([System.IO.Path]::GetFileName($frenchCandidate))' alongside it."
                    continue
                }
            }

            try {
                $content = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
                if ([string]::IsNullOrWhiteSpace($content)) { continue }
                $parsed = $content | ConvertFrom-Json -ErrorAction Stop
            }
            catch {
                Write-Verbose "Skipping unparseable JSON '$relative': $($_.Exception.Message)"
                continue
            }

            Test-BilingualJsonObject -Node $parsed -JsonPath '$' -RelativeFile $relative
        }
    }
}

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) {
    $RepositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..' | Join-Path -ChildPath '..')).Path
}

if (-not (Test-Path -LiteralPath $RepositoryRoot)) {
    throw "Repository root '$RepositoryRoot' does not exist."
}
$RepositoryRoot = (Resolve-Path -LiteralPath $RepositoryRoot).Path

$searchPaths = @()
foreach ($candidate in $Path) {
    $resolved = Join-Path $RepositoryRoot $candidate
    if (Test-Path -LiteralPath $resolved) {
        $searchPaths += (Resolve-Path -LiteralPath $resolved).Path
    }
    else {
        Write-Verbose "Skipping '$candidate' - not present in this repository."
    }
}

if ($searchPaths.Count -eq 0) {
    throw "None of the requested paths exist under '$RepositoryRoot': $($Path -join ', '). Check -RepositoryRoot and -Path."
}

Write-Host "Scanning for user-facing strings missing a French value..."
Write-Host "  Root:      $RepositoryRoot"
Write-Host "  Paths:     $($searchPaths -join ', ')"
Write-Host "  Languages: base $BaseLanguageCode, French $FrenchLanguageCode"
Write-Host ''

Test-ResxFiles -SearchPaths $searchPaths -Root $RepositoryRoot
Test-SolutionXml -SearchPaths $searchPaths -Root $RepositoryRoot -BaseLanguageCode $BaseLanguageCode -FrenchLanguageCode $FrenchLanguageCode
Test-ContentJson -SearchPaths $searchPaths -Root $RepositoryRoot

$errors = @($script:Findings | Where-Object { $_.Severity -eq 'Error' })
$warnings = @($script:Findings | Where-Object { $_.Severity -eq 'Warning' })

if ($warnings.Count -gt 0) {
    Write-Host "$($warnings.Count) warning(s) - French identical to English:" -ForegroundColor Yellow
    $warnings | Sort-Object Area, File, Key | Format-Table -AutoSize -Property Area, File, Key, Detail |
        Out-String -Width 240 | Write-Host
}

if ($errors.Count -gt 0) {
    Write-Host "$($errors.Count) user-facing string(s) have no French value:" -ForegroundColor Red
    $errors | Sort-Object Area, File, Key | Format-Table -AutoSize -Property Area, File, Key, Detail |
        Out-String -Width 240 | Write-Host
}
else {
    Write-Host 'Every user-facing string has a French value.' -ForegroundColor Green
}

if (-not [string]::IsNullOrWhiteSpace($ReportPath)) {
    $reportParent = Split-Path -Path $ReportPath -Parent
    if ($reportParent -and -not (Test-Path -LiteralPath $reportParent)) {
        New-Item -ItemType Directory -Path $reportParent -Force | Out-Null
    }

    $builder = New-Object System.Text.StringBuilder
    [void]$builder.AppendLine('## Official languages - French completeness')
    [void]$builder.AppendLine('')
    [void]$builder.AppendLine('| | Count |')
    [void]$builder.AppendLine('|---|---:|')
    [void]$builder.AppendLine("| Missing French values (build fails) | $($errors.Count) |")
    [void]$builder.AppendLine("| French identical to English (review) | $($warnings.Count) |")
    [void]$builder.AppendLine('')

    if ($script:Findings.Count -gt 0) {
        [void]$builder.AppendLine('| Severity | Area | File | Key | Detail |')
        [void]$builder.AppendLine('|---|---|---|---|---|')
        foreach ($finding in ($script:Findings | Sort-Object Severity, Area, File, Key)) {
            $detail = $finding.Detail -replace '\|', '\|'
            [void]$builder.AppendLine("| $($finding.Severity) | $($finding.Area) | ``$($finding.File)`` | ``$($finding.Key)`` | $detail |")
        }
    }
    else {
        [void]$builder.AppendLine('No findings. Every user-facing string is bilingual.')
    }

    Set-Content -LiteralPath $ReportPath -Value $builder.ToString() -Encoding UTF8
    Write-Host "Report written to $ReportPath"
}

if ($errors.Count -gt 0 -and -not $WarnOnly) {
    Write-Host ''
    Write-Host 'Add the French values and push again. If a string genuinely has no French equivalent,' -ForegroundColor Red
    Write-Host 'it is not a user-facing string - move it out of the resource file.' -ForegroundColor Red
    exit 1
}

exit 0
