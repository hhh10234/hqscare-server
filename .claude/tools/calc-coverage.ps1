# calc-coverage.ps1
param(
    [string]$AppCoverageFile,
    [string]$IntegCoverageFile
)

$ErrorActionPreference = 'Stop'

function Get-LatestCoverageFile($dir) {
    $files = Get-ChildItem -Path $dir -Filter "coverage.cobertura.xml" -Recurse | Sort-Object LastWriteTime -Descending
    if ($files.Count -eq 0) {
        throw "No coverage file found in $dir"
    }
    return $files[0].FullName
}

if ([string]::IsNullOrWhiteSpace($AppCoverageFile)) {
    $AppCoverageFile = Get-LatestCoverageFile "tests\HQSCare.Application.UnitTests\TestResults"
}
if ([string]::IsNullOrWhiteSpace($IntegCoverageFile)) {
    $IntegCoverageFile = Get-LatestCoverageFile "tests\HQSCare.Api.IntegrationTests\TestResults"
}

Write-Output "PINNED_APP_COVERAGE_FILE=$AppCoverageFile"
Write-Output "PINNED_INTEG_COVERAGE_FILE=$IntegCoverageFile"

# Target classes for FE-07 (excluding domain baseline entities per Navigator F5)
$fe07Prefixes = @(
    "HQSCare.Application.Features.SeasonProductionSummaries",
    "HQSCare.Application.Features.Notifications",
    "HQSCare.Application.Features.Dashboards",
    "HQSCare.Application.Features.CropSeasons",
    "HQSCare.Application.Common.Behaviours.PublicationTransactionBehaviour",
    "HQSCare.Api.Controllers.CropSeasonsController",
    "HQSCare.Api.Controllers.DashboardsController",
    "HQSCare.Api.Controllers.NotificationsController",
    "HQSCare.Infrastructure.Services.SeasonProductionSummaryPublisher",
    "HQSCare.Infrastructure.Persistence.Services.PublicationTransactionManager",
    "HQSCare.Infrastructure.Persistence.Repositories.CooperativeDashboardQueries",
    "HQSCare.Infrastructure.Persistence.Repositories.CropSeasonComparisonQueries",
    "HQSCare.Infrastructure.Persistence.Repositories.NotificationQueries",
    "HQSCare.Infrastructure.Persistence.Repositories.NotificationRepository",
    "HQSCare.Infrastructure.Persistence.Repositories.OrchardDashboardQueries",
    "HQSCare.Infrastructure.Persistence.Repositories.RecordDetailQueries",
    "HQSCare.Infrastructure.Persistence.Repositories.SeasonProductionSummaryQueries",
    "HQSCare.Infrastructure.Persistence.Repositories.SeasonProductionSummaryRepository"
)

function Matches-FE07($className) {
    foreach ($p in $fe07Prefixes) {
        if ($className.StartsWith($p, [System.StringComparison]::Ordinal)) {
            return $true
        }
    }
    return $false
}

# Structure: lineMap[key] = { ClassName, FileName, LineNumber, AppHits, IntegHits }
$lineMap = @{}

function Load-ReportLines($filePath, $isApp) {
    if (-not (Test-Path $filePath)) {
        throw "Coverage report file does not exist: $filePath"
    }
    [xml]$xml = Get-Content -Path $filePath -Raw
    $classes = $xml.SelectNodes("//class")

    foreach ($cls in $classes) {
        $className = $cls.name
        if (-not (Matches-FE07 $className)) {
            continue
        }
        $fileName = $cls.filename
        $lines = $cls.SelectNodes("./lines/line")

        foreach ($l in $lines) {
            $num = [int]$l.number
            $hits = [int]$l.hits
            $key = "$className|$fileName|$num"

            if (-not $lineMap.ContainsKey($key)) {
                $lineMap[$key] = [PSCustomObject]@{
                    ClassName = $className
                    FileName = $fileName
                    LineNumber = $num
                    AppHits = 0
                    IntegHits = 0
                }
            }

            if ($isApp) {
                $lineMap[$key].AppHits += $hits
            } else {
                $lineMap[$key].IntegHits += $hits
            }
        }
    }
}

Load-ReportLines $AppCoverageFile $true
Load-ReportLines $IntegCoverageFile $false

Write-Output ""
Write-Output "=== FE-07 UNION COVERAGE PER CLASS (LINE-LEVEL DEDUPLICATION) ==="

$classesGrouped = $lineMap.Values | Group-Object ClassName | Sort-Object Name

$totalValid = 0
$totalCovered = 0
$missedBreakdown = @()

foreach ($grp in $classesGrouped) {
    $cName = $grp.Name
    $lines = $grp.Group
    $cValid = $lines.Count
    $cCovered = ($lines | Where-Object { $_.AppHits -gt 0 -or $_.IntegHits -gt 0 }).Count
    $cPct = if ($cValid -gt 0) { [math]::Round(($cCovered / $cValid) * 100, 2) } else { 0 }

    $totalValid += $cValid
    $totalCovered += $cCovered

    $cMissed = $lines | Where-Object { $_.AppHits -eq 0 -and $_.IntegHits -eq 0 } | Sort-Object LineNumber
    if ($cMissed.Count -gt 0) {
        $missedLinesStr = ($cMissed | ForEach-Object { $_.LineNumber }) -join ", "
        $missedBreakdown += [PSCustomObject]@{
            Class = $cName
            MissedCount = $cMissed.Count
            MissedLines = $missedLinesStr
        }
    }

    Write-Output "Class: $cName -> $cCovered / $cValid lines ($cPct%)"
}

$overallPct = if ($totalValid -gt 0) { [math]::Round(($totalCovered / $totalValid) * 100, 2) } else { 0 }

Write-Output ""
Write-Output "=== OVERALL FE-07 BUSINESS LOGIC COVERAGE (UNION) ==="
Write-Output "NUMERATOR (COVERED LINES): $totalCovered"
Write-Output "DENOMINATOR (VALID LINES): $totalValid"
Write-Output "UNION PERCENTAGE: $overallPct%"

Write-Output ""
Write-Output "=== MISSED LINES BREAKDOWN ==="
if ($missedBreakdown.Count -eq 0) {
    Write-Output "None! 100% covered."
} else {
    foreach ($m in $missedBreakdown) {
        Write-Output "$($m.Class) ($($m.MissedCount) missed lines): $($m.MissedLines)"
    }
}
