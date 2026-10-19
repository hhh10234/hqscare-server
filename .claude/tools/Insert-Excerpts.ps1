# Insert verbatim excerpts of evidence files into a task plan, and check them (AGENTS.md, evidence rule).
# ASCII-only on purpose: Windows PowerShell 5.1 reads BOM-less scripts as ANSI.
#
# In the plan, write one marker line, outside any code block, where an excerpt should go:
#     @@EXCERPT <evidence file> <line ranges>@@        e.g.  @@EXCERPT 07b-tests-red.txt 10-14,116@@
# The file is read from .sdd/evidence/<plan file name without .md>/. Lines count from 1, as -Show prints them.
#
#   & .\.claude\tools\Insert-Excerpts.ps1 -Plan <plan.md> -Show <file>   print the file with line numbers
#   & .\.claude\tools\Insert-Excerpts.ps1 -Plan <plan.md>                replace every marker, then check the plan
#   & .\.claude\tools\Insert-Excerpts.ps1 -Plan <plan.md> -Check         check only
#
# A marker becomes a caption line (file and ranges) and a ```text block holding those lines of the file, copied as
# they are. Where non-blank lines are skipped, the block gets a "(da cat)" line (written with Vietnamese marks).
# The plan keeps its encoding and line endings. If any marker is invalid, nothing is written.
# The check fails on: a marker left in the plan, a captioned block that differs from its file, and a ``` or ```text
# block in the "Ket qua cuoi" section without a caption. The last line of the output is RESULT: PASS or RESULT: FAIL.
# For logs written by .claude/tools/run-evidence.ps1 (first line STARTED=) it also fails when:
#   - the excerpts of a log in the "Ket qua cuoi" section leave out its EXECUTABLE line, an ARG[...] line or its
#     EXIT_CODE line, so the command shown in the plan always comes from the log, never typed by hand;
#   - a log in the evidence folder ended with EXIT_CODE other than 0, or never finished, and the plan does not name
#     the file, so failed runs are always recorded. A log still open for writing (this check's own log) is skipped;
#   - such a log has error lines (compiler or analyzer "error XX1234:", a failed test "  Failed <name>", or
#     "WRAPPER_ERROR=") and no excerpt anywhere in the plan covers one line of each of its first 10 distinct errors,
#     so errors are copied from the log, never typed. The message lists the line numbers to excerpt.
param(
    [Parameter(Mandatory)] [string]$Plan,
    [string]$Show = '',
    [switch]$Check
)

$ErrorActionPreference = 'Stop'

# Vietnamese text built from char codes, so that this file stays ASCII.
$Cut = '(' + [char]0x0111 + [char]0x00E3 + ' c' + [char]0x1EAF + 't)'
$CaptionWord = 'Tr' + [char]0x00ED + 'ch t' + [char]0x1EEB
$LinesWord = 'd' + [char]0x00F2 + 'ng'
$ResultsHeading = '## K' + [char]0x1EBF + 't qu' + [char]0x1EA3 + ' cu' + [char]0x1ED1 + 'i'
$CaptionPattern = '^' + [regex]::Escape($CaptionWord) + ' `\.sdd/evidence/(?<dir>[^/`]+)/(?<file>[^/`]+)`, ' +
    [regex]::Escape($LinesWord) + ' (?<spec>[0-9,-]+):\s*$'
$MarkerPattern = '^\s*@@EXCERPT\s+(?<file>\S+)\s+(?<spec>[0-9,-]+)\s*@@\s*$'
# Error lines of a failed run-evidence log. dotnet build prints each compiler error twice (inline and in the summary),
# so errors are compared without the trailing " [project]" and one excerpted copy is enough.
$BuildErrorPattern = ':\s*error\s+[A-Z]+[0-9]+\s*:'
$FailedTestPattern = '^\s+Failed\s+(?<name>\S.*?)(?:\s+\[[^\]]*\])?\s*$'
$MaxErrorKeys = 10

function Stop-WithFailure([string]$message) {
    Write-Output "ERROR: $message"
    Write-Output 'RESULT: FAIL'
    exit 1
}

