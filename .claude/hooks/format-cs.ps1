# PostToolUse hook (Edit|Write|MultiEdit).
# Formats the edited C# file against .editorconfig and marks the solution as needing a build,
# so the Stop hook only builds when C# code actually changed in this session.
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [System.Text.Encoding]::UTF8

$payload = [Console]::In.ReadToEnd() | ConvertFrom-Json
$path = $payload.tool_input.file_path
if (-not $path -or $path -notmatch '\.cs$') { exit 0 }

$root = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { (Get-Location).Path }
$full = [System.IO.Path]::GetFullPath($path)
$relative = $full.Substring([System.IO.Path]::GetFullPath($root).TrimEnd('\').Length).TrimStart('\')

# Only project source; generated migrations are never hand-edited (AGENTS.md).
if ($relative -notmatch '^(src|tests)\\' -or $relative -match '\\Migrations\\') { exit 0 }

$stateDir = Join-Path $root '.claude\.state'
New-Item -ItemType Directory -Force $stateDir | Out-Null
New-Item -ItemType File -Force (Join-Path $stateDir 'build-dirty') | Out-Null

# Whitespace only: fast (~2s) and needs no compilation. Style/analyzer rules are enforced by
# the build itself (EnforceCodeStyleInBuild + TreatWarningsAsErrors).
$output = & dotnet format whitespace $root --folder --include $relative -v q 2>&1
if ($LASTEXITCODE -ne 0) {
    [Console]::Error.WriteLine("dotnet format whitespace failed for ${relative}:`n$($output -join "`n")")
    exit 2
}
exit 0
