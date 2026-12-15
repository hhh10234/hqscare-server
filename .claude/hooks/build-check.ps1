# Candidate build-check.ps1 for issue48-hooks-20261127-4e (isolated copy from develop baseline)
# Stop hook.
# If C# files changed in the active task, runs `dotnet build --no-restore` via run-evidence.ps1 before agent
# may report task done. Preserves DotNetExecutable SDK selection from develop, enforces explicit task binding,
# enforces strict 3-variable host binding for Issue #48 without shared/SDK fallback, rejects swapped build/openapi
# outputs, authenticates green receipts against exact effective executable and approved argv, uses Base64
# argument transport, UTF-8 error extraction, and consistent fail-closed exit 2 on errors.
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [System.Text.Encoding]::UTF8
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

trap {
    [Console]::Error.WriteLine("Stop hook blocked: unexpected terminating error: $($_.Exception.Message)")
    exit 2
}

$raw = [Console]::In.ReadToEnd()
$payload = $null
if (-not [string]::IsNullOrWhiteSpace($raw)) {
    $parsedPayload = try { $raw | ConvertFrom-Json } catch { $null }
    if ($null -ne $parsedPayload -and
        ($parsedPayload -is [System.Management.Automation.PSCustomObject]) -and
        (-not ($parsedPayload -is [System.Array]))) {
        $payload = $parsedPayload
    }
}