function Split-Lines([string]$text) {
    # Same numbering as Get-Content: a final line break does not start another line.
    if ($text.Length -eq 0) { return , ([string[]]@()) }
    $parts = [regex]::Split($text, '\r?\n')
    if ($text.EndsWith("`n")) {
        if ($parts.Count -le 1) { return , ([string[]]@()) }
        $parts = $parts[0..($parts.Count - 2)]
    }
    return , ([string[]]$parts)
}

function Read-Evidence([string]$name) {
    if ($name -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*\.txt$') {
        throw "'$name' is not a plain .txt file name (letters, digits, dot, dash, underscore)"
    }
    $path = Join-Path $script:EvidenceDir $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "evidence file not found: .sdd/evidence/$script:PlanName/$name" }
    # ReadAllText detects UTF-8, UTF-16 and UTF-32 byte order marks; a file without one is read as UTF-8.
    return , (Split-Lines ([IO.File]::ReadAllText($path)))
}

function Get-RunnerInfo([string[]]$lines) {
    # Header and footer of a log written by run-evidence.ps1; $null for any other file. Line numbers are 1-based.
    if ($lines.Count -lt 2 -or -not $lines[0].StartsWith('STARTED=') -or -not $lines[1].StartsWith('CWD=')) { return $null }
    $info = [pscustomobject]@{ ExeLine = 0; LastArgLine = 0; ExitLine = 0; ExitCode = $null; Complete = $false }
    if ($lines.Count -ge 3 -and $lines[2].StartsWith('EXECUTABLE=')) {
        $info.ExeLine = 3
        $n = 3
        $k = 0
        while ($n -lt $lines.Count -and $lines[$n].StartsWith("ARG[$k]=")) { $info.LastArgLine = $n + 1; $n++; $k++ }
    }
    # A normal run ends with EXIT_CODE= then FINISHED=; a wrapper error ends with EXIT_CODE= after WRAPPER_ERROR=.
    $last = $lines.Count - 1
    $exitIndex = -1
    if ($lines[$last].StartsWith('FINISHED=') -and $last -ge 1) { $exitIndex = $last - 1 }
    elseif ($lines[$last].StartsWith('EXIT_CODE=')) { $exitIndex = $last }
    if ($exitIndex -ge 0) {
        $m = [regex]::Match($lines[$exitIndex], '^EXIT_CODE=(-?\d+)$')
        if ($m.Success) {
            $info.ExitLine = $exitIndex + 1
            $info.ExitCode = [int]$m.Groups[1].Value
            $info.Complete = $true
        }
    }
    return $info
}

function Get-ErrorLines([string[]]$lines) {
    # The first $MaxErrorKeys distinct errors of a run-evidence log, in file order: each with every 1-based line number
    # where it appears. Output lines are searched up to "--- END OUTPUT ---" (or the end of a log that never finished).
    $order = New-Object System.Collections.Generic.List[string]
    $where = @{}
    $inOutput = $false
    for ($n = 0; $n -lt $lines.Count; $n++) {
        $line = $lines[$n]
        if ($line -ceq '--- OUTPUT ---') { $inOutput = $true; continue }
        if ($line -ceq '--- END OUTPUT ---') { $inOutput = $false; continue }
        $key = $null
        if ($line.StartsWith('WRAPPER_ERROR=')) { $key = $line }
        elseif ($inOutput -and $line -cmatch $BuildErrorPattern) { $key = [regex]::Replace($line.Trim(), '\s+\[[^\]]*\]$', '') }
        elseif ($inOutput) {
            $m = [regex]::Match($line, $FailedTestPattern)
            if ($m.Success) { $key = 'Failed ' + $m.Groups['name'].Value }
        }
        if ($null -eq $key) { continue }
        if (-not $where.ContainsKey($key)) {
            if ($order.Count -ge $MaxErrorKeys) { continue }
            $order.Add($key)
            $where[$key] = New-Object System.Collections.Generic.List[int]
        }
        $where[$key].Add($n + 1)
    }
    $result = New-Object System.Collections.Generic.List[object]
    foreach ($key in $order) { $result.Add([pscustomobject]@{ Key = $key; Lines = $where[$key].ToArray() }) }
    return , $result.ToArray()
}

