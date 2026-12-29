<#
.SYNOPSIS
    Runs every backend test project with coverage, merges the results and enforces the coverage gate.

.DESCRIPTION
    Owner rule (2026-11-28): 100 % line and branch coverage. Exclusions are listed in
    backend/coverage-exclusions.md and applied with [ExcludeFromCodeCoverage(Justification = "...")].
    Outputs:
      backend/artifacts/coverage/report/index.html   human-readable report
      backend/artifacts/coverage/report/Summary.txt  per-assembly summary
    Exit code 1 when line or branch coverage is below the threshold.

.EXAMPLE
    pwsh backend/scripts/coverage.ps1                  # gate at 100 %
    pwsh backend/scripts/coverage.ps1 -ReportOnly      # measure without failing
#>
param(
    [int] $LineThresholdPercent = 100,
    [int] $BranchThresholdPercent = 100,
    [switch] $ReportOnly,
    [switch] $SkipIntegration,
    [switch] $NoBuild,
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$coverageRoot = Join-Path $backendRoot 'artifacts/coverage'
$rawResultsDirectory = Join-Path $coverageRoot 'raw'
$reportDirectory = Join-Path $coverageRoot 'report'

if (Test-Path $coverageRoot) {
    Remove-Item -Recurse -Force $coverageRoot
}

Push-Location $backendRoot
try {
    dotnet tool restore | Out-Null

    $testProjects = Get-ChildItem -Path tests -Filter '*.csproj' -Recurse
    if ($SkipIntegration) {
        Write-Warning 'Skipping ItsNearby.IntegrationTests (needs Docker). The gate cannot pass without them.'
        $testProjects = $testProjects | Where-Object { $_.BaseName -ne 'ItsNearby.IntegrationTests' }
    }

    foreach ($testProject in $testProjects) {
        $testArguments = @(
            'test', $testProject.FullName,
            '--configuration', $Configuration,
            '--settings', 'coverage.runsettings',
            '--collect', 'XPlat Code Coverage',
            '--results-directory', $rawResultsDirectory)
        if ($NoBuild) {
            $testArguments += '--no-build'
        }
        & dotnet @testArguments
        if ($LASTEXITCODE -ne 0) {
            throw "Tests failed in $($testProject.BaseName); coverage was not evaluated."
        }
    }

    dotnet tool run reportgenerator `
        "-reports:$rawResultsDirectory/**/coverage.cobertura.xml" `
        "-targetdir:$reportDirectory" `
        '-reporttypes:Html;TextSummary;Cobertura;MarkdownSummaryGithub'
    if ($LASTEXITCODE -ne 0) {
        throw 'ReportGenerator failed.'
    }

    # Compare exact covered/valid counts, not rounded rates: 99.996 % must not pass a 100 % gate.
    [xml] $mergedReport = Get-Content (Join-Path $reportDirectory 'Cobertura.xml')
    $coverage = $mergedReport.coverage
    $coveredLines = [long] $coverage.'lines-covered'
    $validLines = [long] $coverage.'lines-valid'
    $coveredBranches = [long] $coverage.'branches-covered'
    $validBranches = [long] $coverage.'branches-valid'
    $isLineBelowGate = ($coveredLines * 100) -lt ($validLines * $LineThresholdPercent)
    $isBranchBelowGate = ($coveredBranches * 100) -lt ($validBranches * $BranchThresholdPercent)

    Get-Content (Join-Path $reportDirectory 'Summary.txt') | Select-Object -First 40
    Write-Host ''
    Write-Host "Lines covered:    $coveredLines / $validLines (gate $LineThresholdPercent %)"
    Write-Host "Branches covered: $coveredBranches / $validBranches (gate $BranchThresholdPercent %)"

    if (($isLineBelowGate -or $isBranchBelowGate) -and -not $ReportOnly) {
        # Every line that isn't fully covered, by name, so that nobody has to guess it (ST-119).
        $mergedReport.SelectNodes('//class/lines/line') | ForEach-Object {
            $condition = $_.GetAttribute('condition-coverage')
            if ($_.GetAttribute('hits') -eq '0' -or ($condition -and -not $condition.StartsWith('100%'))) {
                $file = $_.ParentNode.ParentNode.GetAttribute('filename') -replace '^.*[\\/]backend[\\/]', 'backend/'
                "  ${file}:$($_.GetAttribute('number')) run $($_.GetAttribute('hits')) times $condition"
            }
        } | Sort-Object -Unique | Write-Host
        Write-Host 'Coverage gate FAILED. See backend/artifacts/coverage/report/index.html'
        exit 1
    }
}
finally {
    Pop-Location
}
