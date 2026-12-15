# Candidate format-cs.ps1 for issue48-hooks-20261127-4e (isolated copy from develop baseline)
# PostToolUse hook (Edit|Write|MultiEdit).
# Formats edited C# file against .editorconfig via run-evidence.ps1 with strict directory containment,
# Win32 device prefix normalization, reparse point checks, explicit fail-closed task binding (plus strict
# 3-var Issue #48 binding), lock-protected task state with pre-lock pending safety net, Base64 runner
# argument transport, strict header/executable/argv/footer log verification, and stale completion guard.
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [System.Text.Encoding]::UTF8
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

trap {
    [Console]::Error.WriteLine("PostToolUse hook blocked: unexpected terminating error: $($_.Exception.Message)")
    exit 2
}

$raw = [Console]::In.ReadToEnd()
if ([string]::IsNullOrWhiteSpace($raw)) { exit 0 }
$payload = try { $raw | ConvertFrom-Json } catch { $null }
if ($null -eq $payload -or
    ($payload -is [System.Array]) -or
    (-not ($payload -is [System.Management.Automation.PSCustomObject])) -or
    (-not $payload.PSObject.Properties['tool_input'])) {
    exit 0
}
$toolInput = $payload.tool_input
if ($null -eq $toolInput -or
    ($toolInput -is [System.Array]) -or
    (-not ($toolInput -is [System.Management.Automation.PSCustomObject])) -or
    (-not $toolInput.PSObject.Properties['file_path'])) {
    exit 0
}
$path = $toolInput.file_path
if (-not ($path -is [string]) -or [string]::IsNullOrWhiteSpace($path) -or $path -notmatch '\.cs$') {
    exit 0
}

function ConvertFrom-Win32DevicePrefix([string]$rawPath) {
    if ($rawPath -match '^\\\\\?\\([A-Za-z]:[\\/].*)$') {
        return $Matches[1]
    }
    return $rawPath
}

function Test-ReparsePointInRange([string]$leafFull, [string]$baseFull) {
    $baseCmp = if ($baseFull.Length -gt 3) { $baseFull.TrimEnd('\') } else { $baseFull }
    $cur = [System.IO.Path]::GetFullPath($leafFull)
    while ($cur) {
        if (Test-Path -LiteralPath $cur) {
            $item = Get-Item -LiteralPath $cur -Force -ErrorAction SilentlyContinue
            if (-not $item) { return $true }
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                return $true
            }
        }
        if ($cur.Equals($baseCmp, [System.StringComparison]::OrdinalIgnoreCase)) { break }
        $parent = [System.IO.Path]::GetDirectoryName($cur)
        if (-not $parent -or $parent -eq $cur) { break }
        $cur = $parent
    }
    return $false
}

function Test-AnyAncestorReparsePoint([string]$targetPath) {
    $cur = [System.IO.Path]::GetFullPath($targetPath)
    while ($cur) {
        if (Test-Path -LiteralPath $cur) {
            $item = Get-Item -LiteralPath $cur -Force -ErrorAction SilentlyContinue
            if (-not $item) { return $true }
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                return $true
            }
        }
        $parent = [System.IO.Path]::GetDirectoryName($cur)
        if (-not $parent -or $parent -eq $cur) { break }
        $cur = $parent
    }
    return $false
}