function Read-UnlessInUse([string]$path) {
    # $null when another process still writes the file (run-evidence.ps1 keeps its log open until the command ends).
    try { $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read) }
    catch {
        # PowerShell wraps exceptions of .NET calls; a sharing violation is an IOException at either level.
        if ($_.Exception -is [IO.IOException] -or $_.Exception.InnerException -is [IO.IOException]) { return $null }
        throw
    }
    try {
        $reader = New-Object IO.StreamReader($stream, (New-Object System.Text.UTF8Encoding($false)), $true)
        return , (Split-Lines $reader.ReadToEnd())
    }
    finally { $stream.Dispose() }
}

function Read-Ranges([string]$spec, [int]$count) {
    $ranges = @()
    $previous = 0
    foreach ($part in $spec.Split(',')) {
        if ($part -notmatch '^(\d+)(-(\d+))?$') { throw "range '$part' in '$spec' is not N or N-M" }
        $first = [int]$Matches[1]
        $last = $first
        if ($Matches[3]) { $last = [int]$Matches[3] }
        if ($first -lt 1 -or $last -lt $first) { throw "range '$part' is empty or reversed" }
        if ($last -gt $count) { throw "range '$part' goes past the last line of the file ($count)" }
        if ($first -le $previous) { throw "ranges in '$spec' must go up and must not overlap" }
        $ranges += , @($first, $last)
        $previous = $last
    }
    return , $ranges
}

function Test-Skipped([string[]]$lines, [int]$after, [int]$before) {
    # True when a file line strictly between $after and $before (both 1-based) has text.
    for ($n = $after + 1; $n -lt $before; $n++) {
        if ($lines[$n - 1].Trim().Length -gt 0) { return $true }
    }
    return $false
}

function Get-Excerpt([string]$file, [string]$spec) {
    $lines = Read-Evidence $file
    $ranges = Read-Ranges $spec $lines.Count
    $out = New-Object System.Collections.Generic.List[string]
    $previous = 0
    foreach ($range in $ranges) {
        if (Test-Skipped $lines $previous $range[0]) { $out.Add($Cut) }
        for ($n = $range[0]; $n -le $range[1]; $n++) { $out.Add($lines[$n - 1]) }
        $previous = $range[1]
    }
    if (Test-Skipped $lines $previous ($lines.Count + 1)) { $out.Add($Cut) }
    return , $out.ToArray()
}

function Get-Caption([string]$file, [string]$spec) {
    '{0} `.sdd/evidence/{1}/{2}`, {3} {4}:' -f $CaptionWord, $script:PlanName, $file, $LinesWord, $spec
}

function Get-Fence([string[]]$body) {
    # One backtick more than the longest backtick run that starts a line of the excerpt.
    $longest = 2
    foreach ($line in $body) {
        $m = [regex]::Match($line, '^\s*(`+)')
        if ($m.Success -and $m.Groups[1].Length -gt $longest) { $longest = $m.Groups[1].Length }
    }
    '`' * ($longest + 1)
}

function Get-Blocks([string[]]$lines) {
    # Fenced code blocks (``` or ~~~): opening line index, closing line index, info string.
    $blocks = @()
    $open = $null
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $m = [regex]::Match($lines[$i], '^ {0,3}(`{3,}|~{3,})(.*)$')
        if (-not $m.Success) { continue }
        $char = $m.Groups[1].Value[0]
        $length = $m.Groups[1].Length
        $rest = $m.Groups[2].Value
        if ($null -eq $open) {
            if ($char -eq '`' -and $rest.Contains('`')) { continue }
            $open = @{ Start = $i; Char = $char; Length = $length; Info = $rest.Trim() }
        }
        elseif ($char -eq $open.Char -and $length -ge $open.Length -and $rest.Trim().Length -eq 0) {
            $blocks += [pscustomobject]@{ Start = $open.Start; End = $i; Info = $open.Info; Closed = $true }
            $open = $null
        }
    }
    if ($null -ne $open) {
        $blocks += [pscustomobject]@{ Start = $open.Start; End = $lines.Count - 1; Info = $open.Info; Closed = $false }
    }
    return , $blocks
}

