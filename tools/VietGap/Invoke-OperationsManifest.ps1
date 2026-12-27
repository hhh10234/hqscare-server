[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Capture','Verify')][string]$Mode,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_]{1,128}$')][string]$Source,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_]{1,128}$')][string]$Target,
    [Parameter(Mandatory)][datetimeoffset]$Point,
    [Parameter(Mandatory)][string]$Grants,
    [Parameter(Mandatory)][string]$Manifest,
    [string]$ExpectedSha256
)
$ErrorActionPreference='Stop'
if ($Source -eq $Target) {throw 'Choose a different restore target.'}
$database=$Source
$checkpoint=$Point.UtcDateTime.ToString('o')
$grantBytes=[Text.Encoding]::Unicode.GetBytes([IO.File]::ReadAllText($Grants))
$grantHex=[BitConverter]::ToString($grantBytes).Replace('-','')
$body='NULL'
$chunks='DECLARE @compressed varbinary(max)=0x;'
if ($Mode -eq 'Verify') {
    $database=$Target
    if (!$ExpectedSha256 -or (Get-FileHash -LiteralPath $Manifest).Hash -ne $ExpectedSha256) {throw 'Untrusted or empty manifest.'}
    $hex=[IO.File]::ReadAllText($Manifest)
    if ($hex -notmatch '\A[0-9A-F]+\z') {throw 'Invalid manifest encoding.'}
    $chunks+=([regex]::Matches($hex,'.{1,3500}') | ForEach-Object { "`nSET @compressed+=0x$($_.Value);" }) -join ''
    $body='CONVERT(nvarchar(max),DECOMPRESS(@compressed))'
} elseif (Test-Path -LiteralPath $Manifest) {throw 'Refusing to overwrite a manifest.'}
$guard=[IO.File]::ReadAllText("$PSScriptRoot/VerifyRestoredOperations.sql").Replace('DECLARE @ExpectedDatabase sysname = NULL;','').Replace("DECLARE @ReviewedGrants nvarchar(max) = N'[]';",'')
$inventory=[IO.File]::ReadAllText("$PSScriptRoot/OperationsManifest.sql").Replace('-- GRANT_CHECK',$guard)
$query="$chunks`nDECLARE @Source sysname=N'$Source',@Target sysname=N'$Target',@Mode varchar(7)='$Mode',@Point varchar(40)='$checkpoint',@ReviewedGrants nvarchar(max)=CONVERT(nvarchar(max),0x$grantHex),@Manifest nvarchar(max)=$body;"+[Environment]::NewLine+$inventory
$lines=$query | sqlcmd -S localhost -E -C -d $database -b -x -X1 -w 4000 -h -1 -W
$result=$LASTEXITCODE
$lines | Where-Object {$_ -notlike 'HEX:*'}
if ($result -ne 0) {exit $result}
if ($Mode -eq 'Capture') {
    $data=($lines | Where-Object {$_ -like 'HEX:*'} | ForEach-Object {$_.Substring(4)}) -join ''
    if (!$data) {throw 'Empty capture.'}
    $stream=[IO.File]::Open($Manifest,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try {$bytes=[Text.Encoding]::ASCII.GetBytes($data); $stream.Write($bytes,0,$bytes.Length)}
    finally {$stream.Dispose()}
    Write-Output "Checkpoint $checkpoint SHA256 $((Get-FileHash -LiteralPath $Manifest).Hash)"
}