function Test-FormatRunnerLog {
    param(
        [string]$CandidateLogPath,
        [string]$ExpectedCwd,
        [string]$ExpectedExeSource,
        [string[]]$ExpectedArgs
    )
    if (-not (Test-Path -LiteralPath $CandidateLogPath -PathType Leaf)) {
        return $false
    }
    try {
        if (Test-AnyAncestorReparsePoint $CandidateLogPath) {
            return $false
        }
        $logLines = @(Get-Content -LiteralPath $CandidateLogPath -Encoding UTF8 -ErrorAction Stop)
        $minLines = 3 + $ExpectedArgs.Count + 4
        if ($logLines.Count -lt $minLines) {
            return $false
        }

        $outStartIdx = -1
        $outEndIdx = -1
        for ($idx = 0; $idx -lt $logLines.Count; $idx++) {
            if ($logLines[$idx] -eq '--- OUTPUT ---' -and $outStartIdx -eq -1) { $outStartIdx = $idx }
            if ($logLines[$idx] -eq '--- END OUTPUT ---') { $outEndIdx = $idx }
        }

        $expectedHeaderCount = 3 + $ExpectedArgs.Count
        if ($outStartIdx -ne $expectedHeaderCount -or $outEndIdx -le $outStartIdx -or $outEndIdx -ge ($logLines.Count - 1)) {
            return $false
        }

        if ($logLines[0] -notmatch '^STARTED=\S+') { return $false }
        if (-not $logLines[1].Equals("CWD=$ExpectedCwd", [System.StringComparison]::OrdinalIgnoreCase)) { return $false }
        if (-not $logLines[2].Equals("EXECUTABLE=$ExpectedExeSource", [System.StringComparison]::OrdinalIgnoreCase)) { return $false }

        for ($i = 0; $i -lt $ExpectedArgs.Count; $i++) {
            $prefix = "ARG[$i]="
            $line = $logLines[3 + $i]
            if (-not $line.StartsWith($prefix, [System.StringComparison]::Ordinal)) {
                return $false
            }
            $actualVal = $line.Substring($prefix.Length)
            if ($i -eq 2) {
                if (-not $actualVal.Equals($ExpectedArgs[$i], [System.StringComparison]::OrdinalIgnoreCase)) {
                    return $false
                }
            } elseif ($i -eq 5) {
                if (-not $actualVal.Equals($ExpectedArgs[$i], [System.StringComparison]::OrdinalIgnoreCase)) {
                    return $false
                }
            } else {
                if (-not ($actualVal -ceq $ExpectedArgs[$i])) {
                    return $false
                }
            }
        }

        $footerLines = @($logLines[($outEndIdx + 1)..($logLines.Count - 1)] | Where-Object { $_.Trim().Length -gt 0 })
        return ($footerLines.Count -eq 2) -and
               ($footerLines[0] -eq 'EXIT_CODE=0') -and
               ($footerLines[1] -match '^FINISHED=\S+')
    } catch {
        return $false
    }
}