function Get-InsideMap([string[]]$lines, $blocks) {
    $inside = New-Object bool[] ($lines.Count)
    foreach ($b in $blocks) { for ($k = $b.Start; $k -le $b.End; $k++) { $inside[$k] = $true } }
    return , $inside
}

function Limit([string]$text) {
    if ($text.Length -le 100) { return $text }
    return $text.Substring(0, 100) + '...'
}

function Compare-Body([string[]]$actual, [string[]]$expected) {
    $count = [Math]::Max($actual.Count, $expected.Count)
    for ($k = 0; $k -lt $count; $k++) {
        $a = '<no line>'
        $e = '<no line>'
        if ($k -lt $actual.Count) { $a = $actual[$k].TrimEnd() }
        if ($k -lt $expected.Count) { $e = $expected[$k].TrimEnd() }
        if ($a -cne $e) { return "excerpt line $($k + 1): plan has '$(Limit $a)', file has '$(Limit $e)'" }
    }
    return ''
}

function Invoke-Check([string[]]$lines) {
    $problems = New-Object System.Collections.Generic.List[string]
    $blocks = Get-Blocks $lines
    $inside = Get-InsideMap $lines $blocks
    $blockAt = @{}
    foreach ($b in $blocks) { $blockAt[$b.Start] = $b }

    $resultsStart = -1
    $resultsEnd = $lines.Count
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($inside[$i]) { continue }
        if ($resultsStart -lt 0) {
            if ($lines[$i].TrimEnd() -ceq $ResultsHeading) { $resultsStart = $i }
        }
        elseif ($lines[$i] -match '^## ') { $resultsEnd = $i; break }
    }

    $captioned = @{}
    $covered = @{}
    $coveredAnywhere = @{}
    $firstCaption = @{}
    $matched = 0
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*@@EXCERPT') { $problems.Add("line $($i + 1): marker not replaced: $(Limit $lines[$i].Trim())"); continue }
        if ($inside[$i]) { continue }
        $m = [regex]::Match($lines[$i], $CaptionPattern)
        if (-not $m.Success) { continue }
        $b = $blockAt[$i + 1]
        if ($null -eq $b -or $b.Info -ne 'text') { $problems.Add("line $($i + 1): caption is not followed by a text block"); continue }
        $captioned[$b.Start] = $true
        if (-not $b.Closed) { $problems.Add("line $($i + 2): text block is not closed"); continue }
        if ($m.Groups['dir'].Value -ne $script:PlanName) {
            $problems.Add("line $($i + 1): caption names folder '$($m.Groups['dir'].Value)', expected '$script:PlanName'")
            continue
        }
        try { $expected = Get-Excerpt $m.Groups['file'].Value $m.Groups['spec'].Value }
        catch { $problems.Add("line $($i + 1): $($_.Exception.Message)"); continue }
        $body = [string[]]@()
        if ($b.End -gt $b.Start + 1) { $body = [string[]]$lines[($b.Start + 1)..($b.End - 1)] }
        $difference = Compare-Body $body $expected
        if ($difference) { $problems.Add("line $($i + 1): block differs from $($m.Groups['file'].Value), $difference") }
        else { $matched++ }
        $file = $m.Groups['file'].Value
        $fileLines = Read-Evidence $file
        $inResults = $i -gt $resultsStart -and $i -lt $resultsEnd -and $resultsStart -ge 0
        if (-not $coveredAnywhere.ContainsKey($file)) { $coveredAnywhere[$file] = New-Object System.Collections.Generic.HashSet[int] }
        if ($inResults -and -not $covered.ContainsKey($file)) {
            $covered[$file] = New-Object System.Collections.Generic.HashSet[int]
            $firstCaption[$file] = $i + 1
        }
        foreach ($range in (Read-Ranges $m.Groups['spec'].Value $fileLines.Count)) {
            for ($n = $range[0]; $n -le $range[1]; $n++) {
                [void]$coveredAnywhere[$file].Add($n)
                if ($inResults) { [void]$covered[$file].Add($n) }
            }
        }
    }

    foreach ($file in $covered.Keys) {
        $info = Get-RunnerInfo (Read-Evidence $file)
        if ($null -eq $info -or $info.ExeLine -eq 0) { continue }
        $required = @($info.ExeLine)
        if ($info.LastArgLine -gt 0) { $required = @($info.ExeLine..$info.LastArgLine) }
        if ($info.ExitLine -gt 0) { $required += $info.ExitLine }
        $missing = @($required | Where-Object { -not $covered[$file].Contains($_) })
        if ($missing.Count -gt 0) {
            $problems.Add("line $($firstCaption[$file]): excerpts of $file in the results section leave out line(s) $($missing -join ','); " +
                'include the EXECUTABLE, ARG and EXIT_CODE lines of the log so the command is copied, not typed')
        }
    }

    $runnerLogs = 0
    $failedLogs = 0
    if (Test-Path -LiteralPath $script:EvidenceDir -PathType Container) {
        $planText = [string]::Join("`n", $lines)
        foreach ($f in @(Get-ChildItem -LiteralPath $script:EvidenceDir -Filter '*.txt' -File | Sort-Object Name)) {
            $logLines = Read-UnlessInUse $f.FullName
            if ($null -eq $logLines) { continue }
            $info = Get-RunnerInfo $logLines
            if ($null -eq $info) { continue }
            $runnerLogs++
            if ($info.Complete -and $info.ExitCode -eq 0) { continue }
            $failedLogs++
            $state = if ($info.Complete) { "ended with EXIT_CODE=$($info.ExitCode)" } else { 'never finished (no EXIT_CODE line)' }
            $errors = Get-ErrorLines $logLines
            if ($errors.Count -gt 0) {
                $have = $coveredAnywhere[$f.Name]
                $missing = New-Object System.Collections.Generic.List[int]
                foreach ($e in $errors) {
                    $hit = $null -ne $have -and @($e.Lines | Where-Object { $have.Contains($_) }).Count -gt 0
                    if (-not $hit) { $missing.Add($e.Lines[0]) }
                }
                if ($missing.Count -gt 0) {
                    $list = $missing.ToArray() -join ','
                    $problems.Add("evidence $($f.Name) $state and no excerpt in the plan shows its error line(s) $list; " +
                        "add @@EXCERPT $($f.Name) $list@@ (Issues or Failed Attempts) so the errors are copied, not typed")
                }
                continue
            }
            if ($planText.Contains($f.Name)) { continue }
            $problems.Add("evidence $($f.Name) $state but the plan does not name it; record the run in Issues or Failed Attempts")
        }
    }

    if ($resultsStart -ge 0) {
        foreach ($b in $blocks) {
            $plain = $b.Info -eq '' -or $b.Info -eq 'text'
            if ($b.Start -gt $resultsStart -and $b.Start -lt $resultsEnd -and $plain -and -not $captioned.ContainsKey($b.Start)) {
                $problems.Add("line $($b.Start + 1): block in the results section has no caption; insert output excerpts with this script")
            }
        }
    }

    Write-Output "Plan: $script:PlanName"
    Write-Output "Captioned blocks that match their evidence file: $matched"
    Write-Output "run-evidence logs: $runnerLogs (failed or unfinished: $failedLogs)"
    foreach ($p in $problems) { Write-Output "PROBLEM $p" }
    $script:CheckFailed = $problems.Count -gt 0
    if ($script:CheckFailed) { Write-Output "RESULT: FAIL ($($problems.Count) problem(s))" }
    else { Write-Output 'RESULT: PASS' }
}