function ConvertFrom-Win32DevicePrefix([string]$rawPath) {
    if ($rawPath -match '^\\\\\?\\([A-Za-z]:[\\/].*)$') {
        return $Matches[1]
    }
    return $rawPath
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

function Read-StrictJsonObject([string]$filePath) {
    $rawJson = Get-Content -LiteralPath $filePath -Raw -Encoding UTF8 -ErrorAction Stop
    if ([string]::IsNullOrWhiteSpace($rawJson)) {
        return $null
    }
    $parsed = $rawJson | ConvertFrom-Json
    if ($null -eq $parsed -or
        ($parsed -is [System.Array]) -or
        (-not ($parsed -is [System.Management.Automation.PSCustomObject]))) {
        throw "JSON content in '$filePath' is not a JSON object."
    }
    return $parsed
}

function Test-StrictStringProperty($obj, [string]$propName, [bool]$allowEmpty = $false) {
    if ($null -eq $obj -or -not $obj.PSObject.Properties[$propName]) {
        return $false
    }
    $val = $obj.$propName
    if (-not ($val -is [string])) {
        return $false
    }
    if (-not $allowEmpty -and [string]::IsNullOrWhiteSpace($val)) {
        return $false
    }
    return $true
}

function Test-TaskOutputHierarchy([string]$artCanon, [string]$openCanon, [string]$taskRootCanon, [bool]$strictBuildOpenApi) {
    $expectedBuild = $taskRootCanon + '\build'
    $expectedOpen = $taskRootCanon + '\openapi'
    if ($strictBuildOpenApi) {
        return $artCanon.Equals($expectedBuild, [System.StringComparison]::OrdinalIgnoreCase) -and
               $openCanon.Equals($expectedOpen, [System.StringComparison]::OrdinalIgnoreCase)
    }
    $isArtValid = $artCanon.Equals($expectedBuild, [System.StringComparison]::OrdinalIgnoreCase) -or
                  $artCanon.Equals($taskRootCanon, [System.StringComparison]::OrdinalIgnoreCase)
    $isOpenValid = $openCanon.Equals($expectedOpen, [System.StringComparison]::OrdinalIgnoreCase)
    return ($isArtValid -and $isOpenValid)
}

function Test-BuildRunnerLog {
    param(
        [string]$CandidateLogPath,
        [string]$ExpectedEvidenceDir,
        [string]$ExpectedCwd,
        [string]$ExpectedExeSource,
        [string[]]$ExpectedArgs
    )
    if ([string]::IsNullOrWhiteSpace($CandidateLogPath)) { return $false }
    $trimmedLog = $CandidateLogPath.Trim()
    if ($trimmedLog -notmatch '^[A-Za-z]:[\\/][^\\/].*' -or $trimmedLog.Contains('..')) {
        return $false
    }
    try {
        $logCanon = [System.IO.Path]::GetFullPath($trimmedLog)
        $ext = [System.IO.Path]::GetExtension($logCanon)
        $parentDir = [System.IO.Path]::GetDirectoryName($logCanon)
        if (-not $parentDir) { return $false }
        $parentCanon = if ($parentDir.Length -gt 3) { $parentDir.TrimEnd('\') } else { $parentDir }

        if (-not $ext.Equals('.txt', [System.StringComparison]::OrdinalIgnoreCase)) {
            return $false
        }
        if (-not $parentCanon.Equals($ExpectedEvidenceDir, [System.StringComparison]::OrdinalIgnoreCase)) {
            return $false
        }
        if (-not (Test-Path -LiteralPath $logCanon -PathType Leaf)) {
            return $false
        }
        if (Test-AnyAncestorReparsePoint $logCanon) {
            return $false
        }

        $lines = @(Get-Content -LiteralPath $logCanon -Encoding UTF8 -ErrorAction Stop)
        $expectedHeaderCount = 3 + $ExpectedArgs.Count
        if ($lines.Count -lt ($expectedHeaderCount + 4)) {
            return $false
        }

        $outStartIdx = -1
        $outEndIdx = -1
        for ($idx = 0; $idx -lt $lines.Count; $idx++) {
            if ($lines[$idx] -eq '--- OUTPUT ---' -and $outStartIdx -eq -1) { $outStartIdx = $idx }
            if ($lines[$idx] -eq '--- END OUTPUT ---') { $outEndIdx = $idx }
        }
        if ($outStartIdx -ne $expectedHeaderCount -or $outEndIdx -le $outStartIdx -or $outEndIdx -ge ($lines.Count - 1)) {
            return $false
        }

        if ($lines[0] -notmatch '^STARTED=\S+') { return $false }
        if (-not $lines[1].Equals("CWD=$ExpectedCwd", [System.StringComparison]::OrdinalIgnoreCase)) { return $false }
        if (-not $lines[2].Equals("EXECUTABLE=$ExpectedExeSource", [System.StringComparison]::OrdinalIgnoreCase)) { return $false }

        for ($i = 0; $i -lt $ExpectedArgs.Count; $i++) {
            $prefix = "ARG[$i]="
            $line = $lines[3 + $i]
            if (-not $line.StartsWith($prefix, [System.StringComparison]::Ordinal)) {
                return $false
            }
            $actualVal = $line.Substring($prefix.Length)
            $expectedVal = $ExpectedArgs[$i]

            if ($i -eq 1) {
                if ($actualVal.Contains('..')) { return $false }
                $actualSln = [System.IO.Path]::GetFullPath($actualVal)
                if (-not $actualSln.Equals($expectedVal, [System.StringComparison]::OrdinalIgnoreCase)) {
                    return $false
                }
            } elseif ($i -eq 7 -or $i -eq 8) {
                $eqIdx = $expectedVal.IndexOf('=')
                $propPrefix = $expectedVal.Substring(0, $eqIdx + 1)
                if (-not $actualVal.StartsWith($propPrefix, [System.StringComparison]::Ordinal)) {
                    return $false
                }
                $actualDir = $actualVal.Substring($propPrefix.Length)
                $expectedDir = $expectedVal.Substring($propPrefix.Length)
                if ([string]::IsNullOrWhiteSpace($actualDir) -or $actualDir.Contains('..')) { return $false }
                $actualDirCanon = [System.IO.Path]::GetFullPath($actualDir).TrimEnd('\')
                $expectedDirCanon = [System.IO.Path]::GetFullPath($expectedDir).TrimEnd('\')
                if (-not $actualDirCanon.Equals($expectedDirCanon, [System.StringComparison]::OrdinalIgnoreCase)) {
                    return $false
                }
                if (Test-AnyAncestorReparsePoint $actualDirCanon) {
                    return $false
                }
            } else {
                if (-not ($actualVal -ceq $expectedVal)) {
                    return $false
                }
            }
        }

        $footerLines = @($lines[($outEndIdx + 1)..($lines.Count - 1)] | Where-Object { $_.Trim().Length -gt 0 })
        return ($footerLines.Count -eq 2) -and
               ($footerLines[0] -eq 'EXIT_CODE=0') -and
               ($footerLines[1] -match '^FINISHED=\S+')
    } catch {
        return $false
    }
}

$rootFull = $null
try {
    $rootRaw = if ($env:CLAUDE_PROJECT_DIR) { $env:CLAUDE_PROJECT_DIR } else { (Get-Location).ProviderPath }
    if ([string]::IsNullOrWhiteSpace($rootRaw)) {
        throw 'Project root path is empty.'
    }
    $rootNorm = ConvertFrom-Win32DevicePrefix $rootRaw.Trim()
    $rootCanon = [System.IO.Path]::GetFullPath($rootNorm)
    $rootFull = if ($rootCanon.Length -gt 3) { $rootCanon.TrimEnd('\') } else { $rootCanon }
} catch {
    [Console]::Error.WriteLine("Stop hook blocked: invalid project root path: $($_.Exception.Message)")
    exit 2
}

$stateDir = Join-Path $rootFull '.claude\.state'
if ((Test-Path -LiteralPath $stateDir) -and -not (Test-Path -LiteralPath $stateDir -PathType Container)) {
    [Console]::Error.WriteLine("Stop hook blocked: state root '$stateDir' exists as a non-directory item.")
    exit 2
}

# 1. Guard against unresolved legacy dirty marker (fail-closed, never ignore or auto-delete)
$legacyMarker = Join-Path $stateDir 'build-dirty'
if (Test-Path -LiteralPath $legacyMarker) {
    [Console]::Error.WriteLine("Stop hook blocked: unresolved legacy marker '$legacyMarker' exists. Ownership unresolved; build-check aborted to prevent unverified stop.")
    exit 2
}

# 2. Resolve explicit active plan binding (fail-closed: HQSCARE_ACTIVE_PLAN env or unambiguous single task state/artifact binding, no mtime guessing)
$planName = $env:HQSCARE_ACTIVE_PLAN
if ([string]::IsNullOrWhiteSpace($planName)) {
    $taskBindDirs = @()
    if (Test-Path -LiteralPath $stateDir -PathType Container) {
        try {
            $anyTaskMarker = @(Get-ChildItem -LiteralPath $stateDir -Filter 'task-*' -Force -ErrorAction Stop)
            foreach ($entry in $anyTaskMarker) {
                if (-not $entry.PSIsContainer) {
                    [Console]::Error.WriteLine("Stop hook blocked: task state entry '$($entry.Name)' is not a directory.")
                    exit 2
                }
                $taskBindDirs += $entry
            }
        } catch {
            [Console]::Error.WriteLine("Stop hook blocked: failed inspecting state directory '$stateDir': $($_.Exception.Message)")
            exit 2
        }
    }

    if ($taskBindDirs.Count -eq 0) {
        # Clean workspace and no task dirty state: clean exit
        exit 0
    }
    if ($taskBindDirs.Count -gt 1) {
        [Console]::Error.WriteLine('Stop hook blocked: multiple task state directories exist and HQSCARE_ACTIVE_PLAN is not set. Refusing to guess active plan.')
        exit 2
    }

    $taskSlugFromState = $taskBindDirs[0].Name.Substring(5)
    $artRootForBinding = Join-Path $rootFull '.artifacts'
    if (Test-Path -LiteralPath $artRootForBinding) {
        if (-not (Test-Path -LiteralPath $artRootForBinding -PathType Container)) {
            [Console]::Error.WriteLine("Stop hook blocked: artifacts root '$artRootForBinding' exists as a non-directory item.")
            exit 2
        }
        $artBindDirs = @(Get-ChildItem -LiteralPath $artRootForBinding -Directory -Force -ErrorAction Stop)
        if ($artBindDirs.Count -gt 1) {
            [Console]::Error.WriteLine('Stop hook blocked: multiple task artifact directories exist and HQSCARE_ACTIVE_PLAN is not set. Refusing to guess active plan.')
            exit 2
        }
        if ($artBindDirs.Count -eq 1 -and -not ($artBindDirs[0].Name -ceq $taskSlugFromState)) {
            [Console]::Error.WriteLine("Stop hook blocked: task state binding '$taskSlugFromState' does not match artifact directory '$($artBindDirs[0].Name)'.")
            exit 2
        }
    }
    $planName = $taskSlugFromState
}

$planName = $planName.Trim()
if ($planName -notmatch '^[A-Za-z0-9_-]+$') {
    [Console]::Error.WriteLine("Stop hook blocked: invalid task binding slug '$planName'. Plan name must be alphanumeric with dashes/underscores only.")
    exit 2
}
if ($planName.Equals('_template', [System.StringComparison]::OrdinalIgnoreCase)) {
    [Console]::Error.WriteLine("Stop hook blocked: '_template' is the plan template and cannot be used as HQSCARE_ACTIVE_PLAN.")
    exit 2
}

$issue48Slug = '2026-11-17-business-codes-names'
$isIssue48 = $planName.Equals($issue48Slug, [System.StringComparison]::OrdinalIgnoreCase)
if ($isIssue48 -and -not ($planName -ceq $issue48Slug)) {
    [Console]::Error.WriteLine("Stop hook blocked: HQSCARE_ACTIVE_PLAN for Issue #48 must match exact lowercase '$issue48Slug' (got '$planName').")
    exit 2
}

$planFile = Join-Path $rootFull ".sdd\plans\$planName.md"
if (-not (Test-Path -LiteralPath $planFile -PathType Leaf)) {
    [Console]::Error.WriteLine("Stop hook blocked: task plan does not exist: $planFile")
    exit 2
}

$allowedTaskRoot = [System.IO.Path]::GetFullPath((Join-Path $rootFull ".artifacts\$planName")).TrimEnd('\')
$expectedEvidenceDir = [System.IO.Path]::GetFullPath((Join-Path $rootFull ".sdd\evidence\$planName")).TrimEnd('\')

# 3. Critical Section 1: Short-lived state lock to inspect task dirty status, snapshot events, and read raw receipt
$taskDir = Join-Path $stateDir "task-$planName"
if (Test-Path -LiteralPath $taskDir) {
    if (-not (Test-Path -LiteralPath $taskDir -PathType Container)) {
        [Console]::Error.WriteLine("Stop hook blocked: task state path '$taskDir' exists as a non-directory item.")
        exit 2
    }
} else {
    # Active task has no state directory; noop clean exit
    exit 0
}

$lockPath = Join-Path $taskDir 'state.lock'
$lockStream1 = $null
$hasDirtyWork = $false
$hasPendingMarkers = $false
$preBuildSnapshot = @{}
$orderedFileStates = @()
$rawReceiptObj = $null

try {
    $lockStream1 = [System.IO.File]::Open($lockPath, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
} catch {
    [Console]::Error.WriteLine("Stop hook blocked: could not acquire task state lock for '$planName'. Another operation is in progress.")
    exit 2
}

try {
    $fileRecords = @(Get-ChildItem -LiteralPath $taskDir -Filter 'status-*.json' -Force -ErrorAction Stop)
    $pendingRecords = @(Get-ChildItem -LiteralPath $taskDir -Filter 'pending-*.json' -Force -ErrorAction Stop)

    foreach ($item in $fileRecords) {
        if ($item.PSIsContainer) {
            [Console]::Error.WriteLine("Stop hook blocked: status entry '$($item.Name)' is a directory instead of a file.")
            exit 2
        }
    }
    foreach ($pItem in $pendingRecords) {
        if ($pItem.PSIsContainer) {
            [Console]::Error.WriteLine("Stop hook blocked: pending entry '$($pItem.Name)' is a directory instead of a file.")
            exit 2
        }
    }

    if ($pendingRecords.Count -gt 0) {
        $hasPendingMarkers = $true
        $hasDirtyWork = $true
    }

    if ($fileRecords.Count -gt 0) {
        $hasDirtyWork = $true
        foreach ($recFile in $fileRecords) {
            $recData = try { Read-StrictJsonObject $recFile.FullName } catch { $null }
            if ($null -eq $recData -or
                -not (Test-StrictStringProperty $recData 'EventId') -or
                -not (Test-StrictStringProperty $recData 'FileKey') -or
                -not (Test-StrictStringProperty $recData 'FilePath') -or
                -not (Test-StrictStringProperty $recData 'FormatStatus')) {
                [Console]::Error.WriteLine("Stop hook blocked: file record '$($recFile.Name)' is malformed or missing event metadata.")
                exit 2
            }
            if ($recData.PSObject.Properties['FormatError'] -and
                $null -ne $recData.FormatError -and
                -not ($recData.FormatError -is [string])) {
                [Console]::Error.WriteLine("Stop hook blocked: file record '$($recFile.Name)' has invalid FormatError metadata.")
                exit 2
            }

            $fKey = [string]$recData.FileKey
            $fEventId = [string]$recData.EventId
            $fPath = [string]$recData.FilePath
            $fStatus = [string]$recData.FormatStatus
            $fErr = if ($recData.PSObject.Properties['FormatError'] -and $null -ne $recData.FormatError) { [string]$recData.FormatError } else { '' }

            $orderedFileStates += [PSCustomObject]@{
                FileKey = $fKey
                EventId = $fEventId
                FilePath = $fPath
                FormatStatus = $fStatus
                FormatError = $fErr
            }
            $preBuildSnapshot[$fKey] = @{
                EventId = $fEventId
                FilePath = $fPath
                FormatStatus = $fStatus
            }
        }
    }

    $receiptPath = Join-Path $taskDir 'green-receipt.json'
    if (Test-Path -LiteralPath $receiptPath) {
        if (Test-Path -LiteralPath $receiptPath -PathType Leaf) {
            $rawReceiptObj = try { Read-StrictJsonObject $receiptPath } catch { $null }
        }
    }
} catch {
    [Console]::Error.WriteLine("Stop hook blocked: failed reading task state for '$planName': $($_.Exception.Message)")
    exit 2
} finally {
    if ($lockStream1) {
        $lockStream1.Dispose()
    }
}

if (-not $hasDirtyWork) {
    # Active task has no status or pending records: noop clean exit
    exit 0
}

# 4. Read shared optional config (strictly for DotNetExecutable SDK selection, and non-Issue-48 fallback output)
$configFile = Join-Path $stateDir 'isolated-output.json'
$cfgArtifactsPath = $null
$cfgOpenapiDir = $null
$dotNetExecutable = 'dotnet'

if (Test-Path -LiteralPath $configFile) {
    if (-not (Test-Path -LiteralPath $configFile -PathType Leaf)) {
        [Console]::Error.WriteLine("Stop hook blocked: isolated output configuration '$configFile' is not a file.")
        exit 2
    }
    try {
        $cfg = Read-StrictJsonObject $configFile
        if ($null -ne $cfg) {
            if ($cfg.PSObject.Properties['ArtifactsPath'] -and $null -ne $cfg.ArtifactsPath) {
                if (-not ($cfg.ArtifactsPath -is [string])) {
                    throw 'ArtifactsPath in isolated-output.json must be a string.'
                }
                if (-not [string]::IsNullOrWhiteSpace($cfg.ArtifactsPath)) {
                    $cfgArtifactsPath = [string]$cfg.ArtifactsPath
                }
            }
            if ($cfg.PSObject.Properties['OpenApiDocumentsDirectory'] -and $null -ne $cfg.OpenApiDocumentsDirectory) {
                if (-not ($cfg.OpenApiDocumentsDirectory -is [string])) {
                    throw 'OpenApiDocumentsDirectory in isolated-output.json must be a string.'
                }
                if (-not [string]::IsNullOrWhiteSpace($cfg.OpenApiDocumentsDirectory)) {
                    $cfgOpenapiDir = [string]$cfg.OpenApiDocumentsDirectory
                }
            }
            if ($cfg.PSObject.Properties['DotNetExecutable'] -and $null -ne $cfg.DotNetExecutable) {
                if (-not ($cfg.DotNetExecutable -is [string])) {
                    throw 'DotNetExecutable in isolated-output.json must be a string.'
                }
                $trimmedExe = ([string]$cfg.DotNetExecutable).Trim()
                if ($trimmedExe.Length -gt 0) {
                    $dotNetExecutable = $trimmedExe
                }
            }
        }
    } catch {
        [Console]::Error.WriteLine("Stop hook blocked: failed to parse isolated output configuration '$configFile': $($_.Exception.Message)")
        exit 2
    }
}

# 5. Strict Output Isolation Guard (Issue #48 uses env vars when provided or verified log 05 task directories; shared isolated-output.json never overrides Issue #48 paths)
$rawEnvArtifacts = $env:HQSCARE_ISOLATED_ARTIFACTS_PATH
$rawEnvOpenapi = $env:HQSCARE_ISOLATED_OPENAPI_DIR
$hasEnvArtifacts = -not [string]::IsNullOrEmpty($rawEnvArtifacts)
$hasEnvOpenapi = -not [string]::IsNullOrEmpty($rawEnvOpenapi)

$artifactsPath = $null
$openapiDir = $null
if ($isIssue48) {
    if ($hasEnvArtifacts -or $hasEnvOpenapi) {
        if (-not $hasEnvArtifacts -or -not $hasEnvOpenapi -or
            [string]::IsNullOrWhiteSpace($rawEnvArtifacts) -or [string]::IsNullOrWhiteSpace($rawEnvOpenapi)) {
            [Console]::Error.WriteLine('Stop hook blocked: partial or blank Issue #48 isolated output env configuration; set both HQSCARE_ISOLATED_ARTIFACTS_PATH and HQSCARE_ISOLATED_OPENAPI_DIR or unset both.')
            exit 2
        }
        $artifactsPath = $rawEnvArtifacts.Trim()
        $openapiDir = $rawEnvOpenapi.Trim()
    } else {
        $log05Path = Join-Path $expectedEvidenceDir '05-create-verify-isolated-output-dirs.txt'
        if (-not (Test-Path -LiteralPath $log05Path -PathType Leaf) -or (Test-AnyAncestorReparsePoint $log05Path)) {
            [Console]::Error.WriteLine("Stop hook blocked: Issue #48 verified output log missing or unsafe: $log05Path")
            exit 2
        }
        $artifactsPath = Join-Path $allowedTaskRoot 'build'
        $openapiDir = Join-Path $allowedTaskRoot 'openapi'
    }
} elseif ($hasEnvArtifacts -or $hasEnvOpenapi) {
    if (-not $hasEnvArtifacts -or -not $hasEnvOpenapi -or
        [string]::IsNullOrWhiteSpace($rawEnvArtifacts) -or [string]::IsNullOrWhiteSpace($rawEnvOpenapi)) {
        [Console]::Error.WriteLine('Stop hook blocked: partial or blank isolated output env configuration; both HQSCARE_ISOLATED_ARTIFACTS_PATH and HQSCARE_ISOLATED_OPENAPI_DIR must be set together.')
        exit 2
    }
    $artifactsPath = $rawEnvArtifacts.Trim()
    $openapiDir = $rawEnvOpenapi.Trim()
} else {
    $artifactsPath = $cfgArtifactsPath
    $openapiDir = $cfgOpenapiDir
}

$isOutputSafe = $false
$isolationRejectReason = 'missing configuration'
$artFull = $null
$openFull = $null

if ($artifactsPath -and $openapiDir) {
    $trimmedArtPath = $artifactsPath.Trim()
    $trimmedOpenPath = $openapiDir.Trim()
    $isArtFullyQualified = ($trimmedArtPath -match '^[A-Za-z]:[\\/][^\\/].*') -and (-not $trimmedArtPath.Contains('..'))
    $isOpenFullyQualified = ($trimmedOpenPath -match '^[A-Za-z]:[\\/][^\\/].*') -and (-not $trimmedOpenPath.Contains('..'))

    if (-not $isArtFullyQualified -or -not $isOpenFullyQualified) {
        $isolationRejectReason = 'output paths must be fully-qualified absolute local paths without directory traversal segments'
    } else {
        try {
            $artFull = [System.IO.Path]::GetFullPath($trimmedArtPath).TrimEnd('\')
            $openFull = [System.IO.Path]::GetFullPath($trimmedOpenPath).TrimEnd('\')

            if (Test-AnyAncestorReparsePoint $artFull) {
                $isolationRejectReason = 'ArtifactsPath or one of its ancestors is a reparse point (junction/symlink)'
            } elseif (Test-AnyAncestorReparsePoint $openFull) {
                $isolationRejectReason = 'OpenApiDocumentsDirectory or one of its ancestors is a reparse point (junction/symlink)'
            } elseif (-not (Test-TaskOutputHierarchy $artFull $openFull $allowedTaskRoot $isIssue48)) {
                $isolationRejectReason = "output path must be strictly within designated task directory '$allowedTaskRoot' with distinct build and openapi subtrees"
            } elseif (-not (Test-Path -LiteralPath $artFull -PathType Container) -or -not (Test-Path -LiteralPath $openFull -PathType Container)) {
                $isolationRejectReason = 'output directories do not exist on disk'
            } else {
                $isOutputSafe = $true
            }
        } catch {
            $isolationRejectReason = "path validation error: $($_.Exception.Message)"
        }
    }
}

if (-not $isOutputSafe) {
    [Console]::Error.WriteLine("Stop hook blocked: isolated output configuration rejected ($isolationRejectReason). Default build aborted to protect running API FE.")
    exit 2
}

# 6. Preserve SDK selection capability (commit 4c33797): validate DotNetExecutable strictly and resolve effective executable
if ($dotNetExecutable -ne 'dotnet') {
    if ($dotNetExecutable.Contains('"') -or
        $dotNetExecutable -notmatch '^[A-Za-z]:[\\/][^\\/].*' -or
        $dotNetExecutable.Contains('..')) {
        [Console]::Error.WriteLine('Stop hook blocked: configured DotNetExecutable must be a fully-qualified absolute local executable path without traversal segments.')
        exit 2
    }
    try {
        $dotNetExecutable = [System.IO.Path]::GetFullPath($dotNetExecutable)
        if (Test-AnyAncestorReparsePoint $dotNetExecutable) {
            [Console]::Error.WriteLine('Stop hook blocked: configured DotNetExecutable or one of its ancestors is a reparse point (junction/symlink).')
            exit 2
        }
    } catch {
        [Console]::Error.WriteLine("Stop hook blocked: invalid DotNetExecutable path: $($_.Exception.Message)")
        exit 2
    }
    if (-not (Test-Path -LiteralPath $dotNetExecutable -PathType Leaf)) {
        [Console]::Error.WriteLine('Stop hook blocked: configured DotNetExecutable must be an existing absolute executable path.')
        exit 2
    }
    # Child build tools must resolve the same SDK and runtime as the configured host.
    $env:DOTNET_ROOT = Split-Path -Parent $dotNetExecutable
    $env:PATH = $env:DOTNET_ROOT + [System.IO.Path]::PathSeparator + $env:PATH
}

$expectedExeSource = try {
    $resolvedExe = Get-Command $dotNetExecutable -CommandType Application -ErrorAction Stop | Select-Object -First 1
    if (-not $resolvedExe -or [string]::IsNullOrWhiteSpace($resolvedExe.Source)) {
        throw 'Command lookup returned empty source.'
    }
    $resolvedExe.Source
} catch {
    [Console]::Error.WriteLine("Stop hook blocked: could not resolve configured dotnet executable '$dotNetExecutable': $($_.Exception.Message)")
    exit 2
}

# 7. Resolve solution and construct exact approved command arguments before evaluating receipt or running build
$solution = try {
    Get-ChildItem -LiteralPath $rootFull -File -ErrorAction Stop | Where-Object { $_.Extension -in '.sln', '.slnx' } | Select-Object -First 1
} catch {
    [Console]::Error.WriteLine("Stop hook blocked: failed enumerating solution file in '$rootFull': $($_.Exception.Message)")
    exit 2
}
if (-not $solution) {
    [Console]::Error.WriteLine("Stop hook blocked: dirty records exist for task '$planName' but no solution file found in $rootFull")
    exit 2
}

$cmdArgs = @(
    'build',
    $solution.FullName,
    '--no-restore',
    '-nologo',
    '-v', 'q',
    '-clp:NoSummary',
    "-p:ArtifactsPath=$artFull",
    "-p:OpenApiDocumentsDirectory=$openFull"
)
if ($isIssue48) {
    # Issue #48 verifies the OpenAPI contract separately because document generation can start hosted workers.
    $cmdArgs += '-p:OpenApiGenerateDocuments=false'
}

# 8. Enforce format readiness and authenticate receipt against effective executable + exact argv
if ($hasPendingMarkers) {
    [Console]::Error.WriteLine("Stop hook blocked: unfinalized C# edit pending marker exists in '$taskDir'. Re-format the modified C# file(s) before build verification.")
    exit 2
}

foreach ($fState in $orderedFileStates) {
    if ($fState.FormatStatus -eq 'FormatFailed') {
        $err = if ($fState.FormatError) { ": $($fState.FormatError)" } else { '' }
        [Console]::Error.WriteLine("Stop hook blocked: formatting failed for '$($fState.FilePath)'$err`nFormatting failure must be fixed before build verification.")
        exit 2
    }
    if ($fState.FormatStatus -ne 'Formatted') {
        [Console]::Error.WriteLine("Stop hook blocked: formatting is pending for '$($fState.FilePath)'. Formatting must succeed before build verification.")
        exit 2
    }
}

$isReceiptValid = $false
if ($null -ne $rawReceiptObj -and
    (Test-StrictStringProperty $rawReceiptObj 'TaskSlug') -and
    ([string]$rawReceiptObj.TaskSlug -ceq $planName) -and
    (Test-StrictStringProperty $rawReceiptObj 'BuildLog') -and
    $rawReceiptObj.PSObject.Properties['AcknowledgedEvents'] -and
    ($rawReceiptObj.AcknowledgedEvents -is [System.Array])) {
    $ackEvents = @()
    $allAckStrings = $true
    foreach ($ev in $rawReceiptObj.AcknowledgedEvents) {
        if (-not ($ev -is [string]) -or [string]::IsNullOrWhiteSpace($ev)) {
            $allAckStrings = $false
            break
        }
        $ackEvents += [string]$ev
    }
    if ($allAckStrings) {
        $allEventsCovered = $true
        foreach ($fState in $orderedFileStates) {
            if (-not ($ackEvents -contains $fState.EventId)) {
                $allEventsCovered = $false
                break
            }
        }
        if ($allEventsCovered) {
            $isReceiptValid = Test-BuildRunnerLog `
                -CandidateLogPath ([string]$rawReceiptObj.BuildLog) `
                -ExpectedEvidenceDir $expectedEvidenceDir `
                -ExpectedCwd $rootFull `
                -ExpectedExeSource $expectedExeSource `
                -ExpectedArgs $cmdArgs
        }
    }
}

if ($isReceiptValid) {
    # All current records are Formatted and verified by an authentic green receipt for exact effective executable and argv
    exit 0
}

# 9. Route build --no-restore through run-evidence.ps1 with task binding and Base64 argument transport
$runnerScript = Join-Path $rootFull '.claude\tools\run-evidence.ps1'
if (-not (Test-Path -LiteralPath $runnerScript -PathType Leaf)) {
    [Console]::Error.WriteLine("Stop hook blocked: runner tool missing: $runnerScript")
    exit 2
}

try {
    if ((Test-Path -LiteralPath $expectedEvidenceDir) -and -not (Test-Path -LiteralPath $expectedEvidenceDir -PathType Container)) {
        throw "Evidence path '$expectedEvidenceDir' exists as a non-directory item."
    }
    if (-not (Test-Path -LiteralPath $expectedEvidenceDir -PathType Container)) {
        New-Item -ItemType Directory -Path $expectedEvidenceDir -Force | Out-Null
    }
    if (-not (Test-Path -LiteralPath $expectedEvidenceDir -PathType Container)) {
        throw "Failed verifying directory '$expectedEvidenceDir'."
    }
    if (Test-AnyAncestorReparsePoint $expectedEvidenceDir) {
        throw "Evidence directory '$expectedEvidenceDir' or one of its ancestors is a reparse point."
    }
} catch {
    [Console]::Error.WriteLine("Stop hook blocked: failed preparing evidence directory '$expectedEvidenceDir': $($_.Exception.Message)")
    exit 2
}

$timestamp = (Get-Date).ToString('yyyyMMdd-HHmmssfff')
$nonce = [System.Guid]::NewGuid().ToString('N').Substring(0, 8)
$logPath = Join-Path $expectedEvidenceDir "hook-build-$timestamp-$nonce.txt"

$b64Runner = [Convert]::ToBase64String($utf8NoBom.GetBytes($runnerScript))
$b64Root = [Convert]::ToBase64String($utf8NoBom.GetBytes($rootFull))
$b64Log = [Convert]::ToBase64String($utf8NoBom.GetBytes($logPath))
$b64Exe = [Convert]::ToBase64String($utf8NoBom.GetBytes($dotNetExecutable))
$b64ArgsExpr = ($cmdArgs | ForEach-Object {
    $b = [Convert]::ToBase64String($utf8NoBom.GetBytes($_))
    "([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b')))"
}) -join ', '

$runnerCmd = "& ([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b64Runner'))) -WorkingDirectory ([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b64Root'))) -LogPath ([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b64Log'))) -FilePath ([System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$b64Exe'))) -CommandArgs @($b64ArgsExpr); exit `$LASTEXITCODE"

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

# 10. Evaluate actual results: green build requires exit 0 plus exact authenticated header/argv/footer log
$isGreen = ($runnerExit -eq 0) -and (Test-BuildRunnerLog `
    -CandidateLogPath $logPath `
    -ExpectedEvidenceDir $expectedEvidenceDir `
    -ExpectedCwd $rootFull `
    -ExpectedExeSource $expectedExeSource `
    -ExpectedArgs $cmdArgs)

# 11. Critical Section 2: Re-acquire task state lock to record immutable green receipt strictly matching preBuildSnapshot
if ($isGreen) {
    $lockStream2 = $null
    $ackSuccess = $false
    try {
        $lockStream2 = [System.IO.File]::Open($lockPath, [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
    } catch {
        [Console]::Error.WriteLine("Stop hook blocked: could not acquire task state lock to acknowledge build receipt for '$planName'.")
        exit 2
    }

    try {
        $currentRecords = @(Get-ChildItem -LiteralPath $taskDir -Filter 'status-*.json' -Force -ErrorAction Stop)
        $currentPending = @(Get-ChildItem -LiteralPath $taskDir -Filter 'pending-*.json' -Force -ErrorAction Stop)
        $currentMap = @{}
        $isSnapshotMatch = ($currentPending.Count -eq 0)

        if ($isSnapshotMatch) {
            foreach ($recFile in $currentRecords) {
                if ($recFile.PSIsContainer) {
                    $isSnapshotMatch = $false
                    break
                }
                $recData = try { Read-StrictJsonObject $recFile.FullName } catch { $null }
                if ($null -eq $recData -or
                    -not (Test-StrictStringProperty $recData 'FileKey') -or
                    -not (Test-StrictStringProperty $recData 'EventId') -or
                    -not (Test-StrictStringProperty $recData 'FormatStatus')) {
                    $isSnapshotMatch = $false
                    break
                }
                $currentMap[[string]$recData.FileKey] = $recData
            }
        }

        if ($isSnapshotMatch) {
            $isSnapshotMatch = ($currentMap.Count -eq $preBuildSnapshot.Count)
        }
        if ($isSnapshotMatch) {
            foreach ($k in $preBuildSnapshot.Keys) {
                if (-not $currentMap.ContainsKey($k) -or
                    ([string]$currentMap[$k].EventId -ne $preBuildSnapshot[$k].EventId) -or
                    ([string]$currentMap[$k].FormatStatus -ne 'Formatted')) {
                    $isSnapshotMatch = $false
                    break
                }
            }
        }

        if ($isSnapshotMatch) {
            $receipt = @{
                TaskSlug = $planName
                Timestamp = (Get-Date).ToString('o')
                BuildLog = $logPath
                AcknowledgedEvents = @($preBuildSnapshot.Values | ForEach-Object { $_.EventId })
            }
            $receiptFile = Join-Path $taskDir 'green-receipt.json'
            [System.IO.File]::WriteAllText($receiptFile, ($receipt | ConvertTo-Json -Compress), $utf8NoBom)

            # Final lock-protected re-check against lock-free pre-CS1 pending markers created concurrently
            $postWritePending = @(Get-ChildItem -LiteralPath $taskDir -Filter 'pending-*.json' -Force -ErrorAction Stop)
            if ($postWritePending.Count -gt 0) {
                Remove-Item -LiteralPath $receiptFile -Force -ErrorAction SilentlyContinue
                $ackSuccess = $false
            } else {
                $ackSuccess = $true
            }
        }
    } catch {
        [Console]::Error.WriteLine("Stop hook blocked: failed acknowledging build receipt for '$planName': $($_.Exception.Message)")
        exit 2
    } finally {
        if ($lockStream2) {
            $lockStream2.Dispose()
        }
    }

    if ($ackSuccess) {
        exit 0
    }

    [Console]::Error.WriteLine('Stop hook blocked: source files were edited or format failed during build execution. New edit events retained for re-verification.')
    exit 2
}

# 12. Extract errors on failure (UTF-8 matches run-evidence.ps1 BOM-less UTF-8 log output)
$errors = $null
if (Test-Path -LiteralPath $logPath -PathType Leaf) {
    $logLines = Get-Content -LiteralPath $logPath -Encoding UTF8 -ErrorAction SilentlyContinue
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

# 13. Consistent Stop Failure Policy (Always exit 2 on failure, never exit 0, retain dirty records)
$isStopHookActive = ($null -ne $payload) -and $payload.PSObject.Properties['stop_hook_active'] -and [bool]$payload.stop_hook_active
if ($isStopHookActive) {
    [Console]::Error.WriteLine("Stop hook blocked (active stop): dotnet build failed (exit $runnerExit). Build-dirty records retained:`n$errors")
    exit 2
}

[Console]::Error.WriteLine("dotnet build failed after C# edits in this session. Fix these errors (do not suppress warnings) before reporting the task as done:`n$errors")
exit 2