$rootFull = $null
$rootPrefix = $null
try {
    $rootRaw = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { (Get-Location).ProviderPath }
    if ([string]::IsNullOrWhiteSpace($rootRaw)) {
        throw 'Project root path is empty.'
    }
    $rootNorm = ConvertFrom-Win32DevicePrefix $rootRaw.Trim()
    $rootCanon = [System.IO.Path]::GetFullPath($rootNorm)
    $rootFull = if ($rootCanon.Length -gt 3) { $rootCanon.TrimEnd('\') } else { $rootCanon }
    $rootPrefix = if ($rootFull.EndsWith('\')) { $rootFull } else { $rootFull + '\' }
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: invalid project root path: $($_.Exception.Message)")
    exit 2
}

$fileFull = try {
    $pathNorm = ConvertFrom-Win32DevicePrefix $path
    if ([System.IO.Path]::IsPathRooted($pathNorm)) {
        [System.IO.Path]::GetFullPath($pathNorm)
    } else {
        [System.IO.Path]::GetFullPath((Join-Path $rootFull $pathNorm))
    }
} catch {
    $null
}
if (-not $fileFull) { exit 0 }

# 1. Directory containment guard: strictly inside root, not root itself, not a prefix-sibling
if (-not $fileFull.StartsWith($rootPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    exit 0
}

$relative = $fileFull.Substring($rootPrefix.Length)

# Only project source in src/ or tests/; generated migrations are never hand-edited (AGENTS.md)
if ($relative -notmatch '^(src|tests)\\' -or $relative -match '\\Migrations\\') { exit 0 }

# Reject NTFS junctions/symlinks at root or anywhere along path under root to edited C# file
try {
    if (Test-ReparsePointInRange $fileFull $rootFull) {
        [Console]::Error.WriteLine("PostToolUse hook blocked: target path or project directory contains a reparse point (junction/symlink): $fileFull")
        exit 2
    }
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: failed checking reparse points for '${relative}': $($_.Exception.Message)")
    exit 2
}

# 2. Explicit task binding guard (fail-closed: HQSCARE_ACTIVE_PLAN env or unambiguous explicit task/artifact binding, no mtime guessing)
$planName = $env:HQSCARE_ACTIVE_PLAN
if ([string]::IsNullOrWhiteSpace($planName)) {
    $stateRootForBinding = Join-Path $rootFull '.claude\.state'
    $taskBindDirs = @()
    if (Test-Path -LiteralPath $stateRootForBinding) {
        if (-not (Test-Path -LiteralPath $stateRootForBinding -PathType Container)) {
            [Console]::Error.WriteLine("PostToolUse hook blocked: state root '$stateRootForBinding' exists as a non-directory item.")
            exit 2
        }
        $taskEntries = @(Get-ChildItem -LiteralPath $stateRootForBinding -Filter 'task-*' -Force -ErrorAction Stop)
        foreach ($entry in $taskEntries) {
            if (-not $entry.PSIsContainer) {
                [Console]::Error.WriteLine("PostToolUse hook blocked: task state entry '$($entry.Name)' is not a directory.")
                exit 2
            }
            $taskBindDirs += $entry
        }
    }

    $artRootForBinding = Join-Path $rootFull '.artifacts'
    $artBindDirs = @()
    if (Test-Path -LiteralPath $artRootForBinding) {
        if (-not (Test-Path -LiteralPath $artRootForBinding -PathType Container)) {
            [Console]::Error.WriteLine("PostToolUse hook blocked: artifacts root '$artRootForBinding' exists as a non-directory item.")
            exit 2
        }
        $artBindDirs = @(Get-ChildItem -LiteralPath $artRootForBinding -Directory -Force -ErrorAction Stop)
    }

    if ($taskBindDirs.Count -gt 1 -or $artBindDirs.Count -gt 1) {
        [Console]::Error.WriteLine('PostToolUse hook blocked: multiple task state or artifact directories exist; cannot disambiguate active plan without HQSCARE_ACTIVE_PLAN.')
        exit 2
    }

    $taskSlugFromState = if ($taskBindDirs.Count -eq 1) { $taskBindDirs[0].Name.Substring(5) } else { $null }
    $taskSlugFromArt = if ($artBindDirs.Count -eq 1) { $artBindDirs[0].Name } else { $null }

    if ($taskSlugFromState -and $taskSlugFromArt) {
        if (-not ($taskSlugFromState -ceq $taskSlugFromArt)) {
            [Console]::Error.WriteLine("PostToolUse hook blocked: task state binding '$taskSlugFromState' does not match artifact directory '$taskSlugFromArt'.")
            exit 2
        }
        $planName = $taskSlugFromState
    } elseif ($taskSlugFromState) {
        $planName = $taskSlugFromState
    } elseif ($taskSlugFromArt) {
        $planName = $taskSlugFromArt
    } else {
        [Console]::Error.WriteLine('PostToolUse hook blocked: missing HQSCARE_ACTIVE_PLAN and no unambiguous task/artifact binding exists. Refusing to run unbound format.')
        exit 2
    }
}
$planName = $planName.Trim()
if ($planName -notmatch '^[A-Za-z0-9_-]+$') {
    [Console]::Error.WriteLine("PostToolUse hook blocked: invalid task binding slug '$planName'. Plan name must be alphanumeric with dashes/underscores only.")
    exit 2
}
if ($planName.Equals('_template', [System.StringComparison]::OrdinalIgnoreCase)) {
    [Console]::Error.WriteLine("PostToolUse hook blocked: '_template' is the plan template and cannot be used as active plan.")
    exit 2
}

$planFile = Join-Path $rootFull ".sdd\plans\$planName.md"
if (-not (Test-Path -LiteralPath $planFile -PathType Leaf)) {
    [Console]::Error.WriteLine("PostToolUse hook blocked: task plan does not exist: $planFile")
    exit 2
}

# Isolated output directory guard for Issue #48 before creating task state or calling runner (env optional; falls back strictly to verified log 05 directories)
$issue48Slug = '2026-11-17-business-codes-names'
if ($planName.Equals($issue48Slug, [System.StringComparison]::OrdinalIgnoreCase)) {
    if (-not ($planName -ceq $issue48Slug)) {
        [Console]::Error.WriteLine("PostToolUse hook blocked: active plan for Issue #48 must match exact lowercase '$issue48Slug' (got '$planName').")
        exit 2
    }
    $rawArt = $env:HQSCARE_ISOLATED_ARTIFACTS_PATH
    $rawOpen = $env:HQSCARE_ISOLATED_OPENAPI_DIR
    $hasEnvArt = -not [string]::IsNullOrWhiteSpace($rawArt)
    $hasEnvOpen = -not [string]::IsNullOrWhiteSpace($rawOpen)
    if ($hasEnvArt -xor $hasEnvOpen) {
        [Console]::Error.WriteLine('PostToolUse hook blocked: partial Issue #48 isolated output env vars; set both HQSCARE_ISOLATED_ARTIFACTS_PATH and HQSCARE_ISOLATED_OPENAPI_DIR or unset both.')
        exit 2
    }
    try {
        $expectedArt = [System.IO.Path]::GetFullPath((Join-Path $rootFull ".artifacts\$issue48Slug\build")).TrimEnd('\')
        $expectedOpen = [System.IO.Path]::GetFullPath((Join-Path $rootFull ".artifacts\$issue48Slug\openapi")).TrimEnd('\')
        if ($hasEnvArt -and $hasEnvOpen) {
            $trimmedArt = $rawArt.Trim()
            $trimmedOpen = $rawOpen.Trim()
            if ($trimmedArt -notmatch '^[A-Za-z]:[\\/][^\\/].*' -or
                $trimmedOpen -notmatch '^[A-Za-z]:[\\/][^\\/].*' -or
                $trimmedArt.Contains('..') -or
                $trimmedOpen.Contains('..')) {
                [Console]::Error.WriteLine('PostToolUse hook blocked: Issue #48 isolated output env vars must be fully-qualified local paths without traversal segments.')
                exit 2
            }
            $artCanon = [System.IO.Path]::GetFullPath($trimmedArt).TrimEnd('\')
            $openCanon = [System.IO.Path]::GetFullPath($trimmedOpen).TrimEnd('\')
            if (-not $artCanon.Equals($expectedArt, [System.StringComparison]::OrdinalIgnoreCase) -or
                -not $openCanon.Equals($expectedOpen, [System.StringComparison]::OrdinalIgnoreCase)) {
                [Console]::Error.WriteLine("PostToolUse hook blocked: Issue #48 output env vars must match exact task paths '$expectedArt' and '$expectedOpen'.")
                exit 2
            }
        } else {
            $log05Path = Join-Path $rootFull ".sdd\evidence\$issue48Slug\05-create-verify-isolated-output-dirs.txt"
            if (-not (Test-Path -LiteralPath $log05Path -PathType Leaf) -or (Test-AnyAncestorReparsePoint $log05Path)) {
                [Console]::Error.WriteLine("PostToolUse hook blocked: Issue #48 verified output log missing or unsafe: $log05Path")
                exit 2
            }
            $artCanon = $expectedArt
            $openCanon = $expectedOpen
        }
        if ((Test-AnyAncestorReparsePoint $artCanon) -or (Test-AnyAncestorReparsePoint $openCanon)) {
            [Console]::Error.WriteLine('PostToolUse hook blocked: Issue #48 isolated output path or one of its ancestors is a reparse point (junction/symlink).')
            exit 2
        }
        if (-not (Test-Path -LiteralPath $artCanon -PathType Container) -or -not (Test-Path -LiteralPath $openCanon -PathType Container)) {
            [Console]::Error.WriteLine("PostToolUse hook blocked: Issue #48 verified isolated output directories do not exist on disk ('$artCanon', '$openCanon').")
            exit 2
        }
    } catch {
        [Console]::Error.WriteLine("PostToolUse hook blocked: Issue #48 output binding validation error: $($_.Exception.Message)")
        exit 2
    }
}

# 3. Critical Section 1: Prepare task state dir, write pre-lock pending marker, acquire lock to record new event
$stateDir = Join-Path $rootFull '.claude\.state'
$taskDir = Join-Path $stateDir "task-$planName"
try {
    if ((Test-Path -LiteralPath $stateDir) -and -not (Test-Path -LiteralPath $stateDir -PathType Container)) {
        throw "State root '$stateDir' exists as a non-directory item."
    }
    if ((Test-Path -LiteralPath $taskDir) -and -not (Test-Path -LiteralPath $taskDir -PathType Container)) {
        throw "Task state path '$taskDir' exists as a non-directory item."
    }
    if (-not (Test-Path -LiteralPath $taskDir -PathType Container)) {
        New-Item -ItemType Directory -Path $taskDir -Force | Out-Null
    }
    if (-not (Test-Path -LiteralPath $taskDir -PathType Container)) {
        throw "Failed verifying directory '$taskDir'."
    }
    if (Test-ReparsePointInRange $taskDir $rootFull) {
        throw "Task state directory '$taskDir' or an ancestor under root is a reparse point."
    }
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: failed preparing task state directory for '$planName': $($_.Exception.Message)")
    exit 2
}

$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $fileKey = [BitConverter]::ToString($sha.ComputeHash($utf8NoBom.GetBytes($relative.ToLowerInvariant()))).Replace('-', '').Substring(0, 16)
} finally {
    $sha.Dispose()
}
$fileRecord = Join-Path $taskDir "status-$fileKey.json"
$lockPath = Join-Path $taskDir 'state.lock'

$eventId = [System.Guid]::NewGuid().ToString('N')
$pendingPath = Join-Path $taskDir "pending-$fileKey-$eventId.json"
$fileInfo = [System.IO.FileInfo]::new($fileFull)

# Lock-free pre-CS1 pending safety net prevents concurrent Stop CS2 from acknowledging stale state
try {
    $pendingData = @{
        FilePath = $relative
        FileKey = $fileKey
        EventId = $eventId
        FormatStatus = 'Pending'
        Timestamp = (Get-Date).ToString('o')
    }
    [System.IO.File]::WriteAllText($pendingPath, ($pendingData | ConvertTo-Json -Compress), $utf8NoBom)
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: failed writing pending marker for '${relative}': $($_.Exception.Message)")
    exit 2
}

$lockStream1 = $null
try {
    $lockStream1 = [System.IO.File]::Open($lockPath, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
} catch {
    try {
        if (-not (Test-Path -LiteralPath $pendingPath -PathType Leaf)) {
            $pendingFallback = @{
                FilePath = $relative
                FileKey = $fileKey
                EventId = $eventId
                FormatStatus = 'Pending'
                Timestamp = (Get-Date).ToString('o')
            }
            [System.IO.File]::WriteAllText($pendingPath, ($pendingFallback | ConvertTo-Json -Compress), $utf8NoBom)
        }
    } catch { }
    [Console]::Error.WriteLine("PostToolUse hook blocked: could not acquire task state lock for '$planName'. Another operation is in progress.")
    exit 2
}

try {
    if ((Test-Path -LiteralPath $fileRecord) -and -not (Test-Path -LiteralPath $fileRecord -PathType Leaf)) {
        throw "Status record '$fileRecord' exists as a non-file item."
    }
    $prevGen = 0
    if (Test-Path -LiteralPath $fileRecord -PathType Leaf) {
        try {
            $oldRec = Get-Content -LiteralPath $fileRecord -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($null -ne $oldRec -and
                ($oldRec -is [System.Management.Automation.PSCustomObject]) -and
                (-not ($oldRec -is [System.Array])) -and
                $oldRec.PSObject.Properties['Generation'] -and
                $null -ne $oldRec.Generation) {
                $prevGen = [int]$oldRec.Generation
            }
        } catch { }
    }
    $currGen = $prevGen + 1

    $markerData = @{
        FilePath = $relative
        FileKey = $fileKey
        EventId = $eventId
        Generation = $currGen
        FormatStatus = 'Pending'
        FormatError = ''
        Timestamp = (Get-Date).ToString('o')
        FileLength = if ($fileInfo.Exists) { $fileInfo.Length } else { 0 }
        LastWriteUtc = if ($fileInfo.Exists) { $fileInfo.LastWriteTimeUtc.ToString('o') } else { '' }
    }
    [System.IO.File]::WriteAllText($fileRecord, ($markerData | ConvertTo-Json -Compress), $utf8NoBom)

    # Status record is durably persisted under state.lock; clear lock-free pending markers for this fileKey
    $pendingItems = @(Get-ChildItem -LiteralPath $taskDir -Filter "pending-$fileKey-*.json" -Force -ErrorAction SilentlyContinue)
    foreach ($pItem in $pendingItems) {
        if (-not $pItem.PSIsContainer) {
            Remove-Item -LiteralPath $pItem.FullName -Force -ErrorAction SilentlyContinue
        }
    }
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: failed writing initial record for '${relative}': $($_.Exception.Message)")
    exit 2
} finally {
    if ($lockStream1) {
        $lockStream1.Dispose()
    }
}

# 4. Route dotnet format whitespace through run-evidence.ps1
$runnerScript = Join-Path $rootFull '.claude\tools\run-evidence.ps1'
if (-not (Test-Path -LiteralPath $runnerScript -PathType Leaf)) {
    [Console]::Error.WriteLine("PostToolUse hook blocked: runner tool missing: $runnerScript")
    exit 2
}

$expectedExeSource = try {
    $resolvedCmd = Get-Command 'dotnet' -CommandType Application -ErrorAction Stop | Select-Object -First 1
    if (-not $resolvedCmd -or [string]::IsNullOrWhiteSpace($resolvedCmd.Source)) {
        throw 'Command lookup returned empty source.'
    }
    $resolvedCmd.Source
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: could not resolve 'dotnet' executable: $($_.Exception.Message)")
    exit 2
}

$evidenceDir = Join-Path $rootFull ".sdd\evidence\$planName"
try {
    if ((Test-Path -LiteralPath $evidenceDir) -and -not (Test-Path -LiteralPath $evidenceDir -PathType Container)) {
        throw "Evidence path '$evidenceDir' exists as a non-directory item."
    }
    if (-not (Test-Path -LiteralPath $evidenceDir -PathType Container)) {
        New-Item -ItemType Directory -Path $evidenceDir -Force | Out-Null
    }
    if (-not (Test-Path -LiteralPath $evidenceDir -PathType Container)) {
        throw "Failed verifying directory '$evidenceDir'."
    }
    if (Test-ReparsePointInRange $evidenceDir $rootFull) {
        throw "Evidence directory '$evidenceDir' or an ancestor under root is a reparse point."
    }
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: failed preparing evidence directory '$evidenceDir': $($_.Exception.Message)")
    exit 2
}

$timestamp = (Get-Date).ToString('yyyyMMdd-HHmmssfff')
$nonce = [System.Guid]::NewGuid().ToString('N').Substring(0, 8)
$logPath = Join-Path $evidenceDir "hook-format-$timestamp-$nonce.txt"

# UTF-8 Base64 argument transport prevents tokenizer breakage on ASCII/Unicode smart single quotes
$cmdArgs = @('format', 'whitespace', $rootFull, '--folder', '--include', $relative, '-v', 'q')
$b64Runner = [Convert]::ToBase64String($utf8NoBom.GetBytes($runnerScript))
$b64Root = [Convert]::ToBase64String($utf8NoBom.GetBytes($rootFull))
$b64Log = [Convert]::ToBase64String($utf8NoBom.GetBytes($logPath))
$b64ArgsExpr = ($cmdArgs | ForEach-Object {
    $b = [Convert]::ToBase64String($utf8NoBom.GetBytes($_))
    "([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b')))"
}) -join ', '

$runnerCmd = "& ([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b64Runner'))) -WorkingDirectory ([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b64Root'))) -LogPath ([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b64Log'))) -FilePath 'dotnet' -CommandArgs @($b64ArgsExpr); exit `$LASTEXITCODE"

$runnerOutput = $null
$runnerExit = 1
$prevEap = $ErrorActionPreference
$global:LASTEXITCODE = $null
try {
    $ErrorActionPreference = 'Continue'
    $runnerOutput = & powershell.exe -NoProfile -NonInteractive -Command $runnerCmd 2>&1
    $runnerExit = if ($null -eq $LASTEXITCODE) { 1 } else { [int]$LASTEXITCODE }
} catch {
    $runnerExit = if ($null -ne $LASTEXITCODE -and [int]$LASTEXITCODE -ne 0) { [int]$LASTEXITCODE } else { 1 }
    $runnerOutput = $_.ToString()
} finally {
    $ErrorActionPreference = $prevEap
}

# 5. Verify log existence, CWD, EXECUTABLE, exact ARG[0..7], and anchored footer EXIT_CODE=0 / FINISHED=
$isLogValid = ($runnerExit -eq 0) -and (Test-FormatRunnerLog -CandidateLogPath $logPath -ExpectedCwd $rootFull -ExpectedExeSource $expectedExeSource -ExpectedArgs $cmdArgs)

# 6. Critical Section 2: Re-acquire short-lived task state lock to update status with stale completion protection
$lockStream2 = $null
try {
    $lockStream2 = [System.IO.File]::Open($lockPath, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: could not acquire task state lock to finalize status for '$planName'.")
    exit 2
}

$confirmedStatus = 'Unknown'
try {
    if (Test-Path -LiteralPath $fileRecord -PathType Leaf) {
        $rawRec = [System.IO.File]::ReadAllText($fileRecord, [System.Text.Encoding]::UTF8)
        $recObj = if (-not [string]::IsNullOrWhiteSpace($rawRec)) { $rawRec | ConvertFrom-Json } else { $null }
        if ($null -ne $recObj -and
            ($recObj -is [System.Management.Automation.PSCustomObject]) -and
            (-not ($recObj -is [System.Array])) -and
            $recObj.PSObject.Properties['EventId'] -and
            ($recObj.EventId -is [string]) -and
            $recObj.PSObject.Properties['FilePath'] -and
            $recObj.PSObject.Properties['FileKey'] -and
            $recObj.PSObject.Properties['Generation'] -and
            $recObj.PSObject.Properties['FileLength'] -and
            $recObj.PSObject.Properties['LastWriteUtc']) {
            if ($recObj.EventId -eq $eventId) {
                $updatedRec = @{
                    FilePath = [string]$recObj.FilePath
                    FileKey = [string]$recObj.FileKey
                    EventId = [string]$recObj.EventId
                    Generation = [int]$recObj.Generation
                    FormatStatus = if ($isLogValid) { 'Formatted' } else { 'FormatFailed' }
                    FormatError = if (-not $isLogValid) {
                        if ($runnerOutput) { ($runnerOutput -join "`n") } else { "Runner exit $runnerExit" }
                    } else { '' }
                    Timestamp = (Get-Date).ToString('o')
                    FileLength = $recObj.FileLength
                    LastWriteUtc = $recObj.LastWriteUtc
                }
                [System.IO.File]::WriteAllText($fileRecord, ($updatedRec | ConvertTo-Json -Compress), $utf8NoBom)
                $confirmedStatus = $updatedRec.FormatStatus
            } else {
                # Stale completion: another edit started while formatting, newer event preserved
                $confirmedStatus = 'Stale'
            }
        }
    }
} catch {
    [Console]::Error.WriteLine("PostToolUse hook blocked: failed updating final record for '${relative}': $($_.Exception.Message)")
    exit 2
} finally {
    if ($lockStream2) {
        $lockStream2.Dispose()
    }
}

if (-not $isLogValid -or $confirmedStatus -eq 'FormatFailed' -or $confirmedStatus -eq 'Unknown') {
    [Console]::Error.WriteLine("dotnet format whitespace failed (exit $runnerExit) for ${relative}:`n$($runnerOutput -join "`n")")
    exit 2
}

exit 0