if (-not (Test-Path -LiteralPath $Plan -PathType Leaf)) { Stop-WithFailure "plan not found: $Plan" }
$planPath = (Resolve-Path -LiteralPath $Plan).Path
$plansDir = Split-Path $planPath -Parent
$sddDir = Split-Path $plansDir -Parent
if ((Split-Path $plansDir -Leaf) -ne 'plans' -or (Split-Path $sddDir -Leaf) -ne '.sdd') {
    Stop-WithFailure "the plan must be in .sdd/plans/: $planPath"
}
$script:PlanName = [IO.Path]::GetFileNameWithoutExtension($planPath)
$script:EvidenceDir = Join-Path (Join-Path $sddDir 'evidence') $script:PlanName

if ($Show -ne '') {
    try { $shown = Read-Evidence $Show } catch { Stop-WithFailure $_.Exception.Message }
    for ($n = 1; $n -le $shown.Count; $n++) { '{0,4}: {1}' -f $n, $shown[$n - 1] }
    return
}

$bytes = [IO.File]::ReadAllBytes($planPath)
if ($bytes.Length -ge 2 -and (($bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) -or ($bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF))) {
    Stop-WithFailure 'the plan is UTF-16; save it as UTF-8'
}
$hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
$offset = 0
if ($hasBom) { $offset = 3 }
$text = [Text.Encoding]::UTF8.GetString($bytes, $offset, $bytes.Length - $offset)
$newline = "`n"
if ($text.Contains("`r`n")) { $newline = "`r`n" }
$planLines = Split-Lines $text

