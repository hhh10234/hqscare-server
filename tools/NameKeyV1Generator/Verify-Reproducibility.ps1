param(
    [Parameter(Mandatory)] [string]$Generator,
    [Parameter(Mandatory)] [string]$DataDirectory,
    [string]$Table
)

$ErrorActionPreference = 'Stop'
if (-not $Table) {
    $Table = Join-Path $PSScriptRoot '../../src/Infrastructure/Persistence/NameKeys/UnicodeV1Tables.g.cs'
}
$manifest = Join-Path $PSScriptRoot 'ucd-15.1.0.manifest.json'
$expected = ([IO.File]::ReadAllText($manifest) | ConvertFrom-Json).generatedSha256
$temporary = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('name-key-v1-' + [Guid]::NewGuid().ToString('N'))))
try {
    $first = Join-Path $temporary.FullName 'first.cs'
    $second = Join-Path $temporary.FullName 'second.cs'
    foreach ($output in @($first, $second)) {
        & dotnet $Generator $manifest $DataDirectory $output
        if ($LASTEXITCODE -ne 0) { throw 'Generator failed.' }
    }
    $raw = [IO.File]::ReadAllBytes($first)
    if ([Convert]::ToBase64String($raw) -cne [Convert]::ToBase64String([IO.File]::ReadAllBytes($second))) {
        throw 'Regenerated outputs are not byte-identical.'
    }
    if ((Get-FileHash -LiteralPath $first -Algorithm SHA256).Hash -cne $expected) {
        throw 'Regenerated SHA-256 does not match the manifest.'
    }
    $checkedOut = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Table).Path)
    # The repository checkout policy may convert LF to CRLF. Compare canonical UTF-8 bytes;
    # do not ignore any other difference, including a leading BOM.
    $utf8 = [Text.UTF8Encoding]::new($false, $true)
    $canonical = $utf8.GetBytes($utf8.GetString($checkedOut).Replace("`r`n", "`n"))
    if ([Convert]::ToBase64String($raw) -cne [Convert]::ToBase64String($canonical)) {
        throw 'Generated output does not match the checked-out table.'
    }
    Write-Output "REPRODUCIBLE_SHA256=$expected"
}
finally {
    $temporary.Delete($true)
}
