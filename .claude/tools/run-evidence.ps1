# Run one native command and record its output plus the real exit code in a new UTF-8 file.
# Relative paths resolve from the current PowerShell location. Never pass secrets as arguments.
# Backend copy of the frontend tool, plus guards for arguments that Windows PowerShell 5.1 passes wrongly, for the log
# location, and against two runs at the same time in one working directory.
# ASCII-only on purpose: Windows PowerShell 5.1 reads BOM-less scripts as ANSI.
#
#   & .\.claude\tools\run-evidence.ps1 -WorkingDirectory . -LogPath .sdd\evidence\<plan name>\<NN>-<step>.txt `
#       -FilePath dotnet -CommandArgs @('test', '<project>', '--filter', '<filter>'); exit $LASTEXITCODE
#   PowerShell cmdlets or scripts: -FilePath powershell -CommandArgs @('-NoProfile', '-NonInteractive', '-Command', '<code>')
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WorkingDirectory,
    [Parameter(Mandatory)][string]$LogPath,
    [Parameter(Mandatory)][string]$FilePath,
    [string[]]$CommandArgs = @()
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$utf8 = New-Object System.Text.UTF8Encoding($false)
$cwd = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WorkingDirectory)
$log = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($LogPath)
if (-not (Test-Path -LiteralPath $cwd -PathType Container)) { throw "Working directory missing: $cwd" }

# The log must be a .txt file directly in .sdd\evidence\<plan name>\ of an existing plan, or Insert-Excerpts -Check never
# sees it (2026-10-03: five logs went to a folder named after the plan file, .md included).
$evidenceRoot = [IO.Path]::GetFullPath((Join-Path $cwd '.sdd\evidence'))
$logDir = [IO.Path]::GetFullPath((Split-Path $log -Parent))
$planName = Split-Path $logDir -Leaf
if ([IO.Path]::GetExtension($log) -ne '.txt' -or
    -not [string]::Equals((Split-Path $logDir -Parent), $evidenceRoot, [StringComparison]::OrdinalIgnoreCase) -or
    -not (Test-Path -LiteralPath (Join-Path $cwd ".sdd\plans\$planName.md") -PathType Leaf)) {
    throw "LogPath must be a .txt file in .sdd\evidence\<plan name>\ and .sdd\plans\<plan name>.md must exist: $log"
}
if (Test-Path -LiteralPath $log) { throw "Evidence already exists; use a new filename: $log" }

# One run at a time per working directory: integration tests drop and recreate the shared test database, and builds
# compete for bin/obj. The lock is an open file handle, so a run that is killed frees it.
$sha = [Security.Cryptography.SHA256]::Create()
$lockKey = [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($cwd.ToLowerInvariant()))).Replace('-', '').Substring(0, 16)
$lockPath = Join-Path ([IO.Path]::GetTempPath()) "run-evidence-$lockKey.lock"
try { $lock = [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::Read) }
catch {
    $ex = $_.Exception
    if ($ex -is [Management.Automation.MethodInvocationException] -and $null -ne $ex.InnerException) { $ex = $ex.InnerException }
    if ($ex -isnot [IO.IOException]) { throw }
    $holder = 'log unknown'
    try {
        $shared = New-Object IO.FileStream($lockPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        $reader = New-Object IO.StreamReader($shared, $utf8)
        try { $holder = $reader.ReadToEnd().Trim() } finally { $reader.Dispose() }
    }
    catch { $holder = 'log unknown' }
    throw "Another run-evidence command is still running in this working directory ($holder). Wait until that log has FINISHED=, then run this command again."
}

$exitCode = 1
try {
    $owner = $utf8.GetBytes("$(Split-Path $log -Leaf), started $((Get-Date).ToString('o'))")
    $lock.SetLength(0)
    $lock.Write($owner, 0, $owner.Length)
    $lock.Flush()
    if (-not (Test-Path -LiteralPath $logDir)) { New-Item -ItemType Directory -Path $logDir -Force | Out-Null }
    $stream = [IO.File]::Open($log, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $writer = New-Object IO.StreamWriter($stream, $utf8)
    $writer.AutoFlush = $true
    Push-Location -LiteralPath $cwd
    try {
        $writer.WriteLine("STARTED=$((Get-Date).ToString('o'))")
        $writer.WriteLine("CWD=$cwd")
        $command = Get-Command $FilePath -CommandType Application -ErrorAction Stop | Select-Object -First 1
        $writer.WriteLine("EXECUTABLE=$($command.Source)")
        for ($i = 0; $i -lt $CommandArgs.Count; $i++) { $writer.WriteLine("ARG[$i]=$($CommandArgs[$i])") }
        # Windows PowerShell 5.1 builds the native command line without escaping (measured 2026-10-03): an embedded
        # double quote is dropped, an empty argument disappears, and an argument with a space that ends in a backslash
        # swallows the next argument. The program would then not receive the arguments logged above.
        for ($i = 0; $i -lt $CommandArgs.Count; $i++) {
            $arg = $CommandArgs[$i]
            if ($arg.Length -eq 0) { throw "ARG[$i] is empty; Windows PowerShell 5.1 drops empty arguments." }
            if ($arg.Contains('"')) {
                throw "ARG[$i] contains a double quote, which Windows PowerShell 5.1 drops. Use single quotes inside -Command code."
            }
            if ($arg -match '\s' -and $arg.EndsWith('\')) {
                throw "ARG[$i] has a space and ends with a backslash; Windows PowerShell 5.1 would merge it with the next argument."
            }
        }
        # cmd.exe re-parses the command line of .cmd/.bat shims (npm.cmd, npx.cmd): "^" is dropped and
        # "% & | < > quote" are interpreted, so the program would not receive the arguments logged above.
        if ([IO.Path]::GetExtension($command.Source) -match '^\.(cmd|bat)$') {
            foreach ($arg in $CommandArgs) {
                if ($arg -match '[\^%&|<>"]') {
                    throw "Argument '$arg' contains a character cmd.exe rewrites when running $($command.Name). Use an exact version or call the program without a batch shim."
                }
            }
        }
        $writer.WriteLine('--- OUTPUT ---')
        $ErrorActionPreference = 'Continue'
        $global:LASTEXITCODE = $null
        & $command.Source @CommandArgs 2>&1 | ForEach-Object {
            # PowerShell 5.1 wraps native stderr lines in ErrorRecords; an empty one would print its type name.
            $line = if ($_ -is [System.Management.Automation.ErrorRecord]) { $_.Exception.Message } else { "$_" }
            $writer.WriteLine($line)
            Write-Output $line
        }
        $nativeExit = $LASTEXITCODE
        $ErrorActionPreference = 'Stop'
        $exitCode = if ($null -eq $nativeExit) { 1 } else { [int]$nativeExit }
        $writer.WriteLine('--- END OUTPUT ---')
        $writer.WriteLine("EXIT_CODE=$exitCode")
        $writer.WriteLine("FINISHED=$((Get-Date).ToString('o'))")
    } catch {
        $writer.WriteLine("WRAPPER_ERROR=$($_.Exception.Message)")
        $writer.WriteLine('EXIT_CODE=1')
        $exitCode = 1
        [Console]::Error.WriteLine($_.Exception.Message)
    } finally {
        $writer.Dispose()
        Pop-Location
    }
}
finally { $lock.Dispose() }
Write-Output "EVIDENCE=$log"
Write-Output "EXIT_CODE=$exitCode"
exit $exitCode