if (-not $Check) {
    $blocks = Get-Blocks $planLines
    $inside = Get-InsideMap $planLines $blocks
    $errors = New-Object System.Collections.Generic.List[string]
    $replacements = @{}
    for ($i = 0; $i -lt $planLines.Count; $i++) {
        if ($planLines[$i] -notmatch '^\s*@@EXCERPT') { continue }
        if ($inside[$i]) { $errors.Add("line $($i + 1): marker is inside a code block; put it on its own line outside any block"); continue }
        $m = [regex]::Match($planLines[$i], $MarkerPattern)
        if (-not $m.Success) { $errors.Add("line $($i + 1): expected '@@EXCERPT <file> <ranges>@@', found '$(Limit $planLines[$i].Trim())'"); continue }
        try { $body = Get-Excerpt $m.Groups['file'].Value $m.Groups['spec'].Value }
        catch { $errors.Add("line $($i + 1): $($_.Exception.Message)"); continue }
        $fence = Get-Fence $body
        $replacements[$i] = @(Get-Caption $m.Groups['file'].Value $m.Groups['spec'].Value) + @($fence + 'text') + $body + @($fence)
        Write-Output "line $($i + 1): $($m.Groups['file'].Value) $($m.Groups['spec'].Value) -> $($body.Count) line(s)"
    }
    if ($errors.Count -gt 0) {
        foreach ($e in $errors) { Write-Output "ERROR $e" }
        Write-Output "RESULT: FAIL ($($errors.Count) invalid marker(s); the plan was not changed)"
        exit 1
    }
    if ($replacements.Count -eq 0) {
        Write-Output 'No @@EXCERPT marker found; the plan was not changed.'
    }
    else {
        $output = New-Object System.Collections.Generic.List[string]
        for ($i = 0; $i -lt $planLines.Count; $i++) {
            if ($replacements.ContainsKey($i)) { foreach ($l in $replacements[$i]) { $output.Add($l) } }
            else { $output.Add($planLines[$i]) }
        }
        $newText = [string]::Join($newline, $output.ToArray())
        if ($text.EndsWith("`n")) { $newText += $newline }
        [IO.File]::WriteAllText($planPath, $newText, (New-Object System.Text.UTF8Encoding($hasBom)))
        Write-Output "Inserted $($replacements.Count) excerpt(s)."
        $planLines = Split-Lines $newText
    }
}

$script:CheckFailed = $true
Invoke-Check $planLines
if ($script:CheckFailed) { exit 1 }
