# Stop hook.
# If C# files changed since the last green build, run `dotnet build` before the agent may
# report the task as done. A failing build blocks the stop and feeds the errors back to the agent.
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [System.Text.Encoding]::UTF8

$raw = [Console]::In.ReadToEnd()
$payload = if ($raw) { $raw | ConvertFrom-Json } else { $null }

$root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { (Get-Location).Path }
$marker = Join-Path $root '.claude\.state\build-dirty'
if (-not (Test-Path -LiteralPath $marker)) { exit 0 }

$solution = Get-ChildItem $root -File | Where-Object { $_.Extension -in '.sln', '.slnx' } | Select-Object -First 1
if (-not $solution) { exit 0 }

# 1. Read isolated output configuration
$configFile = Join-Path $root '.claude\.state\isolated-output.json'
$artifactsPath = $null
$openapiDir = $null
$dotNetExecutable = 'dotnet'

if (Test-Path -LiteralPath $configFile -PathType Leaf) {
    try {
        $cfg = Get-Content -LiteralPath $configFile -Raw -Encoding UTF8 | ConvertFrom-Json
        $artifactsPath = $cfg.ArtifactsPath
        $openapiDir = $cfg.OpenApiDocumentsDirectory
        if ($cfg.DotNetExecutable) {
            $dotNetExecutable = [string]$cfg.DotNetExecutable
        }
    }
    catch { }
}

if (-not $artifactsPath -and $env:HQSCARE_ISOLATED_ARTIFACTS_PATH) {
    $artifactsPath = $env:HQSCARE_ISOLATED_ARTIFACTS_PATH
}
if (-not $openapiDir -and $env:HQSCARE_ISOLATED_OPENAPI_DIR) {
    $openapiDir = $env:HQSCARE_ISOLATED_OPENAPI_DIR
}

# 2. Guard: Must have valid isolated output configuration; never fallback to default build
if (-not $artifactsPath -or -not $openapiDir -or -not (Test-Path -LiteralPath $artifactsPath -PathType Container)) {
    [Console]::Error.WriteLine('Stop hook blocked: build-dirty exists but isolated output configuration is missing or invalid. Default build aborted to protect running API FE')
    exit 2
}

if ($dotNetExecutable -ne 'dotnet') {
    if (-not [System.IO.Path]::IsPathRooted($dotNetExecutable) -or
        -not (Test-Path -LiteralPath $dotNetExecutable -PathType Leaf)) {
        [Console]::Error.WriteLine('Stop hook blocked: configured DotNetExecutable must be an existing absolute executable path.')
        exit 2
    }
    # Child build tools must resolve the same SDK and runtime as the configured host.
    $env:DOTNET_ROOT = Split-Path -Parent $dotNetExecutable
    $env:PATH = $env:DOTNET_ROOT + [System.IO.Path]::PathSeparator + $env:PATH
}

# 3. Route build through run-evidence.ps1 in child PowerShell process with array expression binding
$planSlug = '2026-11-04-fe07-monitoring-reporting'
$plansDir = Join-Path $root '.sdd\plans'
if (Test-Path -LiteralPath $plansDir -PathType Container) {
    $activePlan = Get-ChildItem -Path $plansDir -Filter '*.md' | Where-Object { $_.Name -ne '_template.md' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($activePlan) {
        $planSlug = [System.IO.Path]::GetFileNameWithoutExtension($activePlan.Name)
    }
}
$evidenceDir = Join-Path $root ".sdd\evidence\$planSlug"
if (-not (Test-Path -LiteralPath $evidenceDir -PathType Container)) {
    New-Item -ItemType Directory -Path $evidenceDir -Force | Out-Null
}
$timestamp = (Get-Date).ToString('yyyyMMdd-HHmmssfff')
$logPath = Join-Path $evidenceDir "hook-build-$timestamp.txt"

$runnerScript = Join-Path $root '.claude\tools\run-evidence.ps1'
$cmdArgsExpr = "@('build', '$($solution.FullName)', '-nologo', '-v', 'q', '-clp:NoSummary', '-p:ArtifactsPath=$artifactsPath', '-p:OpenApiDocumentsDirectory=$openapiDir')"
$escapedDotNetExecutable = $dotNetExecutable.Replace("'", "''")
$runnerCmd = "& '$runnerScript' -WorkingDirectory '$root' -LogPath '$logPath' -FilePath '$escapedDotNetExecutable' -CommandArgs $cmdArgsExpr; exit `$LASTEXITCODE"

$runnerOutput = $null
$runnerExit = 1
$prevEap = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $runnerOutput = & powershell.exe -NoProfile -NonInteractive -Command $runnerCmd 2>&1
    $runnerExit = $LASTEXITCODE
}
catch {
    $runnerExit = if ($LASTEXITCODE -ne 0) { $LASTEXITCODE } else { 1 }
    $runnerOutput = $_.ToString()
}
finally {
    $ErrorActionPreference = $prevEap
}

# 4. Evaluate actual results: green build only if runner exited 0, log exists and ends with EXIT_CODE=0
$isGreen = ($runnerExit -eq 0) -and (Test-Path -LiteralPath $logPath -PathType Leaf)
if ($isGreen) {
    $logTail = Get-Content -LiteralPath $logPath -Tail 5 -ErrorAction SilentlyContinue
    $isGreen = [bool]($logTail -match '^EXIT_CODE=0$')
}

if ($isGreen) {
    Remove-Item -LiteralPath $marker -Force
    exit 0
}

# 5. Extract errors from log or runner output
$errors = $null
if (Test-Path -LiteralPath $logPath -PathType Leaf) {
    $logLines = Get-Content -LiteralPath $logPath -ErrorAction SilentlyContinue
    $errors = ($logLines | Where-Object { $_ -match ': (error|warning) ' } | Select-Object -Unique -First 20) -join "`n"
    if (-not $errors) { $errors = ($logLines | Select-Object -Last 20) -join "`n" }
}
if (-not $errors -and $runnerOutput) {
    $errors = ($runnerOutput | Where-Object { $_ -match ': (error|warning) ' } | Select-Object -Unique -First 20) -join "`n"
    if (-not $errors) { $errors = ($runnerOutput | Select-Object -Last 20) -join "`n" }
}
if (-not $errors) {
    $errors = "Build failed with exit code $runnerExit (no output recorded)."
}

# Already blocked once in this stop cycle: let the turn end instead of looping, but tell the user.
if ($payload -and $payload.stop_hook_active) {
    @{ systemMessage = "dotnet build via runner failed (exit $runnerExit). The build-dirty marker is kept.`n$errors" } |
        ConvertTo-Json -Compress
    exit 0
}

[Console]::Error.WriteLine("dotnet build failed after C# edits in this session. Fix these errors (do not suppress warnings) before reporting the task as done:`n$errors")
exit 2
